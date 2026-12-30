/**
 * Dynamic Dashboard report viewer.
 *
 * Supports both standard/grouped flat reports (via WidgetRenderer.renderTable)
 * and server-paginated multi-tier cross-tab Matrix reports backed by
 * dynamic DatasetDefinitions, including post-aggregation formatting,
 * window calculations, conditional threshold badges (on tables, matrices, and KPI cards),
 * and cell/row drill-through.
 */
(function ($, window, document) {
	'use strict';

	class ReportViewer {
		constructor(options = {}) {
			this.$root = $(options.root || '#reportViewer');
			this.$table = this.$root.find('#reportTableContainer');
			this.$summary = this.$root.find('#reportSummaryContainer');

			if (!this.$root.length) return;

			this.reportId = String(this.$root.data('report-id') || '');
			this.datasetKey = String(this.$root.data('dataset-key') || this.$root.data('provider-url') || '');
			this.executeUrl = String(this.$root.data('matrix-execute-url') || '');
			this.exportUrl = String(this.$root.data('excel-export-url') || '');
			this.dataProvidersUrl = String(this.$root.data('data-providers-url') || '');
			this.datasetFilterOptionsUrl = String(this.$root.data('dataset-filter-options-url') || '');
			this.filterManager = null;
			this.datasetFilterCache = new Map();

			this.previewConfig = options.previewConfig || null;
			this.reportDescription = String(
				this.previewConfig?.reportDescription ?? this.$root.data('report-description') ?? ''
			).trim();
			if (this.previewConfig?.previewUrl) {
				this.executeUrl = String(this.previewConfig.previewUrl);
				this.datasetKey = this.executeUrl;
			}

			this.tableConfig = this.previewConfig?.tableConfig || this.readJson('#reportTableConfiguration', {});
			this.aggregationConfig = this.previewConfig?.aggregationConfig || this.readJson('#reportAggregationConfiguration', {});
			this.summaryConfig = this.previewConfig?.summaryConfig || this.readJson('#reportSummaryConfiguration', {});

			this.isMatrixMode =
				String(this.tableConfig.renderMode || 'flat').toLowerCase() === 'matrix' ||
				Boolean(this.tableConfig.matrix && (
					(this.tableConfig.matrix.rowGroups || []).length > 0 ||
					(this.tableConfig.matrix.columnGroups || []).length > 0
				));

			this.pageNo = 1;
			this.pageSize = Number(this.tableConfig.pageSize) > 0
				? Number(this.tableConfig.pageSize)
				: 10;

			this.sorting = { field: '', direction: 'asc' };
			this.filterPanelExpanded = false;
			const drillThroughConfig = this.tableConfig.drillThroughConfiguration || {};
			this.drillThroughState = {
				filters: {},
				dateGrains: {},
				pageNo: 1,
				pageSize: Number(drillThroughConfig.pageSize) > 0
					? Number(drillThroughConfig.pageSize)
					: 15,
				sorting: { field: '', direction: 'asc' },
				searchTerm: '',
				requestVersion: 0
			};
			this.requestVersion = 0;
			this.lastMatrixResult = null;
			this.lastFlatResult = null;

			this.crossFilter = null;
			this.unfilteredAggregations = null;

			this.widget = {
				DashboardWidgetID: `report-${this.reportId || 'current'}`,
				WidgetName: this.$root.data('report-name') || 'Report',
				WidgetType: 'Table',
				DefaultConfig: this.tableConfig,
				SortingContext: this.sorting
			};

			const isExportEnabled = this.tableConfig.export?.enabled === true;
			this.$root
				.find('#btnExportExcel')
				.toggleClass('d-none', !isExportEnabled);

			this.initializeTableWidgetWrapper();
			this.bindEvents();
			this.load(1, this.pageSize);
		}

		initializeTableWidgetWrapper() {
			if (!this.$table.length || this.$table.closest('.dashboard-widget').length) {
				return;
			}

			const title = this.tableConfig.title ||
				this.$root.data('report-name') ||
				'Report';

			const $widget = $('<div class="dashboard-widget"></div>');
			const $header = $('<div class="dashboard-widget-header"></div>');
			$header.append($('<span class="dashboard-widget-title"></span>').text(title));
			const $body = $('<div class="dashboard-widget-body widget-content"></div>');

			this.$table.before($widget);
			$body.append(this.$table);
			$widget.append($header, $body);
		}

		readJson(selector, fallback) {
			const element = this.$root.find(selector)[0];
			if (!element) return fallback;

			try {
				return JSON.parse(element.textContent || '') ?? fallback;
			} catch (error) {
				console.error(`Invalid report configuration in ${selector}`, error);
				return fallback;
			}
		}

		bindEvents() {
			this.$root
				.off('.reportViewer')
				.on('click.reportViewer', '#btnRefreshReport', () => this.load(1, this.pageSize))
				.on('click.reportViewer', '#btnResetReportFilters', () => this.resetFiltersAndSearch())
				.on('click.reportViewer', '#btnClearCrossFilter', () => this.clearCrossFilter())
				.on('click.reportViewer', '#btnExportExcel', () => this.exportToExcel())
				.on('click.reportViewer', '.table-widget-filters-toggle', (event) => {
					const $toggle = $(event.currentTarget);
					if ($toggle.hasClass('report-matrix-filters-toggle')) {
						event.preventDefault();
						const expanded = $toggle.attr('aria-expanded') === 'true';
						$toggle.attr('aria-expanded', String(!expanded));
						$toggle.closest('.table-widget-filters').find('.table-widget-filter-panel').first().toggleClass('d-none', expanded);
					}
					this.filterPanelExpanded = $toggle.attr('aria-expanded') === 'true';
				})
				.on('click.reportViewer', '.js-matrix-drill-cell', (event) => {
					const rawFilters = $(event.currentTarget).attr('data-drill-filters');
					if (!rawFilters) return;
					try {
						const drillFilters = JSON.parse(rawFilters);
						this.openDrillThroughModal(drillFilters, 1);
					} catch (e) {
						console.warn('Invalid matrix drill-through metadata:', e);
					}
				})
				.on('click.reportViewer', '.js-flat-drill-row', (event) => {
					if ($(event.target).closest('a, button, input, select').length) return;
					const rawFilters = $(event.currentTarget).attr('data-drill-filters');
					if (!rawFilters) return;
					try {
						const drillFilters = JSON.parse(rawFilters);
						this.openDrillThroughModal(drillFilters, 1);
					} catch (e) {
						console.warn('Invalid flat drill-through metadata:', e);
					}
				})
				.on('dashboard:widget-item-click.reportViewer', '#reportSummaryContainer', (_, payload) => {
					if (!payload || !payload.field) return;
					this.toggleCrossFilter(payload.field, payload.value);
				})
				.on('change.reportViewer', '.widget-range-from, .widget-range-to', () => {
					this.load(1, this.pageSize);
				})
				.on('keydown.reportViewer', '.widget-range-from[type="number"], .widget-range-to[type="number"]', (event) => {
					if (event.key === 'Enter') {
						event.preventDefault();
						this.load(1, this.pageSize);
					}
				})
				.on('keydown.reportViewer', '.widget-table-filter[data-field-key="searchTerm"]', (event) => {
					if (event.key !== 'Enter') return;
					event.preventDefault();

					if ($(event.currentTarget).closest('#reportDrillThroughModal').length) {
						this.drillThroughState.searchTerm = String($(event.currentTarget).val() || '').trim();
						this.loadDrillThrough(1);
						return;
					}

					this.load(1, this.pageSize);
				})
				.on('click.reportViewer', '.widget-table-sort', (event) => {
					event.preventDefault();
					const $sort = $(event.currentTarget);
					const field = String($sort.attr('data-sort-field') || '');
					if (!field) return;

					if ($sort.closest('#reportDrillThroughModal').length) {
						const sorting = this.drillThroughState.sorting;
						sorting.direction = sorting.field === field && sorting.direction === 'asc' ? 'desc' : 'asc';
						sorting.field = field;
						this.loadDrillThrough(1);
						return;
					}

					this.sorting.direction =
						this.sorting.field === field && this.sorting.direction === 'asc'
							? 'desc'
							: 'asc';
					this.sorting.field = field;
					this.widget.SortingContext = { ...this.sorting };
					this.load(1, this.pageSize);
				})
				.on('change.reportViewer', '.tdd-pagination-size-select', (event) => {
					const size = Number.parseInt($(event.currentTarget).val(), 10);
					if (!Number.isFinite(size) || size < 1) return;

					if ($(event.currentTarget).closest('#reportDrillThroughModal').length) {
						event.stopImmediatePropagation();
						this.drillThroughState.pageSize = size;
						this.loadDrillThrough(1);
						return;
					}

					event.stopImmediatePropagation();
					this.pageSize = size;
					this.tableConfig.pageSize = size;
					if (this.widget.DefaultConfig) this.widget.DefaultConfig.pageSize = size;
					this.load(1, size);
				})
				.on('click.reportViewer', '.tdd-page-button', (event) => {
					event.preventDefault();
					const $button = $(event.currentTarget);
					if ($button.prop('disabled')) return;

					const page = Number.parseInt($button.attr('data-tdd-page'), 10);
					if (!Number.isFinite(page) || page < 1) return;

					if ($button.closest('#reportDrillThroughModal').length) {
						event.stopImmediatePropagation();
						this.loadDrillThrough(page);
						return;
					}

					event.stopImmediatePropagation();
					this.load(page, this.pageSize);
				});
		}

		resolveExecutionUrl() {
			const isDatasetKey = Boolean(
				this.datasetKey &&
				!this.datasetKey.includes('/') &&
				!this.datasetKey.startsWith('http')
			);
			return isDatasetKey ? this.executeUrl : (this.datasetKey || this.executeUrl);
		}

		collectFilters() {
			const values = this.filterManager ? { ...this.filterManager.collectValues() } : {};

			if (!this.filterManager) {
				this.$root.find('.widget-table-filter').each(function () {
					const key = String($(this).data('field-key') || '');
					const value = $(this).val();
					if (key && value !== undefined && value !== null && String(value) !== '') {
						values[key] = value;
					}
				});
			}

			this.$root.find('.widget-range-filter').each(function () {
				const $group = $(this);
				const key = String($group.data('field-key') || '');
				const type = String($group.data('filter-type') || '').toLowerCase();
				if (!key) return;

				const fromVal = String($group.find('.widget-range-from').val() ?? '').trim();
				const toVal = String($group.find('.widget-range-to').val() ?? '').trim();

				if (fromVal !== '' || toVal !== '') {
					values[key] = type === 'numberrange'
						? { min: fromVal !== '' ? Number(fromVal) : null, max: toVal !== '' ? Number(toVal) : null }
						: { from: fromVal || null, to: toVal || null };
				} else {
					delete values[key];
				}
			});

			if (this.crossFilter && this.crossFilter.field && this.crossFilter.value !== '') {
				const existingKey = Object.keys(values).find(
					k => k.toLowerCase() === this.crossFilter.field.toLowerCase()
				);
				if (!existingKey) {
					values[this.crossFilter.field] = this.crossFilter.value;
				} else if (String(values[existingKey]).toLowerCase() !== this.crossFilter.value.toLowerCase()) {
					this.crossFilter = null;
				}
			}

			return values;
		}

		applyPresetFilters(filters) {
			if (typeof WidgetFilterManager === 'undefined' || typeof WidgetFilterManager.mergeEffectiveFilters !== 'function') {
				return { ...filters };
			}
			return WidgetFilterManager.mergeEffectiveFilters(
				filters,
				this.tableConfig.presetFilters
			);
		}

		resetFiltersAndSearch() {
			this.$root.find('.widget-table-filter').each(function () {
				$(this).val('');
			});

			this.$root.find('.widget-range-from, .widget-range-to').val('');

			const filtersConfig = Array.isArray(this.tableConfig.filters) ? this.tableConfig.filters : [];
			filtersConfig
				.filter(f => Boolean(f.dependsOn) && !this.isRangeFilterType(f.type))
				.forEach(child => {
					const label = child.label || this.humanizeLabel(child.key);
					this.$root
						.find(`.widget-table-filter[data-field-key="${child.key}"]`)
						.empty()
						.append($('<option>', { value: '', text: `All ${label}` }))
						.prop('disabled', true);
				});

			this.sorting = { field: '', direction: 'asc' };
			this.widget.SortingContext = { ...this.sorting };
			this.load(1, this.pageSize);
		}

		buildRequest(pageNo, pageSize, filters) {
			const requestFilters = { ...filters };

			const searchKey = Object.keys(requestFilters)
				.find(key => key.toLowerCase() === 'searchterm');

			const searchTerm = searchKey
				? requestFilters[searchKey]
				: null;

			if (searchKey) {
				delete requestFilters[searchKey];
			}

			const request = {
				query: {
					pageNo: Number(pageNo || this.pageNo || 1),
					pageSize: Number(pageSize || this.pageSize || 10),
					searchTerm: searchTerm || null,
					sortBy: this.sorting.field || null,
					sortDirection: this.sorting.field
						? (this.sorting.direction || 'asc')
						: null
				},
				filters: requestFilters
			};

			if (
				this.aggregationConfig &&
				typeof this.aggregationConfig === 'object' &&
				Object.keys(this.aggregationConfig).length > 0
			) {
				request.aggregationConfiguration = this.aggregationConfig;
			}

			if (this.previewConfig && this.previewConfig.datasetDefinitionID) {
				request.datasetDefinitionID = Number(this.previewConfig.datasetDefinitionID);
				request.reportKey = this.previewConfig.reportKey || null;
				request.reportName = this.previewConfig.reportName || null;
				request.tableConfiguration = this.tableConfig || {};
				request.aggregationConfiguration = this.aggregationConfig || null;
				request.summaryConfiguration = this.summaryConfig || null;
			}

			return request;
		}

		async load(pageNo = 1, pageSize = null) {
			this.pageNo = Number(pageNo) > 0 ? Number(pageNo) : 1;
			if (Number(pageSize) > 0) {
				this.pageSize = Number(pageSize);
				this.tableConfig.pageSize = this.pageSize;
				if (this.widget.DefaultConfig) {
					this.widget.DefaultConfig.pageSize = this.pageSize;
				}
			}

			if (this.isMatrixMode) {
				await this.loadMatrix(this.pageNo, this.pageSize);
				return;
			}

			const targetUrl = this.resolveExecutionUrl();
			if (!targetUrl) {
				this.showError('The report execution endpoint is not configured.');
				return;
			}

			if (
				typeof WidgetRenderer === 'undefined' ||
				typeof WidgetRenderer.renderTable !== 'function' ||
				typeof WidgetRenderer.render !== 'function'
			) {
				this.showError(
					'WidgetRenderer is not loaded or is missing the required render methods. Include widget-renderer.js before report-viewer.js.'
				);
				return;
			}

			const version = ++this.requestVersion;
			const selectedFilterValues = this.collectFilters();
			const filters = this.applyPresetFilters(selectedFilterValues);
			const request = this.buildRequest(this.pageNo, this.pageSize, filters);

			this.$table.addClass('opacity-50');

			try {
				const response = await $.ajax({
					url: targetUrl,
					type: 'POST',
					contentType: 'application/json; charset=utf-8',
					data: JSON.stringify(request)
				});

				if (version !== this.requestVersion) return;

				if (response?.success === false) {
					throw new Error(response.message || 'Unable to load report data.');
				}

				this.widget.SortingContext = { ...this.sorting };

				WidgetRenderer.renderTable(
					this.widget,
					response,
					this.$table,
					true,
					true
				);

				this.normalizeFlatToolbar(selectedFilterValues);

				this.lastFlatResult = response?.data ?? response ?? null;
				this.decorateFlatTableCells(this.lastFlatResult);

				await this.initializeFilters(selectedFilterValues, version);

				if (this.tableConfig.showSearch !== false) {
					const $search = this.$root.find('.widget-table-filter[data-field-key="searchTerm"]');
					if ($search.length) {
						$search.val(selectedFilterValues.searchTerm ?? '');
					}
				}

				this.renderSummary(response);
			} catch (error) {
				if (version !== this.requestVersion) return;

				this.lastFlatResult = null;
				console.error('Report data request failed:', error);
				this.showError(
					error?.responseJSON?.message ||
					error.message ||
					'Unable to load report data.'
				);
			} finally {
				if (version === this.requestVersion) {
					this.$table.removeClass('opacity-50');
				}
			}
		}

		decorateFlatTableCells(flatData) {
			const items = Array.isArray(flatData?.items) ? flatData.items : [];
			if (!items.length) return;

			const $tbodyRows = this.$table.find('table tbody tr');
			if (!$tbodyRows.length) return;

			const visibleCols = Array.isArray(this.tableConfig.columns) && this.tableConfig.columns.length
				? this.tableConfig.columns.filter(c => c.visible !== false)
				: Object.keys(items[0]).map(k => ({ key: k }));

			const metricMap = new Map(
				(this.tableConfig.metricColumns || []).map(m => [String(m.key || '').toLowerCase(), m])
			);

			const groupByFields = Array.isArray(this.tableConfig.groupBy) ? this.tableConfig.groupBy : [];
			const canDrill = this.tableConfig.enableDrillThrough !== false && groupByFields.length > 0;

			$tbodyRows.each((rowIdx, trEl) => {
				const rowItem = items[rowIdx];
				if (!rowItem) return;
				const $tr = $(trEl);

				if (canDrill) {
					const drillFilters = {};
					groupByFields.forEach(gField => {
						const val = this.readCaseInsensitive(rowItem, gField);
						if (val !== undefined && val !== null) {
							drillFilters[gField] = val;
						}
					});
					if (Object.keys(drillFilters).length > 0) {
						$tr.addClass('js-flat-drill-row')
							.attr('data-drill-filters', JSON.stringify(drillFilters))
							.attr('title', 'Click to view underlying records');
					}
				}

				const $cells = $tr.find('td');
				const hasRowNumberCol =
					$tr.find('td').length === visibleCols.length + 1 &&
					this.$table.find('table thead th').first().text().trim() === '#';
				const cellOffset = hasRowNumberCol ? 1 : 0;

				visibleCols.forEach((col, colIdx) => {
					const colKey = String(col.key || '');
					const metricMeta = metricMap.get(colKey.toLowerCase());
					const fmt = col.formatString || metricMeta?.formatString || '';
					const showAs = metricMeta?.showValueAs || '';
					const cfRules = col.conditionalFormats || metricMeta?.conditionalFormats || [];

					if (!fmt && !showAs && (!cfRules || !cfRules.length)) return;

					const rawVal = this.readCaseInsensitive(rowItem, colKey);
					if (rawVal === undefined || rawVal === null) return;

					const $td = $cells.eq(colIdx + cellOffset);
					if (!$td.length) return;

					const formattedText = fmt || showAs
						? this.formatMatrixValue(rawVal, fmt || 'N0', showAs)
						: String(rawVal);

					const badgeClass = this.resolveConditionalBadge(rawVal, cfRules);
					if (badgeClass) {
						$td.html(`<span class="badge ${this.escape(badgeClass)}">${this.escape(formattedText)}</span>`);
					} else if (fmt || showAs) {
						$td.text(formattedText);
					}
				});
			});
		}

		async loadMatrix(pageNo, pageSize) {
			const version = ++this.requestVersion;
			const selectedFilterValues = this.collectFilters();
			const effectiveFilters = this.applyPresetFilters(selectedFilterValues);
			const request = this.buildRequest(pageNo, pageSize, effectiveFilters);

			this.$table.addClass('opacity-50');

			try {
				const response = await $.ajax({
					url: this.executeUrl,
					type: 'POST',
					contentType: 'application/json; charset=utf-8',
					data: JSON.stringify(request)
				});

				if (version !== this.requestVersion) return;

				if (!response || response.success === false || !response.data) {
					throw new Error(response?.message || 'Unable to execute matrix report.');
				}

				this.lastMatrixResult = response.data;
				this.pageNo = Number(response.data.page || pageNo || 1);
				this.pageSize = Number(response.data.pageSize || pageSize || this.pageSize || 10);

				this.renderMatrixTable(response.data, selectedFilterValues);

				await this.initializeFilters(selectedFilterValues, version);

				if (this.tableConfig.showSearch !== false) {
					const $search = this.$root.find('.widget-table-filter[data-field-key="searchTerm"]');
					if ($search.length) {
						$search.val(selectedFilterValues.searchTerm ?? '');
					}
				}

				if (Array.isArray(this.summaryConfig?.cards) && this.summaryConfig.cards.length) {
					this.renderSummary(response);
				}
			} catch (error) {
				if (version !== this.requestVersion) return;

				this.lastMatrixResult = null;
				console.error('Matrix report execution failed:', error);
				this.showError(
					error?.responseJSON?.message ||
					error.message ||
					'Unable to execute matrix report.'
				);
			} finally {
				if (version === this.requestVersion) {
					this.$table.removeClass('opacity-50');
				}
			}
		}

		async initializeFilters(selectedFilterValues, version) {
			const filtersConfig = Array.isArray(this.tableConfig.filters) ? this.tableConfig.filters : [];
			const dropdownFilters = filtersConfig.filter(f => !this.isRangeFilterType(f.type));
			if (!dropdownFilters.length) return;

			const legacyOrStaticFilters = dropdownFilters.filter(
				f => Boolean(f.dataProviderKey) || (Array.isArray(f.choices) && f.choices.length > 0)
			);
			const datasetFilters = dropdownFilters.filter(
				f => !f.dataProviderKey && (!Array.isArray(f.choices) || f.choices.length === 0)
			);

			if (legacyOrStaticFilters.length > 0 && typeof WidgetFilterManager !== 'undefined') {
				if (!this.filterManager) {
					this.filterManager = new WidgetFilterManager({
						container: this.$root,
						dataProvidersUrl: this.dataProvidersUrl,
						ignoreSearchTerm: true,
						onChange: () => this.load(1, this.pageSize)
					});
				}

				await this.filterManager.initialize(
					legacyOrStaticFilters,
					selectedFilterValues,
					() => version === this.requestVersion
				);
			}

			if (datasetFilters.length > 0) {
				await this.initializeDatasetFilters(datasetFilters, selectedFilterValues, version);
			}
		}

		async initializeDatasetFilters(datasetFilters, selectedFilterValues, version) {
			if (!this.datasetFilterOptionsUrl) return;

			for (const filter of datasetFilters) {
				if (version !== this.requestVersion) return;

				const $select = this.$root.find(`.widget-table-filter[data-field-key="${filter.key}"]`);
				if (!$select.length) continue;

				const label = filter.label || this.humanizeLabel(filter.key);
				const targetDatasetKey = String(filter.datasetKey || this.datasetKey || '').trim();
				const targetFieldKey = String(filter.datasetFieldKey || filter.key || '').trim();

				if (!targetDatasetKey || !targetFieldKey) continue;

				const parentFilters = {};
				if (filter.dependsOn) {
					const parentVal = selectedFilterValues[filter.dependsOn]
						?? this.$root.find(`.widget-table-filter[data-field-key="${filter.dependsOn}"]`).val();

					if (parentVal !== undefined && parentVal !== null && String(parentVal) !== '') {
						parentFilters[filter.dependsOn] = String(parentVal);
					} else {
						$select.empty()
							.append($('<option>', { value: '', text: `All ${label}` }))
							.prop('disabled', true);
						this.bindDatasetFilterChange($select, filter, datasetFilters);
						continue;
					}
				}

				$select.prop('disabled', false);

				const cacheKey = JSON.stringify({ targetDatasetKey, targetFieldKey, parentFilters });
				let options = this.datasetFilterCache.get(cacheKey);

				if (!options) {
					try {
						const resp = await $.ajax({
							url: this.datasetFilterOptionsUrl,
							type: 'POST',
							contentType: 'application/json; charset=utf-8',
							data: JSON.stringify({
								datasetKey: targetDatasetKey,
								fieldKey: targetFieldKey,
								parentFilters
							})
						});

						if (version !== this.requestVersion) return;
						options = resp?.success && Array.isArray(resp.data) ? resp.data : [];
						this.datasetFilterCache.set(cacheKey, options);
					} catch (err) {
						console.warn(`Failed to load filter options for ${filter.key}:`, err);
						options = [];
					}
				}

				const currentVal = selectedFilterValues[filter.key] != null
					? String(selectedFilterValues[filter.key])
					: '';

				$select.empty().append($('<option>', { value: '', text: `All ${label}` }));
				options.forEach(val => {
					$select.append($('<option>', { value: val, text: val }));
				});

				if (currentVal && options.includes(currentVal)) {
					$select.val(currentVal);
				} else {
					$select.val('');
				}

				this.bindDatasetFilterChange($select, filter, datasetFilters);
			}
		}

		toggleCrossFilter(field, value) {
			const normField = String(field || '').trim();
			const normValue = value == null ? '' : String(value).trim();
			if (!normField || !normValue) return;

			const isSame =
				this.crossFilter &&
				this.crossFilter.field.toLowerCase() === normField.toLowerCase() &&
				this.crossFilter.value.toLowerCase() === normValue.toLowerCase();

			if (isSame) {
				this.clearCrossFilter();
				return;
			}

			this.crossFilter = { field: normField, value: normValue };

			const $matchingSelect = this.$root.find(`.widget-table-filter[data-field-key="${normField}"]`);
			if ($matchingSelect.length && $matchingSelect.is('select')) {
				$matchingSelect.val(normValue);
			}

			this.load(1, this.pageSize);
		}

		clearCrossFilter() {
			if (this.crossFilter) {
				const $matchingSelect = this.$root.find(`.widget-table-filter[data-field-key="${this.crossFilter.field}"]`);
				if ($matchingSelect.length && $matchingSelect.is('select')) {
					$matchingSelect.val('');
				}
			}
			this.crossFilter = null;
			this.load(1, this.pageSize);
		}

		renderCrossFilterBanner() {
			this.$root.find('.report-cross-filter-banner').remove();
			if (!this.crossFilter) return;

			const label = this.humanizeLabel(this.crossFilter.field);
			const $banner = $(`
                <div class="report-cross-filter-banner d-flex align-items-center justify-content-between bg-primary bg-opacity-10 border border-primary-subtle rounded px-3 py-2 mb-3 small">
                    <div>
                        <i class="fas fa-filter text-primary me-2"></i>
                        <span class="text-muted">Filtered by chart selection:</span>
                        <strong class="text-primary ms-1">${this.escape(label)} = ${this.escape(this.crossFilter.value)}</strong>
                    </div>
                    <button type="button" class="btn btn-sm btn-outline-primary py-0 px-2" id="btnClearCrossFilter">
                        Clear <i class="fas fa-times ms-1"></i>
                    </button>
                </div>
            `);

			this.$table.before($banner);
		}

		normalizeFlatToolbar(selectedFilterValues = {}) {
			const filtersConfig = Array.isArray(this.tableConfig.filters) ? this.tableConfig.filters : [];
			const rangeFilters = filtersConfig.filter(f => this.isRangeFilterType(f.type));
			let $filtersRoot = this.$table.find('.table-widget-filters').first();

			// WidgetRenderer only builds filter controls for dropdown/cascade filters.
			// Create the same disclosure wrapper for flat reports that have only range filters.
			if (rangeFilters.length && !$filtersRoot.length) {
				const panelId = `report-${this.reportId || 'current'}-flat-filter-panel`;
				$filtersRoot = $(`
					<div class="table-widget-filters">
						<div class="table-widget-filter-toolbar">
							<button type="button" class="table-widget-filters-toggle" aria-expanded="false" aria-controls="${this.escape(panelId)}">
								<i class="bi bi-funnel" aria-hidden="true"></i><span>Filters</span>
							</button>
							<div class="widget-table-export-slot"></div>
						</div>
						<div id="${this.escape(panelId)}" class="table-widget-filter-panel d-none"><div class="row g-2"></div></div>
					</div>
				`).prependTo(this.$table);
			}

			let $toolbar = this.$table.find('.widget-table-toolbar, .table-widget-filter-toolbar').first();
			const hasSearch = this.tableConfig.showSearch !== false;
			if (!$toolbar.length && (filtersConfig.length || hasSearch)) {
				$toolbar = $('<div class="table-widget-filter-toolbar d-flex flex-wrap align-items-end gap-2 mb-3"></div>')
					.prependTo(this.$table);
			}
			if (!$toolbar.length) return;

			$toolbar
				.removeClass('flex-column')
				.addClass('d-flex flex-column flex-lg-row align-items-stretch align-items-lg-end justify-content-between gap-3 mb-3');

			const filterMetaMap = new Map(filtersConfig.map(f => [String(f.key).toLowerCase(), f]));

			$toolbar.find('select.widget-table-filter').each((_, el) => {
				const $sel = $(el);
				if ($sel.parent().hasClass('report-filter-field-group')) return;

				const fieldKey = String($sel.attr('data-field-key') || '');
				const meta = filterMetaMap.get(fieldKey.toLowerCase());
				const labelText = meta?.label || this.humanizeLabel(fieldKey);

				$sel.addClass('w-auto')
					.css({ 'min-width': '170px', 'max-width': '240px' });

				const $group = $('<div class="d-flex flex-column report-filter-field-group"></div>');
				const $lbl = $('<label class="form-label small fw-semibold text-muted mb-1"></label>').text(labelText);
				$sel.before($group);
				$group.append($lbl, $sel);
			});

			if (rangeFilters.length) {
				let $panelRow = this.$table.find('.table-widget-filter-panel > .row').first();
				if (!$panelRow.length) {
					const panelId = `report-${this.reportId || 'current'}-flat-filter-panel`;
					$filtersRoot = this.$table.find('.table-widget-filters').first();
					if (!$filtersRoot.length) {
						$filtersRoot = $('<div class="table-widget-filters"></div>').prependTo(this.$table);
					}
					let $panel = $filtersRoot.find('.table-widget-filter-panel').first();
					if (!$panel.length) {
						$panel = $(`<div id="${this.escape(panelId)}" class="table-widget-filter-panel d-none"></div>`).appendTo($filtersRoot);
					}
					$panelRow = $('<div class="row g-2"></div>').appendTo($panel);
				}
				$panelRow.addClass('report-range-filter-row').css({
					display: 'flex',
					flexWrap: 'wrap',
					alignItems: 'flex-end',
					gap: '0.75rem'
				});

				rangeFilters.forEach(filter => {
					const selector = `.widget-range-filter[data-field-key="${this.escape(filter.key)}"]`;
					if ($panelRow.find(selector).length) {
						const $existing = $panelRow.find(selector).closest('.report-range-filter-column');
						if ($existing.length) $existing.remove();
						else $panelRow.find(selector).closest('.d-flex.flex-column').remove();
					}
					const $rangeColumn = $('<div class="col-12 col-md-6 col-xl-4 report-range-filter-column"></div>')
						.css({ width: 'max-content', maxWidth: 'none', minWidth: 'max-content', flex: '0 0 auto', padding: 0 })
						.append(this.renderRangeFilterControl(filter, selectedFilterValues[filter.key]));
					$panelRow.append($rangeColumn);
				});
			}

			const $filterToggle = this.$table.find('.table-widget-filters-toggle').first();
			const $filterPanel = this.$table.find('.table-widget-filter-panel').first();
			if ($filterToggle.length && $filterPanel.length) {
				$filterToggle.attr('aria-expanded', String(this.filterPanelExpanded));
				$filterPanel.toggleClass('d-none', !this.filterPanelExpanded);
			}

			const hasFilters = filtersConfig.length > 0;

			if ((hasFilters || hasSearch) && !$toolbar.find('#btnResetReportFilters').length) {
				const $searchWrapper = $toolbar.find('.widget-table-filter[data-field-key="searchTerm"]').closest('.input-group');
				const $resetBtn = $(`
                    <button type="button"
                            class="btn btn-sm btn-outline-secondary text-nowrap widget-table-reset"
                            id="btnResetReportFilters"
                            title="Reset filters and search">
                        <i class="bi bi-arrow-counterclockwise me-1"></i> Reset
                    </button>
                `);

				const $rightGroup = $('<div class="d-flex flex-wrap align-items-end gap-2 ms-lg-auto"></div>');

				if ($searchWrapper.length) {
					$searchWrapper.css('width', '240px');
					const $searchGroup = $('<div class="d-flex flex-column"></div>').append(
						$('<label class="form-label small fw-semibold text-muted mb-1">Search</label>'),
						$searchWrapper
					);
					$searchWrapper.before($rightGroup);
					$rightGroup.append($searchGroup, $resetBtn);
				} else {
					$toolbar.append($rightGroup.append($resetBtn));
				}
			}
		}

		isRangeFilterType(type) {
			const t = String(type || '').toLowerCase();
			return t === 'daterange' || t === 'numberrange';
		}

		renderRangeFilterControl(filter, restoredVal = null) {
			const type = String(filter.type || '').toLowerCase();
			const isDate = type === 'daterange';
			const label = filter.label || this.humanizeLabel(filter.key);
			const fromVal = restoredVal && typeof restoredVal === 'object' ? (restoredVal.from ?? restoredVal.min ?? '') : '';
			const toVal = restoredVal && typeof restoredVal === 'object' ? (restoredVal.to ?? restoredVal.max ?? '') : '';
			const inputWidth = isDate ? 'width: 145px; flex: 0 0 145px;' : 'width: 100px; flex: 0 0 100px;';

			return $(`
                <div class="d-flex flex-column flex-shrink-0">
                    <label class="form-label small fw-semibold text-muted mb-1">${this.escape(label)}</label>
                    <div class="input-group input-group-sm flex-nowrap w-auto widget-range-filter"
                         data-widget-id="${this.escape(this.widget.DashboardWidgetID)}"
                         data-field-key="${this.escape(filter.key)}"
                         data-filter-type="${this.escape(filter.type)}"
                         style="white-space: nowrap;">
                        <input type="${isDate ? 'date' : 'number'}"
                               ${isDate ? `style="${inputWidth}"` : `step="any" style="${inputWidth}" placeholder="Min"`}
                               class="form-control widget-range-from"
                               value="${this.escape(fromVal)}"
                               aria-label="${this.escape(label)} From">
                        <span class="input-group-text bg-light px-2">–</span>
                        <input type="${isDate ? 'date' : 'number'}"
                               ${isDate ? `style="${inputWidth}"` : `step="any" style="${inputWidth}" placeholder="Max"`}
                               class="form-control widget-range-to"
                               value="${this.escape(toVal)}"
                               aria-label="${this.escape(label)} To">
                    </div>
                </div>
            `);
		}

		bindDatasetFilterChange($select, filter, allDatasetFilters) {
			$select
				.off('change.datasetFilter')
				.on('change.datasetFilter', () => {
					const clearDependents = (parentKey) => {
						allDatasetFilters
							.filter(f => f.dependsOn === parentKey)
							.forEach(child => {
								this.$root.find(`.widget-table-filter[data-field-key="${child.key}"]`).val('');
								clearDependents(child.key);
							});
					};
					clearDependents(filter.key);
					this.load(1, this.pageSize);
				});
		}

		getMatrixMetrics(matrixCfg) {
			const list = Array.isArray(matrixCfg?.metrics) && matrixCfg.metrics.length
				? matrixCfg.metrics
				: [{ key: 'count', field: '', label: 'Total', function: 'Count', format: 'N0' }];

			return list.map((m, idx) => ({
				key: String(m?.key || `metric_${idx}`),
				field: String(m?.field || ''),
				label: String(m?.label || m?.field || 'Total'),
				function: String(m?.function || 'Sum'),
				format: String(m?.format || 'N0'),
				showValueAs: String(m?.showValueAs || 'None'),
				conditionalFormats: Array.isArray(m?.conditionalFormats) ? m.conditionalFormats : []
			}));
		}

		getMetricMetaForKey(key, metrics) {
			if (!Array.isArray(metrics) || !metrics.length) {
				return { format: 'N0', showValueAs: 'None', conditionalFormats: [] };
			}
			if (metrics.length === 1) return metrics[0];

			const strKey = String(key || '').toLowerCase();
			const found = metrics.find(m => strKey.endsWith(`__${m.key.toLowerCase()}`));
			return found || metrics[0];
		}

		getHeaderDepth(nodes) {
			if (!Array.isArray(nodes) || !nodes.length) return 0;
			let maxChild = 0;
			nodes.forEach(n => {
				if (Array.isArray(n.children) && n.children.length) {
					maxChild = Math.max(maxChild, this.getHeaderDepth(n.children));
				}
			});
			return 1 + maxChild;
		}

		buildCellDrillFilters(rowDims, rowGroups, colGroups, colKey, isMultiMetric) {
			const filters = {};
			rowGroups.forEach(rg => {
				const v = this.readCaseInsensitive(rowDims, rg.field);
				if (v !== undefined && v !== null) {
					filters[rg.field] = v;
				}
			});

			const parts = String(colKey || '').split('__');
			if (isMultiMetric && parts.length > 1) {
				parts.pop();
			}

			if (colGroups[0] && parts[0] && parts[0].toLowerCase() !== 'total') {
				filters[colGroups[0].field] = parts[0];
			}
			if (colGroups[1] && parts[1] && parts[1].toLowerCase() !== 'total') {
				filters[colGroups[1].field] = parts[1];
			}

			return filters;
		}

		renderMatrixCellContent(val, metricMeta) {
			const text = this.formatMatrixValue(val, metricMeta.format, metricMeta.showValueAs);
			const badgeClass = this.resolveConditionalBadge(val, metricMeta.conditionalFormats);
			if (badgeClass) {
				return `<span class="badge ${this.escape(badgeClass)}">${this.escape(text)}</span>`;
			}
			return this.escape(text);
		}

		renderMatrixTable(executionResult, selectedFilterValues = {}) {
			const matrixCfg = this.tableConfig.matrix || {};
			const rowGroups = Array.isArray(matrixCfg.rowGroups) ? matrixCfg.rowGroups : [];
			const colGroups = Array.isArray(matrixCfg.columnGroups) ? matrixCfg.columnGroups : [];
			const metrics = this.getMatrixMetrics(matrixCfg);
			const isMultiMetric = metrics.length > 1;
			const singleMetricLabel = !isMultiMetric ? String(metrics[0]?.label || '').trim() : '';
			const subTotalLabel = matrixCfg.columnSubTotalLabel || 'Total';
			const canDrill = this.tableConfig.enableDrillThrough !== false;

			const columnHeaders = Array.isArray(executionResult.columnHeaders) ? executionResult.columnHeaders : [];
			const leafKeys = Array.isArray(executionResult.leafColumnKeys) ? executionResult.leafColumnKeys : [];
			const rows = Array.isArray(executionResult.rows) ? executionResult.rows : [];
			const columnGrandTotals = executionResult.columnGrandTotals || {};
			const subCategoryGrandTotals = executionResult.subCategoryGrandTotals || {};

			const showSearch = this.tableConfig.showSearch !== false;
			const showPagination = this.tableConfig.showPagination !== false;

			let $toolbar = this.$table.find('.widget-table-toolbar');
			if (!$toolbar.length) {
				$toolbar = $('<div class="widget-table-toolbar d-flex flex-column flex-lg-row align-items-stretch align-items-lg-end justify-content-between gap-3 mb-3"></div>');
				const $filterSlot = $('<div class="d-flex flex-wrap align-items-end gap-3"></div>');

				if (Array.isArray(this.tableConfig.filters) && this.tableConfig.filters.length) {
					this.tableConfig.filters.forEach(filter => {
						if (this.isRangeFilterType(filter.type)) {
							$filterSlot.append(
								this.renderRangeFilterControl(filter, selectedFilterValues[filter.key])
							);
							return;
						}

						const filterLabel = filter.label || this.humanizeLabel(filter.key);
						const $group = $('<div class="d-flex flex-column"></div>');
						$group.append(
							$('<label class="form-label small fw-semibold text-muted mb-1"></label>').text(filterLabel)
						);

						const $select = $(`
                    <select class="form-select form-select-sm w-auto widget-table-filter"
                            style="min-width: 170px; max-width: 240px;"
                            data-widget-id="${this.escape(this.widget.DashboardWidgetID)}"
                            data-field-key="${this.escape(filter.key)}"
                            data-filter-type="${this.escape(filter.type || 'dropdown')}">
                        <option value="">All ${this.escape(filterLabel)}</option>
                    </select>`);

						if (!filter.dataProviderKey && Array.isArray(filter.choices) && filter.choices.length) {
							filter.choices.forEach(choice => {
								const val = typeof choice === 'object' ? (choice.value ?? choice.id ?? '') : String(choice);
								const lbl = typeof choice === 'object' ? (choice.label ?? choice.name ?? val) : String(choice);
								$select.append($('<option>', { value: val, text: lbl }));
							});
							const restored = selectedFilterValues[filter.key];
							if (restored !== undefined && restored !== null) {
								$select.val(String(restored));
							}
						}

						$group.append($select);
						$filterSlot.append($group);
					});
				}

				$toolbar.append($filterSlot);

				const hasFilters = Array.isArray(this.tableConfig.filters) && this.tableConfig.filters.length > 0;
				if (showSearch || hasFilters) {
					const $rightActions = $('<div class="d-flex flex-wrap align-items-end gap-2 ms-lg-auto"></div>');

					if (showSearch) {
						const placeholder = `Search ${rowGroups.map(r => r.label || r.field).join(', ') || 'records'}...`;
						$rightActions.append(`
                    <div class="d-flex flex-column">
                        <label class="form-label small fw-semibold text-muted mb-1">Search</label>
                        <div class="input-group input-group-sm" style="width: 240px;">
                            <span class="input-group-text"><i class="fas fa-search"></i></span>
                            <input type="search"
                                   class="form-control widget-table-filter"
                                   style="width: 1%; min-width: 0;"
                                   data-widget-id="${this.escape(this.widget.DashboardWidgetID)}"
                                   data-field-key="searchTerm"
                                   placeholder="${this.escape(placeholder)}">
                        </div>
                    </div>
                `);
					}

					$rightActions.append(`
                <button type="button"
                        class="btn btn-sm btn-outline-secondary text-nowrap widget-table-reset"
                        id="btnResetReportFilters"
                        title="Reset filters and search">
                    <i class="bi bi-arrow-counterclockwise me-1"></i> Reset
                </button>
            `);

					$toolbar.append($rightActions);
				}
			}

			const $wrapper = $('<div class="table-responsive matrix-table-wrapper"></div>');
			const $tableEl = $('<table class="table table-hover align-middle mb-0 matrix-report-table"></table>');
			const $thead = $('<thead></thead>');
			const $tbody = $('<tbody></tbody>');
			const $tfoot = $('<tfoot></tfoot>');

			const hasSubDimension = colGroups.length > 1;
			const subGroup = hasSubDimension ? colGroups[1] : null;
			const expectedSubValues = Array.isArray(subGroup?.expectedValues) ? subGroup.expectedValues : [];
			const expectedHeaderDepth = 1 + (hasSubDimension ? 1 : 0) + (isMultiMetric ? 1 : 0);
			const headerDepth = Math.max(expectedHeaderDepth, this.getHeaderDepth(columnHeaders));

			const headerRows = Array.from({ length: headerDepth }, () => $('<tr></tr>'));

			rowGroups.forEach(rg => {
				headerRows[0].append(
					$('<th class="matrix-sticky-col"></th>')
						.attr('rowspan', headerDepth)
						.text(rg.label || rg.field)
				);
			});

			const appendHeaderLevel = (nodes, level, ancestorIsSubTotal = false) => {
				nodes.forEach(node => {
					const hasKids = Array.isArray(node.children) && node.children.length > 0;
					const isSubTotal = ancestorIsSubTotal || String(node.key || '').endsWith('__Total') || String(node.key || '').includes('__Total__');
					const isLeaf = !hasKids;
					const rowSpan = isLeaf ? (headerDepth - level) : 1;
					const colSpan = hasKids ? Math.max(1, Number(node.colSpan || node.children.length)) : 1;

					const $th = $('<th></th>')
						.addClass(isLeaf ? 'text-end' : 'text-center')
						.addClass(isSubTotal ? 'matrix-cell-subtotal' : '')
						.text(node.label || node.key);

					if (rowSpan > 1) $th.attr('rowspan', rowSpan);
					if (colSpan > 1) $th.attr('colspan', colSpan);

					headerRows[level].append($th);

					if (hasKids) {
						appendHeaderLevel(node.children, level + 1, isSubTotal);
					}
				});
			};

			appendHeaderLevel(columnHeaders, 0, false);

			let grandTotalColCount = 0;
			if (matrixCfg.showRowGrandTotal) {
				if (hasSubDimension && expectedSubValues.length > 0) {
					const perSubCols = isMultiMetric ? metrics.length : 1;
					const totalSpan = (expectedSubValues.length + 1) * perSubCols;
					grandTotalColCount = totalSpan;

					headerRows[0].append(
						$('<th class="text-center matrix-cell-grandtotal">Grand Total</th>')
							.attr('colspan', totalSpan)
					);

					expectedSubValues.forEach(ev => {
						const $subTh = $('<th class="matrix-cell-grandtotal"></th>')
							.addClass(isMultiMetric ? 'text-center' : 'text-end')
							.text(ev.label || ev.value);
						if (isMultiMetric) {
							$subTh.attr('colspan', metrics.length);
							metrics.forEach(m => {
								headerRows[2].append($('<th class="text-end matrix-cell-grandtotal"></th>').text(m.label));
							});
						} else if (headerDepth > 2) {
							$subTh.attr('rowspan', headerDepth - 1);
						}
						headerRows[1].append($subTh);
					});

					const $totSubTh = $('<th class="matrix-cell-grandtotal"></th>')
						.addClass(isMultiMetric ? 'text-center' : 'text-end')
						.text(subTotalLabel);
					if (isMultiMetric) {
						$totSubTh.attr('colspan', metrics.length);
						metrics.forEach(m => {
							headerRows[2].append($('<th class="text-end matrix-cell-grandtotal"></th>').text(m.label));
						});
					} else if (headerDepth > 2) {
						$totSubTh.attr('rowspan', headerDepth - 1);
					}
					headerRows[1].append($totSubTh);
				} else if (isMultiMetric) {
					grandTotalColCount = metrics.length;
					headerRows[0].append(
						$('<th class="text-center matrix-cell-grandtotal">Grand Total</th>')
							.attr('colspan', metrics.length)
					);
					metrics.forEach(m => {
						const $mTh = $('<th class="text-end matrix-cell-grandtotal"></th>').text(m.label);
						if (headerDepth > 2) $mTh.attr('rowspan', headerDepth - 1);
						headerRows[1].append($mTh);
					});
				} else {
					grandTotalColCount = 1;
					headerRows[0].append(
						$('<th class="text-end matrix-cell-grandtotal"></th>')
							.attr('rowspan', headerDepth)
							.text(singleMetricLabel || 'Total')
					);
				}
			}

			headerRows.forEach($tr => $thead.append($tr));

			if (!rows.length) {
				const totalCols = rowGroups.length + leafKeys.length + grandTotalColCount;
				$tbody.append(
					`<tr><td colspan="${Math.max(1, totalCols)}" class="text-center text-muted py-4">No records found.</td></tr>`
				);
			} else {
				rows.forEach(row => {
					const $tr = $('<tr></tr>');
					const dims = row.rowDimensions || {};
					const cells = row.cells || {};
					const rowTotals = row.rowGrandTotals || {};

					rowGroups.forEach(rg => {
						const val = this.readCaseInsensitive(dims, rg.field) ?? '';
						$tr.append($('<td class="matrix-sticky-col"></td>').text(val));
					});

					leafKeys.forEach(colKey => {
						const val = this.readCaseInsensitive(cells, colKey) ?? 0;
						const isSubTotal = String(colKey).endsWith('__Total') || String(colKey).includes('__Total__');
						const metricMeta = this.getMetricMetaForKey(colKey, metrics);
						const $td = $('<td class="text-end"></td>')
							.addClass(isSubTotal ? 'matrix-cell-subtotal' : '')
							.html(this.renderMatrixCellContent(val, metricMeta));

						if (canDrill) {
							const drillFilters = this.buildCellDrillFilters(dims, rowGroups, colGroups, colKey, isMultiMetric);
							if (Object.keys(drillFilters).length > 0) {
								$td.addClass('js-matrix-drill-cell')
									.attr('data-drill-filters', JSON.stringify(drillFilters))
									.attr('title', 'Click to inspect underlying records');
							}
						}

						$tr.append($td);
					});

					if (matrixCfg.showRowGrandTotal) {
						if (hasSubDimension && expectedSubValues.length > 0) {
							expectedSubValues.forEach(ev => {
								if (isMultiMetric) {
									metrics.forEach(m => {
										const subVal = this.readCaseInsensitive(rowTotals, `${ev.value}__${m.key}`) ?? 0;
										$tr.append(
											$('<td class="text-end matrix-cell-grandtotal"></td>')
												.html(this.renderMatrixCellContent(subVal, m))
										);
									});
								} else {
									const subVal = this.readCaseInsensitive(rowTotals, ev.value) ?? 0;
									$tr.append(
										$('<td class="text-end matrix-cell-grandtotal"></td>')
											.html(this.renderMatrixCellContent(subVal, metrics[0]))
									);
								}
							});
						}

						if (isMultiMetric) {
							metrics.forEach(m => {
								const totalVal = this.readCaseInsensitive(rowTotals, `Total__${m.key}`) ?? 0;
								$tr.append(
									$('<td class="text-end matrix-cell-grandtotal"></td>')
										.html(this.renderMatrixCellContent(totalVal, m))
								);
							});
						} else {
							const totalVal = this.readCaseInsensitive(rowTotals, 'Total') ?? 0;
							$tr.append(
								$('<td class="text-end matrix-cell-grandtotal"></td>')
									.html(this.renderMatrixCellContent(totalVal, metrics[0]))
							);
						}
					}

					$tbody.append($tr);
				});
			}

			if (matrixCfg.showColumnGrandTotal && rows.length > 0) {
				const $trFoot = $('<tr></tr>');
				$trFoot.append(
					$('<td class="matrix-sticky-col">Total</td>')
						.attr('colspan', Math.max(1, rowGroups.length))
				);

				leafKeys.forEach(colKey => {
					const val = this.readCaseInsensitive(columnGrandTotals, colKey) ?? 0;
					const isSubTotal = String(colKey).endsWith('__Total') || String(colKey).includes('__Total__');
					const metricMeta = this.getMetricMetaForKey(colKey, metrics);
					$trFoot.append(
						$('<td class="text-end"></td>')
							.addClass(isSubTotal ? 'matrix-cell-subtotal' : '')
							.html(this.renderMatrixCellContent(val, metricMeta))
					);
				});

				if (matrixCfg.showRowGrandTotal) {
					if (hasSubDimension && expectedSubValues.length > 0) {
						expectedSubValues.forEach(ev => {
							if (isMultiMetric) {
								metrics.forEach(m => {
									const subGrandSum = this.readCaseInsensitive(subCategoryGrandTotals, `${ev.value}__${m.key}`) ?? 0;
									$trFoot.append(
										$('<td class="text-end matrix-cell-grandtotal"></td>')
											.html(this.renderMatrixCellContent(subGrandSum, m))
									);
								});
							} else {
								const subGrandSum = this.readCaseInsensitive(subCategoryGrandTotals, ev.value) ?? 0;
								$trFoot.append(
									$('<td class="text-end matrix-cell-grandtotal"></td>')
										.html(this.renderMatrixCellContent(subGrandSum, metrics[0]))
								);
							}
						});
					}

					if (isMultiMetric) {
						metrics.forEach(m => {
							const overallGrand = this.readCaseInsensitive(columnGrandTotals, `GrandTotal__${m.key}`) ?? 0;
							$trFoot.append(
								$('<td class="text-end matrix-cell-grandtotal"></td>')
									.html(this.renderMatrixCellContent(overallGrand, m))
							);
						});
					} else {
						const overallGrand = this.readCaseInsensitive(columnGrandTotals, 'GrandTotal') ?? 0;
						$trFoot.append(
							$('<td class="text-end matrix-cell-grandtotal"></td>')
								.html(this.renderMatrixCellContent(overallGrand, metrics[0]))
						);
					}
				}

				$tfoot.append($trFoot);
			}

			$tableEl.append($thead, $tbody);
			if ($tfoot.children().length) {
				$tableEl.append($tfoot);
			}
			$wrapper.append($tableEl);

			$toolbar.detach();
			this.$table.empty();
			const hasMatrixFilters = showSearch || (Array.isArray(this.tableConfig.filters) && this.tableConfig.filters.length > 0);
			if (hasMatrixFilters) {
				const panelId = `report-${this.reportId || 'current'}-matrix-filter-panel`;
				const expanded = this.filterPanelExpanded;
				const $filterBlock = $('<div class="table-widget-filters report-matrix-filters"></div>');
				const $filterToolbar = $('<div class="table-widget-filter-toolbar"></div>').append(`
					<button type="button"
					        class="table-widget-filters-toggle report-matrix-filters-toggle"
					        aria-expanded="${expanded}"
					        aria-controls="${this.escape(panelId)}">
						<i class="bi bi-funnel" aria-hidden="true"></i><span>Filters</span>
					</button>
				`);
				const $filterPanel = $(`<div id="${this.escape(panelId)}" class="table-widget-filter-panel${expanded ? '' : ' d-none'}"></div>`)
					.append($toolbar);
				$filterBlock.append($filterToolbar, $filterPanel);
				this.$table.append($filterBlock);
			} else {
				this.$table.append($toolbar);
			}

			if (singleMetricLabel && singleMetricLabel.toLowerCase() !== 'total') {
				this.$table.append(
					$('<div class="d-flex align-items-center mb-2 matrix-metric-caption"></div>').append(
						$('<span class="badge bg-primary bg-opacity-10 text-primary border border-primary-subtle fw-normal px-2 py-1"></span>')
							.text(`Metric: ${singleMetricLabel}`)
					)
				);
			}

			this.$table.append($wrapper);

			const paginationModule = window.Platform?.DynamicDashboard?.Pagination;
			if (showPagination && paginationModule && typeof paginationModule.render === 'function') {
				const page = Number(executionResult.page || this.pageNo || 1);
				const pageSize = Number(executionResult.pageSize || this.pageSize || 10);
				const totalCount = Number(executionResult.totalCount ?? rows.length);
				const totalPages = Number(executionResult.totalPages || Math.max(1, Math.ceil(totalCount / pageSize)));

				const $paginationHost = $('<div class="tdd-pagination-container mt-3"></div>')
					.attr('data-tdd-context-id', this.widget.DashboardWidgetID)
					.attr('data-tdd-page', page)
					.attr('data-tdd-page-size', pageSize)
					.attr('data-tdd-total-count', totalCount);

				const $pagination = paginationModule.render({
					page,
					pageSize,
					totalCount,
					totalPages,
					hasPreviousPage: executionResult.hasPreviousPage ?? (page > 1),
					hasNextPage: executionResult.hasNextPage ?? (page < totalPages),
					contextId: this.widget.DashboardWidgetID,
					pageSizes: [50, 100, 250, 500]
				});

				$paginationHost.append($pagination);
				this.$table.append($paginationHost);
			}
		}

		async openDrillThroughModal(drillFilters, pageNo = 1) {
			const modalEl = document.getElementById('reportDrillThroughModal');
			if (!modalEl) return;

			const summaryText = Object.entries(drillFilters || {})
				.map(([key, value]) => `${this.humanizeLabel(key)}: ${value}`)
				.join(' | ');
			$(modalEl).find('#drillThroughModalSubtitle').text(summaryText || 'Filtered records');

			const dateGrains = {};
			const matrixCfg = this.tableConfig.matrix || {};
			(matrixCfg.rowGroups || []).forEach(group => {
				if (group.dateGrain) dateGrains[group.field] = group.dateGrain;
			});
			(matrixCfg.columnGroups || []).forEach(group => {
				if (group.dateGrain) dateGrains[group.field] = group.dateGrain;
			});
			if (this.tableConfig.groupByDateGrains) {
				Object.assign(dateGrains, this.tableConfig.groupByDateGrains);
			}

			const drillConfig = this.tableConfig.drillThroughConfiguration || {};
			this.drillThroughState.filters = { ...(drillFilters || {}) };
			this.drillThroughState.dateGrains = dateGrains;
			this.drillThroughState.pageNo = Number(pageNo) > 0 ? Number(pageNo) : 1;
			this.drillThroughState.pageSize = Number(drillConfig.pageSize) > 0
				? Number(drillConfig.pageSize)
				: 15;
			this.drillThroughState.sorting = { field: '', direction: 'asc' };
			this.drillThroughState.searchTerm = '';

			// WidgetRenderer owns the table pagination and record-count UI.
			bootstrap.Modal.getOrCreateInstance(modalEl).show();

			await this.loadDrillThrough(this.drillThroughState.pageNo);
		}

		async loadDrillThrough(pageNo = 1) {
			const modalEl = document.getElementById('reportDrillThroughModal');
			if (!modalEl) return;

			const state = this.drillThroughState;
			state.pageNo = Number(pageNo) > 0 ? Number(pageNo) : 1;

			const $container = $(modalEl).find('.table-responsive').first();
			if (!$container.length) return;

			if (typeof WidgetRenderer === 'undefined' || typeof WidgetRenderer.renderTable !== 'function') {
				$container.html('<div class="widget-message widget-message-warning small">WidgetRenderer is not available.</div>');
				return;
			}

			const version = ++state.requestVersion;
			const baseFilters = this.applyPresetFilters(this.collectFilters());
			const searchFilterKey = Object.keys(baseFilters).find(key => key.toLowerCase() === 'searchterm');
			if (searchFilterKey) delete baseFilters[searchFilterKey];
			const request = {
				query: {
					pageNo: state.pageNo,
					pageSize: state.pageSize,
					searchTerm: state.searchTerm || null,
					sortBy: state.sorting.field || null,
					sortDirection: state.sorting.field ? state.sorting.direction : null
				},
				filters: baseFilters,
				drillThroughFilters: state.filters,
				drillThroughDateGrains: state.dateGrains
			};

			if (this.previewConfig && this.previewConfig.datasetDefinitionID) {
				request.datasetDefinitionID = Number(this.previewConfig.datasetDefinitionID);
				request.reportKey = this.previewConfig.reportKey || null;
				request.reportName = this.previewConfig.reportName || null;
				request.tableConfiguration = this.tableConfig || {};
			}

			$container.addClass('opacity-50');
			try {
				const resp = await $.ajax({
					url: this.executeUrl,
					type: 'POST',
					contentType: 'application/json; charset=utf-8',
					data: JSON.stringify(request)
				});

				if (version !== state.requestVersion) return;
				if (resp?.success === false) {
					throw new Error(resp.message || 'Unable to load drill-through records.');
				}

				const data = resp?.data || resp || {};
				const items = Array.isArray(data.items) ? data.items : [];
				state.pageNo = Number(data.page || state.pageNo);
				state.pageSize = Number(data.pageSize || state.pageSize);

				const drillConfig = this.tableConfig.drillThroughConfiguration || {};
				const configuredColumns = Array.isArray(drillConfig.columns)
					? drillConfig.columns
						.filter(column => column && column.visible !== false)
						.map(column => ({
							...column,
							visible: true,
							label: String(column.label || '').trim() || this.humanizeLabel(column.key)
						}))
					: [];

				const drillWidget = {
					DashboardWidgetID: `report-${this.reportId || 'current'}-drill-through`,
					WidgetName: 'Drill-Through Records',
					WidgetType: 'Table',
					DefaultConfig: {
						data: { itemsPath: 'items' },
						columns: configuredColumns,
						filters: [],
						showSearch: drillConfig.showSearch === true,
						searchOutsideFilters: true,
						showPagination: drillConfig.showPagination !== false,
						pageSize: state.pageSize,
						export: { enabled: false }
					},
					SortingContext: { ...state.sorting }
				};

				WidgetRenderer.renderTable(drillWidget, data, $container);
				$container.find('.widget-table-filter[data-field-key="searchTerm"]').val(state.searchTerm);

			} catch (error) {
				if (version !== state.requestVersion) return;
				console.error('Drill-through data request failed:', error);
				$container.html(`<div class="widget-message widget-message-danger small">${this.escape(
					error?.responseJSON?.message || error.message || 'Unable to load drill-through records.'
				)}</div>`);
			} finally {
				if (version === state.requestVersion) {
					$container.removeClass('opacity-50');
				}
			}
		}

		humanizeLabel(key) {
			return String(key || '')
				.replace(/([a-z0-9])([A-Z])/g, '$1 $2')
				.replace(/^./, s => s.toUpperCase());
		}

		readCaseInsensitive(obj, key) {
			if (!obj || !key) return undefined;
			if (Object.prototype.hasOwnProperty.call(obj, key)) return obj[key];
			const lowerKey = String(key).toLowerCase();
			const found = Object.keys(obj).find(k => k.toLowerCase() === lowerKey);
			return found ? obj[found] : undefined;
		}

		formatMatrixValue(value, format, showValueAs = '') {
			const upperFmt = String(format || '').toUpperCase();
			if (upperFmt === 'TEXT' || (typeof value === 'string' && value.trim() !== '' && !Number.isFinite(Number(value)))) {
				return value == null ? '' : String(value);
			}
			const num = Number(value ?? 0);
			if (!Number.isFinite(num)) return value == null ? '0' : String(value);
			const isPct = upperFmt === 'P2' || upperFmt.includes('%') ||
				['percentofcolumntotal', 'percentofrowtotal', 'percentofgrandtotal'].includes(String(showValueAs || '').toLowerCase());

			if (isPct) {
				return `${num.toLocaleString('en-IN', { minimumFractionDigits: 2, maximumFractionDigits: 2 })}%`;
			}
			if (upperFmt === 'N2') {
				return num.toLocaleString('en-IN', { minimumFractionDigits: 2, maximumFractionDigits: 2 });
			}
			return num.toLocaleString('en-IN', { maximumFractionDigits: 0 });
		}

		resolveConditionalBadge(value, rules) {
			if (!Array.isArray(rules) || !rules.length || value === null || value === undefined) return '';

			const strVal = String(value).trim();
			const lowerStr = strVal.toLowerCase();
			const num = strVal !== '' ? Number(strVal) : NaN;
			const isNumeric = Number.isFinite(num);

			for (const r of rules) {
				const op = String(r.operator || 'Gte').toLowerCase();
				let matched = false;

				if (op === 'streq') {
					matched = lowerStr === String(r.value ?? '').trim().toLowerCase();
				} else if (op === 'strneq') {
					matched = lowerStr !== String(r.value ?? '').trim().toLowerCase();
				} else if (op === 'contains') {
					const needle = String(r.value ?? '').trim().toLowerCase();
					matched = needle !== '' && lowerStr.includes(needle);
				} else if (op === 'startswith') {
					const prefix = String(r.value ?? '').trim().toLowerCase();
					matched = prefix !== '' && lowerStr.startsWith(prefix);
				} else if (op === 'endswith') {
					const suffix = String(r.value ?? '').trim().toLowerCase();
					matched = suffix !== '' && lowerStr.endsWith(suffix);
				} else if (op === 'in') {
					const items = String(r.value ?? '')
						.split(',')
						.map(s => s.trim().toLowerCase())
						.filter(Boolean);
					matched = items.includes(lowerStr);
				} else {
					const rawTarget = r.value;
					const hasNumericTarget =
						rawTarget !== '' &&
						rawTarget !== null &&
						rawTarget !== undefined &&
						Number.isFinite(Number(rawTarget));

					if (isNumeric && hasNumericTarget) {
						const target = Number(rawTarget);
						const targetTo =
							r.valueTo !== '' && r.valueTo !== null && r.valueTo !== undefined
								? Number(r.valueTo)
								: null;

						if (op === 'gt') matched = num > target;
						else if (op === 'gte') matched = num >= target;
						else if (op === 'lt') matched = num < target;
						else if (op === 'lte') matched = num <= target;
						else if (op === 'eq') matched = num === target;
						else if (op === 'between' && targetTo !== null && Number.isFinite(targetTo)) {
							matched = num >= target && num <= targetTo;
						}
					}
				}

				if (matched) return r.badgeClass || 'bg-success';
			}
			return '';
		}

		async exportToExcel() {
			if (!this.exportUrl) {
				this.showExportMessage('Excel export endpoint is not configured.', 'danger');
				return;
			}

			const $btn = this.$root.find('#btnExportExcel');
			const origHtml = $btn.html();
			$btn.prop('disabled', true).html('<i class="fas fa-spinner fa-spin me-1"></i> Exporting...');

			try {
				const exportData = this.isMatrixMode
					? await this.buildMatrixExcelSheet()
					: await this.buildFlatExcelSheet();

				if (!exportData) return;

				const fileName = String(this.widget.WidgetName || 'report')
					.trim()
					.replace(/[^a-z0-9_-]+/gi, '-')
					.replace(/^-+|-+$/g, '') || 'report';
				const appliedFilters = this.getAppliedFiltersForExport();

				const response = await fetch(this.exportUrl, {
					method: 'POST',
					headers: { 'Content-Type': 'application/json' },
					body: JSON.stringify({
						title: this.widget.WidgetName || 'Report',
						description: this.reportDescription || '',
						fileName,
						appliedFilters,
						matrix: this.isMatrixMode,
						data: exportData.data,
						merges: (exportData.merges || []).map(merge => ({
							startRow: merge.s.r,
							startColumn: merge.s.c,
							endRow: merge.e.r,
							endColumn: merge.e.c
						})),
						headerDepth: exportData.headerDepth || 1,
						rowDimensionCount: exportData.rowDimensionCount || 0,
						groupColumnIndexes: exportData.groupColumnIndexes || []
					})
				});
				if (!response.ok) throw new Error('Excel export request failed.');
				const blob = await response.blob();
				const downloadUrl = URL.createObjectURL(blob);
				const link = document.createElement('a');
				link.href = downloadUrl;
				link.download = `${fileName}.xlsx`;
				document.body.appendChild(link);
				link.click();
				link.remove();
				setTimeout(() => URL.revokeObjectURL(downloadUrl), 1000);
			} catch (error) {
				console.error('Excel export failed:', error);
				this.showExportMessage('Unable to export report to Excel.', 'danger');
			} finally {
				$btn.prop('disabled', false).html(origHtml);
			}
		}

		getAppliedFiltersForExport() {
			const effectiveFilters = this.applyPresetFilters(this.collectFilters());
			const searchValue = String(this.$root.find('.widget-table-filter[data-field-key="searchTerm"]').val() || '').trim();
			if (searchValue) effectiveFilters.searchTerm = searchValue;

			const configuredFilters = Array.isArray(this.tableConfig.filters) ? this.tableConfig.filters : [];
			const presets = Array.isArray(this.tableConfig.presetFilters) ? this.tableConfig.presetFilters : [];
			const findConfig = key => configuredFilters.find(filter => String(filter.key || '').toLowerCase() === String(key).toLowerCase());
			const findPreset = key => presets.find(filter => String(filter.key || '').toLowerCase() === String(key).toLowerCase());
			const entries = [];

			Object.entries(effectiveFilters || {}).forEach(([key, rawValue]) => {
				if (rawValue === null || rawValue === undefined || rawValue === '') return;
				const filter = findConfig(key);
				let label = key.toLowerCase() === 'searchterm'
					? 'Search'
					: (filter?.label || this.humanizeLabel(key));
				let value = rawValue;

				if (this.isRangeFilterType(filter?.type) && rawValue && typeof rawValue === 'object') {
					const from = rawValue.from ?? rawValue.min;
					const to = rawValue.to ?? rawValue.max;
					const formatEndpoint = endpoint => {
						if (endpoint === null || endpoint === undefined || endpoint === '') return '';
						if (String(filter.type).toLowerCase() === 'daterange') {
							const dateOnly = /^(\d{4})-(\d{2})-(\d{2})$/.exec(String(endpoint));
							const date = dateOnly
								? new Date(Number(dateOnly[1]), Number(dateOnly[2]) - 1, Number(dateOnly[3]))
								: new Date(endpoint);
							if (!Number.isNaN(date.getTime())) {
								return date.toLocaleDateString('en-IN', { day: '2-digit', month: 'short', year: 'numeric' });
							}
						}
						return String(endpoint);
					};
					const fromText = formatEndpoint(from);
					const toText = formatEndpoint(to);
					value = fromText && toText ? `${fromText} to ${toText}` : (fromText || toText);
				} else if (key.toLowerCase() === 'searchterm') {
					label = 'Search';
				} else {
					const selectedOption = this.$root.find('.widget-table-filter').filter((_, element) =>
						String($(element).data('field-key') || '').toLowerCase() === String(key).toLowerCase()
					).filter('select').find('option:selected').first();
					if (selectedOption.length && String(selectedOption.val()) === String(rawValue)) {
						value = selectedOption.text().trim();
					} else {
						const preset = findPreset(key);
						const choice = (Array.isArray(filter?.choices) ? filter.choices : []).find(item => {
							const choiceValue = item && typeof item === 'object'
								? (item.value ?? item.id ?? item.key ?? item.text ?? item.label)
								: item;
							return String(choiceValue ?? '') === String(rawValue);
						});
						if (choice && typeof choice === 'object') value = choice.text ?? choice.label ?? choice.name ?? rawValue;
						else if (preset && filter?.label) label = filter.label;
					}
				}

				if (Array.isArray(value)) value = value.join(', ');
				if (value && typeof value === 'object') value = JSON.stringify(value);
				const text = String(value ?? '').trim();
				if (text) entries.push({ label, value: text });
			});

			return entries;
		}

		async buildMatrixExcelSheet() {
			if (!this.lastMatrixResult) {
				this.showExportMessage('No matrix data available to export.', 'danger');
				return null;
			}

			let exportData = this.lastMatrixResult;

			if (this.tableConfig.showPagination !== false && Number(exportData.totalPages || 1) > 1) {
				const selectedFilterValues = this.collectFilters();
				const effectiveFilters = this.applyPresetFilters(selectedFilterValues);
				const fullRequest = this.buildRequest(1, Number(exportData.totalCount || 10000), effectiveFilters);

				const response = await $.ajax({
					url: this.executeUrl,
					type: 'POST',
					contentType: 'application/json; charset=utf-8',
					data: JSON.stringify(fullRequest)
				});

				if (response?.success && response.data) {
					exportData = response.data;
				}
			}

			const matrixCfg = this.tableConfig.matrix || {};
			const rowGroups = Array.isArray(matrixCfg.rowGroups) ? matrixCfg.rowGroups : [];
			const colGroups = Array.isArray(matrixCfg.columnGroups) ? matrixCfg.columnGroups : [];
			const metrics = this.getMatrixMetrics(matrixCfg);
			const isMultiMetric = metrics.length > 1;
			const singleMetricLabel = !isMultiMetric ? String(metrics[0]?.label || '').trim() : '';

			const columnHeaders = Array.isArray(exportData.columnHeaders) ? exportData.columnHeaders : [];
			const leafKeys = Array.isArray(exportData.leafColumnKeys) ? exportData.leafColumnKeys : [];
			const rows = Array.isArray(exportData.rows) ? exportData.rows : [];
			const columnGrandTotals = exportData.columnGrandTotals || {};
			const subCategoryGrandTotals = exportData.subCategoryGrandTotals || {};

			const hasSubDimension = colGroups.length > 1;
			const subGroup = hasSubDimension ? colGroups[1] : null;
			const expectedSubValues = Array.isArray(subGroup?.expectedValues) ? subGroup.expectedValues : [];
			const expectedHeaderDepth = 1 + (hasSubDimension ? 1 : 0) + (isMultiMetric ? 1 : 0);
			const headerDepth = Math.max(expectedHeaderDepth, this.getHeaderDepth(columnHeaders));

			const aoa = Array.from({ length: headerDepth }, () => []);
			const merges = [];
			let colIdx = 0;

			rowGroups.forEach(rg => {
				aoa[0].push(rg.label || rg.field);
				for (let r = 1; r < headerDepth; r++) aoa[r].push('');
				if (headerDepth > 1) {
					merges.push({ s: { r: 0, c: colIdx }, e: { r: headerDepth - 1, c: colIdx } });
				}
				colIdx++;
			});

			const fillExcelHeaders = (nodes, level, startCol) => {
				let cursor = startCol;
				nodes.forEach(node => {
					const hasKids = Array.isArray(node.children) && node.children.length > 0;
					const span = hasKids ? Math.max(1, Number(node.colSpan || node.children.length)) : 1;

					aoa[level].push(node.label || node.key);
					for (let i = 1; i < span; i++) aoa[level].push('');

					if (span > 1) {
						merges.push({ s: { r: level, c: cursor }, e: { r: level, c: cursor + span - 1 } });
					}
					if (!hasKids) {
						for (let r = level + 1; r < headerDepth; r++) aoa[r].push('');
						if (headerDepth - 1 > level) {
							merges.push({ s: { r: level, c: cursor }, e: { r: headerDepth - 1, c: cursor } });
						}
					} else {
						fillExcelHeaders(node.children, level + 1, cursor);
					}
					cursor += span;
				});
				return cursor;
			};

			colIdx = fillExcelHeaders(columnHeaders, 0, colIdx);

			if (matrixCfg.showRowGrandTotal) {
				if (hasSubDimension && expectedSubValues.length > 0) {
					const perSub = isMultiMetric ? metrics.length : 1;
					const totalSpan = (expectedSubValues.length + 1) * perSub;
					aoa[0].push('Grand Total');
					for (let i = 1; i < totalSpan; i++) aoa[0].push('');
					if (totalSpan > 1) {
						merges.push({ s: { r: 0, c: colIdx }, e: { r: 0, c: colIdx + totalSpan - 1 } });
					}

					let subCursor = colIdx;
					expectedSubValues.forEach(ev => {
						aoa[1].push(ev.label || ev.value);
						for (let i = 1; i < perSub; i++) aoa[1].push('');
						if (isMultiMetric) {
							merges.push({ s: { r: 1, c: subCursor }, e: { r: 1, c: subCursor + perSub - 1 } });
							metrics.forEach(m => aoa[2].push(m.label));
						} else if (headerDepth > 2) {
							aoa[2].push('');
							merges.push({ s: { r: 1, c: subCursor }, e: { r: 2, c: subCursor } });
						}
						subCursor += perSub;
					});

					aoa[1].push(matrixCfg.columnSubTotalLabel || 'Total');
					for (let i = 1; i < perSub; i++) aoa[1].push('');
					if (isMultiMetric) {
						merges.push({ s: { r: 1, c: subCursor }, e: { r: 1, c: subCursor + perSub - 1 } });
						metrics.forEach(m => aoa[2].push(m.label));
					}
				} else if (isMultiMetric) {
					aoa[0].push('Grand Total');
					for (let i = 1; i < metrics.length; i++) aoa[0].push('');
					merges.push({ s: { r: 0, c: colIdx }, e: { r: 0, c: colIdx + metrics.length - 1 } });
					metrics.forEach(m => aoa[1].push(m.label));
				} else {
					aoa[0].push(singleMetricLabel || 'Total');
					for (let r = 1; r < headerDepth; r++) aoa[r].push('');
					if (headerDepth > 1) {
						merges.push({ s: { r: 0, c: colIdx }, e: { r: headerDepth - 1, c: colIdx } });
					}
				}
			}

			rows.forEach(row => {
				const line = [];
				rowGroups.forEach(rg => line.push(this.readCaseInsensitive(row.rowDimensions, rg.field) ?? ''));
				leafKeys.forEach(k => line.push(Number(this.readCaseInsensitive(row.cells, k) ?? 0)));
				if (matrixCfg.showRowGrandTotal) {
					if (hasSubDimension && expectedSubValues.length > 0) {
						expectedSubValues.forEach(ev => {
							if (isMultiMetric) {
								metrics.forEach(m => line.push(Number(this.readCaseInsensitive(row.rowGrandTotals, `${ev.value}__${m.key}`) ?? 0)));
							} else {
								line.push(Number(this.readCaseInsensitive(row.rowGrandTotals, ev.value) ?? 0));
							}
						});
					}
					if (isMultiMetric) {
						metrics.forEach(m => line.push(Number(this.readCaseInsensitive(row.rowGrandTotals, `Total__${m.key}`) ?? 0)));
					} else {
						line.push(Number(this.readCaseInsensitive(row.rowGrandTotals, 'Total') ?? 0));
					}
				}
				aoa.push(line);
			});

			if (matrixCfg.showColumnGrandTotal && rows.length > 0) {
				const foot = [];
				rowGroups.forEach((_, idx) => foot.push(idx === 0 ? 'Total' : ''));
				if (rowGroups.length > 1) {
					merges.push({ s: { r: aoa.length, c: 0 }, e: { r: aoa.length, c: rowGroups.length - 1 } });
				}
				leafKeys.forEach(k => foot.push(Number(this.readCaseInsensitive(columnGrandTotals, k) ?? 0)));
				if (matrixCfg.showRowGrandTotal) {
					if (hasSubDimension && expectedSubValues.length > 0) {
						expectedSubValues.forEach(ev => {
							if (isMultiMetric) {
								metrics.forEach(m => foot.push(Number(this.readCaseInsensitive(subCategoryGrandTotals, `${ev.value}__${m.key}`) ?? 0)));
							} else {
								foot.push(Number(this.readCaseInsensitive(subCategoryGrandTotals, ev.value) ?? 0));
							}
						});
					}
					if (isMultiMetric) {
						metrics.forEach(m => foot.push(Number(this.readCaseInsensitive(columnGrandTotals, `GrandTotal__${m.key}`) ?? 0)));
					} else {
						foot.push(Number(this.readCaseInsensitive(columnGrandTotals, 'GrandTotal') ?? 0));
					}
				}
				aoa.push(foot);
			}

			return { data: aoa, merges, headerDepth, rowDimensionCount: rowGroups.length };
		}

		async buildFlatExcelSheet() {
			let payload = this.lastFlatResult;

			const isUnpaginated = this.tableConfig.showPagination === false;
			const totalCount = Number(payload?.totalCount ?? payload?.items?.length ?? 0);
			const totalPages = Number(payload?.totalPages ?? 1);
			const alreadyHasAllRows = Boolean(
				payload &&
				Array.isArray(payload.items) &&
				(isUnpaginated || (totalPages <= 1 && payload.items.length >= totalCount))
			);

			if (!alreadyHasAllRows) {
				const targetUrl = this.resolveExecutionUrl();
				if (!targetUrl) {
					this.showExportMessage('Export endpoint is not configured.', 'danger');
					return null;
				}

				const selectedFilterValues = this.collectFilters();
				const effectiveFilters = this.applyPresetFilters(selectedFilterValues);
				const fetchLimit = totalCount > 0 ? totalCount : 100000;
				const fullRequest = this.buildRequest(1, fetchLimit, effectiveFilters);

				const response = await $.ajax({
					url: targetUrl,
					type: 'POST',
					contentType: 'application/json; charset=utf-8',
					data: JSON.stringify(fullRequest)
				});

				payload = response?.data ?? response ?? {};
			}

			const items = Array.isArray(payload?.items) ? payload.items : [];

			if (!items.length) {
				this.showExportMessage('No records available to export.', 'danger');
				return null;
			}

			const configuredCols = Array.isArray(this.tableConfig.columns) && this.tableConfig.columns.length
				? this.tableConfig.columns.filter(c => c.visible !== false)
				: Object.keys(items[0]).map(k => ({ key: k, label: this.humanizeLabel(k) }));

			const aoa = [
				configuredCols.map(c => c.label || c.key)
			];

			items.forEach(row => {
				aoa.push(configuredCols.map(c => {
					const val = this.readCaseInsensitive(row, c.key);
					return val === undefined || val === null ? '' : val;
				}));
			});

			const groupBy = Array.isArray(this.tableConfig.groupBy)
				? this.tableConfig.groupBy
				: (this.tableConfig.groupBy ? [this.tableConfig.groupBy] : []);
			const groupColumnIndexes = groupBy
				.map(field => configuredCols.findIndex(col => String(col.key).toLowerCase() === String(field).toLowerCase()))
				.filter(index => index >= 0);

			return { data: aoa, groupColumnIndexes };
		}

		showExportMessage(message, type = 'info') {
			let $message = this.$root.find('.report-export-message');
			if (!$message.length) {
				$message = $('<div class="report-export-message small mt-2" role="status"></div>');
				this.$table.before($message);
			}
			$message.removeClass('text-danger text-success text-muted')
				.addClass(type === 'danger' ? 'text-danger' : (type === 'success' ? 'text-success' : 'text-muted'))
				.text(message);
		}

		renderSummary(response) {
			const cards = Array.isArray(this.summaryConfig?.cards)
				? this.summaryConfig.cards
				: [];

			this.$summary.empty();
			this.renderCrossFilterBanner();
			if (!cards.length) return;

			const aggregationValues =
				response?.data?.aggregations ??
				response?.aggregations ??
				response?.Aggregations ??
				response?.summary ??
				response?.Summary;

			if (!aggregationValues || typeof aggregationValues !== 'object' || Array.isArray(aggregationValues)) {
				this.$summary.html(
					'<div class="widget-message widget-message-info small">' +
					'Summary calculations are configured, but the report dataset has not returned aggregation results. ' +
					'Aggregations must be calculated server-side across the complete filtered dataset.' +
					'</div>'
				);
				return;
			}

			if (!this.crossFilter) {
				this.unfilteredAggregations = { ...aggregationValues };
			}

			const readAggregation = (sourceObj, key) => {
				if (!sourceObj || !key) return null;
				if (Object.prototype.hasOwnProperty.call(sourceObj, key)) {
					return sourceObj[key];
				}
				const actualKey = Object.keys(sourceObj).find(
					item => item.toLowerCase() === String(key).toLowerCase()
				);
				return actualKey ? sourceObj[actualKey] : null;
			};

			const $row = $('<div class="row g-3"></div>');
			cards.forEach(card => {
				const visualizationType = String(card.visualizationType || 'Metric');
				const aggregation = (this.aggregationConfig?.aggregations || [])
					.find(item => String(item.key).toLowerCase() === String(card.aggregationKey || '').toLowerCase());
				const groupBy = Array.isArray(aggregation?.groupBy)
					? aggregation.groupBy.filter(Boolean)
					: [];
				const isGrouped = groupBy.length > 0;
				const firstGroupField = groupBy[0] || 'label';

				const isSourceOfCrossFilter = Boolean(
					isGrouped &&
					this.crossFilter &&
					firstGroupField.toLowerCase() === this.crossFilter.field.toLowerCase()
				);

				const raw = isSourceOfCrossFilter && this.unfilteredAggregations
					? (readAggregation(this.unfilteredAggregations, card.aggregationKey) ?? readAggregation(aggregationValues, card.aggregationKey))
					: readAggregation(aggregationValues, card.aggregationKey);

				let data;
				const widgetConfig = {
					data: {},
					interactive: isGrouped,
					selectedValue: isSourceOfCrossFilter ? this.crossFilter.value : null
				};

				let scalarVal = null;
				if (isGrouped) {
					const items = Array.isArray(raw)
						? raw.map(entry => {
							const val = entry?.value && typeof entry.value === 'object' && 'parsedValue' in entry.value
								? Number(entry.value.parsedValue)
								: entry?.value;
							return { ...entry, value: val };
						})
						: (raw ?? []);

					data = { items };
					if (visualizationType === 'ProgressList') {
						widgetConfig.data = {
							itemsPath: 'items',
							labelField: firstGroupField,
							valueField: 'value'
						};
					} else if (visualizationType === 'List') {
						widgetConfig.data = { itemsPath: 'items' };
					} else {
						widgetConfig.data = {
							itemsPath: 'items',
							categoryField: firstGroupField,
							valueField: 'value',
							aggregation: 'sum'
						};
					}
				} else {
					scalarVal = raw && typeof raw === 'object' && 'parsedValue' in raw
						? Number(raw.parsedValue)
						: raw;
					data = { value: scalarVal };
					widgetConfig.data = { valuePath: 'value' };
					if (visualizationType === 'Metric') {
						widgetConfig.format = card.format || 'number';
						widgetConfig.prefix = card.prefix || '';
						widgetConfig.suffix = card.suffix || '';
						widgetConfig.decimalPlaces = Number.isInteger(card.decimalPlaces)
							? card.decimalPlaces
							: 0;
					}
				}

				const widget = {
					WidgetType: visualizationType,
					WidgetName: card.title || card.key || 'Summary',
					DefaultConfig: widgetConfig
				};

				const wideCard = ['List', 'BarChart', 'PieChart', 'DonutChart', 'LineChart'].includes(visualizationType);
				const $column = $(`<div class="${wideCard ? 'col-12 col-xl-6' : 'col-12 col-sm-6 col-xl-3'}"></div>`);
				const $shell = $('<div class="dashboard-widget h-100"></div>');
				const $header = $('<div class="dashboard-widget-header dashboard-widget-title-text d-flex justify-content-between align-items-center"></div>');
				const $body = $('<div class="dashboard-widget-body widget-content"></div>');
				const $content = $('<div class="h-100"></div>');

				if (card.title) {
					$header.append($('<span></span>').text(card.title));
				}

				// Apply threshold highlight badge on scalar KPI cards if configured (supports numeric & text)
				if (!isGrouped && scalarVal !== null && scalarVal !== undefined) {
					const cfRules = card.conditionalFormats || aggregation?.conditionalFormats || [];
					const badgeClass = this.resolveConditionalBadge(scalarVal, cfRules);
					if (badgeClass) {
						$header.append(`<span class="badge ${this.escape(badgeClass)}">Threshold</span>`);
						$shell.addClass(`border border-2 ${badgeClass.replace('bg-', 'border-')}`);
					}
				}

				$body.append($content);
				$shell.append($header, $body);
				$column.append($shell);
				$row.append($column);

				if (raw === null || raw === undefined) {
					$content.html('<div class="text-muted small">No summary data available.</div>');
				} else if (typeof WidgetRenderer.render === 'function') {
					WidgetRenderer.render(widget, data, $content);
				} else {
					$content.html('<div class="text-warning small">Widget renderer is unavailable.</div>');
				}
			});

			this.$summary.append($row);
		}

		escape(value) {
			return $('<div>')
				.text(value == null ? '' : String(value))
				.html();
		}

		showError(message) {
			this.$table.html(
				`<div class="widget-message widget-message-danger">${this.escape(message)}</div>`
			);
		}
		async refreshWithConfig(previewConfig = {}) {
			this.previewConfig = previewConfig || {};
			this.reportDescription = String(this.previewConfig.reportDescription || '').trim();

			if (this.previewConfig.previewUrl) {
				this.executeUrl = String(this.previewConfig.previewUrl);
				this.datasetKey = this.executeUrl;
			}

			this.tableConfig = this.previewConfig.tableConfig || {};
			this.aggregationConfig = this.previewConfig.aggregationConfig || {};
			this.summaryConfig = this.previewConfig.summaryConfig || {};

			this.isMatrixMode =
				String(this.tableConfig.renderMode || 'flat').toLowerCase() === 'matrix' ||
				Boolean(this.tableConfig.matrix && (
					(this.tableConfig.matrix.rowGroups || []).length > 0 ||
					(this.tableConfig.matrix.columnGroups || []).length > 0
				));

			this.pageNo = 1;
			this.pageSize = Number(this.tableConfig.pageSize) > 0
				? Number(this.tableConfig.pageSize)
				: 10;

			this.sorting = { field: '', direction: 'asc' };
			this.crossFilter = null;
			this.unfilteredAggregations = null;
			this.lastMatrixResult = null;
			this.lastFlatResult = null;

			const drillThroughConfig = this.tableConfig.drillThroughConfiguration || {};
			this.drillThroughState = {
				filters: {},
				dateGrains: {},
				pageNo: 1,
				pageSize: Number(drillThroughConfig.pageSize) > 0
					? Number(drillThroughConfig.pageSize)
					: 15,
				sorting: { field: '', direction: 'asc' },
				searchTerm: '',
				requestVersion: 0
			};

			this.reportDescription = String(this.previewConfig.reportDescription || '').trim();
			this.exportUrl = String(this.previewConfig.excelExportUrl || this.$root.data('excel-export-url') || '');
			this.widget.WidgetName = this.previewConfig.reportName || 'Report Preview';
			this.widget.DefaultConfig = this.tableConfig;
			this.widget.SortingContext = this.sorting;

			this.datasetFilterCache.clear();

			await this.load(1, this.pageSize);
		}
	}

	window.ReportViewer = ReportViewer;

	$(function () {
		const $root = $('#reportViewer');

		if ($root.length) {
			window.reportViewer = new ReportViewer({ root: $root });
		}
	});

})(jQuery, window, document);
