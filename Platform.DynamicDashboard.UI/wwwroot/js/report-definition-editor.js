/**
 * Report definition editor.
 *
 * Coordinates report-specific fields, binds directly to dynamic DatasetDefinitions,
 * delegates flat table configuration, unified dataset-backed runtime filters, and
 * dataset-backed preset filters to WidgetConfigEditor, and provides a consistent,
 * unified visual builder for Grouped Flat Tables, Multi-Tier Cross-Tab Matrices,
 * Post-Aggregation KPI Formulas, Date Bucketing, Window Calculations, Conditional
 * Formatting, and merged KPI & Summary Cards.
 */
(function ($, window) {
	'use strict';

	class ReportDefinitionEditor {
		constructor(options = {}) {
			this.$editor = $(options.editor || '#reportEditor');
			this.$page = $(options.page || '#reportAdmin');
			this.$host = this.$editor.length ? this.$editor : this.$page;

			this.urls = {
				index: this.$host.data('index-url') || '/ReportAdmin/Index',
				manage: this.$host.data('manage-url'),
				save: this.$host.data('save-url'),
				preview: this.$host.data('preview-url'),
				providers: this.$host.data('data-providers-url'),
				datasets: this.$host.data('datasets-url'),
				filterOptions: this.$host.data('dataset-filter-options-url') || '/DatasetAdmin/GetFilterOptions',
				active: this.$host.data('active-url')
			};

			this.isDirty = false;
			this.isSubmitting = false;
			this.previewViewerInstance = null;

			this.dataProviders = [];
			this.datasets = [];
			this.datasetsById = new Map();
			this.tableEditor = null;
			this.currentDatasetId = null;
			this.configurationRenderVersion = 0;
			this.availableFields = [];
			this.drillThroughFields = [];
			this.drillThroughConfiguration = this.getDefaultDrillThroughConfiguration();

			this.renderMode = 'flat';
			this.flatGroupBy = [];
			this.flatGroupByDateGrains = {};
			this.flatMetricColumns = [];
			this.matrixConfiguration = this.getDefaultMatrixConfig();

			// Unified KPI & Summary Cards state (serialized into AggregationConfiguration + SummaryConfiguration on save)
			this.unifiedSummaryCards = [];
			this.aggregationConfiguration = { aggregations: [] };
			this.summaryConfiguration = { cards: [] };

			this.bindPageEvents();
		}

		getDatasetSelect() {
			const $ds = $('#ReportDatasetDefinitionID');
			return $ds.length ? $ds : $('#ReportDataProviderID');
		}

		getDefaultMatrixConfig() {
			return {
				rowGroups: [],
				columnGroups: [],
				metrics: [],
				showRowSubTotals: true,
				showColumnSubTotals: true,
				columnSubTotalLabel: 'Total',
				showRowGrandTotal: true,
				showColumnGrandTotal: true
			};
		}

		isCurrentSelectionRegisteredDataset() {
			const datasetId = String(this.getDatasetSelect().val() || '').trim();
			if (!datasetId) return false;
			return this.datasetsById.has(datasetId);
		}

		isDateField(fieldKey) {
			const f = (this.availableFields || []).find(x => x.key === fieldKey);
			return String(f?.type || '').toLowerCase() === 'date' || String(f?.role || '').toLowerCase() === 'date';
		}

		bindPageEvents() {
			if ($('#reportEditor').length) {
				$(document)
					.off('input.reportDefinitionEditorDirty change.reportDefinitionEditorDirty', '#reportEditor input, #reportEditor select, #reportEditor textarea')
					.on('input.reportDefinitionEditorDirty change.reportDefinitionEditorDirty', '#reportEditor input, #reportEditor select, #reportEditor textarea', () => {
						this.isDirty = true;
					});

				$(document)
					.off('click.reportDefinitionEditorDirty drop.reportDefinitionEditorDirty',
						'#reportEditor .btn-add-flat-metric, #reportEditor .btn-remove-flat-metric, ' +
						'#reportEditor .btn-add-flat-cf, #reportEditor .btn-remove-flat-cf, ' +
						'#reportEditor .btn-add-matrix-row-group, #reportEditor .btn-remove-matrix-row-group, ' +
						'#reportEditor .btn-add-matrix-col-group, #reportEditor .btn-remove-matrix-col-group, ' +
						'#reportEditor .btn-add-matrix-metric, #reportEditor .btn-remove-matrix-metric, ' +
						'#reportEditor .btn-add-matrix-cf, #reportEditor .btn-remove-matrix-cf, ' +
						'#reportEditor .btn-add-unified-card, #reportEditor .btn-remove-unified-card, ' +
						'#reportEditor .btn-add-card-cf, #reportEditor .btn-remove-card-cf, ' +
						'#reportEditor .btn-add-table-filter, #reportEditor .btn-remove-table-filter, ' +
						'#reportEditor .btn-add-preset-filter, #reportEditor .btn-remove-preset-filter, ' +
						'#reportEditor .btn-add-col-cf, #reportEditor .btn-remove-col-cf, ' +
						'#reportEditor .js-insert-report-token, #btnConfirmReportFormula, ' +
						'#reportEditor .table-column-order-item, #reportEditor .table-filter-order-item')
					.on('click.reportDefinitionEditorDirty drop.reportDefinitionEditorDirty',
						'#reportEditor .btn-add-flat-metric, #reportEditor .btn-remove-flat-metric, ' +
						'#reportEditor .btn-add-flat-cf, #reportEditor .btn-remove-flat-cf, ' +
						'#reportEditor .btn-add-matrix-row-group, #reportEditor .btn-remove-matrix-row-group, ' +
						'#reportEditor .btn-add-matrix-col-group, #reportEditor .btn-remove-matrix-col-group, ' +
						'#reportEditor .btn-add-matrix-metric, #reportEditor .btn-remove-matrix-metric, ' +
						'#reportEditor .btn-add-matrix-cf, #reportEditor .btn-remove-matrix-cf, ' +
						'#reportEditor .btn-add-unified-card, #reportEditor .btn-remove-unified-card, ' +
						'#reportEditor .btn-add-card-cf, #reportEditor .btn-remove-card-cf, ' +
						'#reportEditor .btn-add-table-filter, #reportEditor .btn-remove-table-filter, ' +
						'#reportEditor .btn-add-preset-filter, #reportEditor .btn-remove-preset-filter, ' +
						'#reportEditor .btn-add-col-cf, #reportEditor .btn-remove-col-cf, ' +
						'#reportEditor .js-insert-report-token, #btnConfirmReportFormula, ' +
						'#reportEditor .table-column-order-item, #reportEditor .table-filter-order-item', () => {
							this.isDirty = true;
						});

				$('#Name')
					.off('input.reportDefinitionEditor')
					.on('input.reportDefinitionEditor', function () {
						if (!$('#ReportID').val()) {
							const slug = $(this).val()
								.trim()
								.toLowerCase()
								.replace(/[^a-z0-9]+/g, '_')
								.replace(/^_+|_+$/g, '');
							$('#ReportKey').val(slug);
						}
					});

				$(document)
					.off('click.reportDefinitionEditor', '.js-cancel-report-editor')
					.on('click.reportDefinitionEditor', '.js-cancel-report-editor', (event) => {
						event.preventDefault();
						const confirmed = !this.isDirty ? Promise.resolve(true) : (window.AppDialog ? window.AppDialog.confirm({ title: 'Unsaved changes', message: 'You have unsaved changes. Cancel and close this tab?', confirmText: 'Discard and close', cancelText: 'Keep editing', variant: 'danger' }) : Promise.resolve(window.confirm('You have unsaved changes. Are you sure you want to cancel and close this tab?')));
						confirmed.then((ok) => {
							if (!ok) return;
							this.isSubmitting = true;
							this.closeEditorTab();
						});
					});

				$(window)
					.off('beforeunload.reportDefinitionEditor')
					.on('beforeunload.reportDefinitionEditor', (event) => {
						if (this.isDirty && !this.isSubmitting) {
							event.preventDefault();
							event.returnValue = '';
							return '';
						}
					});
			}

			$(document)
				.off('change.reportDefinitionEditor', '#ReportDatasetDefinitionID, #ReportDataProviderID')
				.on('change.reportDefinitionEditor', '#ReportDatasetDefinitionID, #ReportDataProviderID', async () => {
					const $select = this.getDatasetSelect();
					const datasetId = String($select.val() || '');
					$select.attr('data-selected-value', datasetId);
					this.flatGroupBy = [];
					this.flatGroupByDateGrains = {};
					this.flatMetricColumns = [];
					await this.renderTableEditor({});
				});

			// Switch between Flat Table and Cross-Tab Matrix mode
			$(document)
				.off('change.reportDefinitionEditor', 'input[name="reportRenderModeSwitch"]')
				.on('change.reportDefinitionEditor', 'input[name="reportRenderModeSwitch"]', (event) => {
					this.renderMode = String($(event.currentTarget).val() || 'flat').toLowerCase();
					this.toggleRenderModePanels();
					this.syncTableConfigurationJson();
				});


			// =================================================================
			// Drill-through configuration
			// =================================================================
			$(document)
				.off('change.reportDefinitionEditor', '#reportDrillThroughConfigHost .drill-through-enabled')
				.on('change.reportDefinitionEditor', '#reportDrillThroughConfigHost .drill-through-enabled', () => {
					this.collectDrillThroughConfiguration();
					this.renderDrillThroughEditor();
					this.syncTableConfigurationJson();
				});

			$(document)
				.off('input.reportDefinitionEditor change.reportDefinitionEditor',
					'#reportDrillThroughConfigHost .drill-through-page-size, ' +
					'#reportDrillThroughConfigHost .drill-through-show-pagination, ' +
					'#reportDrillThroughConfigHost .drill-through-show-search, ' +
					'#reportDrillThroughConfigHost .drill-through-column-enabled, ' +
					'#reportDrillThroughConfigHost .drill-through-column-label, ' +
					'#reportDrillThroughConfigHost .drill-through-column-sortable')
				.on('input.reportDefinitionEditor change.reportDefinitionEditor',
					'#reportDrillThroughConfigHost .drill-through-page-size, ' +
					'#reportDrillThroughConfigHost .drill-through-show-pagination, ' +
					'#reportDrillThroughConfigHost .drill-through-show-search, ' +
					'#reportDrillThroughConfigHost .drill-through-column-enabled, ' +
					'#reportDrillThroughConfigHost .drill-through-column-label, ' +
					'#reportDrillThroughConfigHost .drill-through-column-sortable', () => {
						this.collectDrillThroughConfiguration();
						this.syncTableConfigurationJson();
					});

			// =================================================================
			// Flat Table Row Grouping, Date Grain & Metric Columns Events
			// =================================================================
			$(document)
				.off('change.reportDefinitionEditor', '.flat-groupby-check')
				.on('change.reportDefinitionEditor', '.flat-groupby-check', () => {
					this.flatGroupBy = $('.flat-groupby-check:checked')
						.map(function () { return String($(this).val()); })
						.get();

					const activeSet = new Set(this.flatGroupBy);
					Object.keys(this.flatGroupByDateGrains).forEach(k => {
						if (!activeSet.has(k)) delete this.flatGroupByDateGrains[k];
					});

					this.syncGroupedFlatColumns();
					this.renderFlatGroupingEditor();
				});

			$(document)
				.off('change.reportDefinitionEditor', '.flat-groupby-grain')
				.on('change.reportDefinitionEditor', '.flat-groupby-grain', (event) => {
					const fieldKey = String($(event.currentTarget).data('field-key') || '');
					const grain = String($(event.currentTarget).val() || '');
					if (!fieldKey) return;

					if (grain && grain !== 'None') {
						this.flatGroupByDateGrains[fieldKey] = grain;
					} else {
						delete this.flatGroupByDateGrains[fieldKey];
					}
					this.syncTableConfigurationJson();
				});

			$(document)
				.off('click.reportDefinitionEditor', '.btn-add-flat-metric')
				.on('click.reportDefinitionEditor', '.btn-add-flat-metric', () => {
					this.collectFlatMetricColumns();
					const isGrouped = this.flatGroupBy.length > 0;
					const fields = this.availableFields || [];
					const defaultField = fields[0]?.key || '';
					this.flatMetricColumns.push({
						key: this.createConfigKey('custom'),
						field: isGrouped ? defaultField : '',
						function: isGrouped ? 'DistinctCount' : 'Formula',
						label: isGrouped
							? (defaultField ? `Total ${this.humanizeFieldName(defaultField)}` : 'Total Count')
							: 'Custom Field',
						formula: '',
						formatString: isGrouped ? 'N0' : 'Text',
						showValueAs: 'None',
						conditionalFormats: []
					});
					this.syncGroupedFlatColumns();
					this.renderFlatGroupingEditor();
				});

			$(document)
				.off('click.reportDefinitionEditor', '.btn-remove-flat-metric')
				.on('click.reportDefinitionEditor', '.btn-remove-flat-metric', (event) => {
					const idx = Number($(event.currentTarget).closest('[data-metric-index]').attr('data-metric-index'));
					this.collectFlatMetricColumns();
					if (!Number.isNaN(idx) && idx >= 0 && idx < this.flatMetricColumns.length) {
						this.flatMetricColumns.splice(idx, 1);
						this.syncGroupedFlatColumns();
						this.renderFlatGroupingEditor();
					}
				});

			$(document)
				.off('change.reportDefinitionEditor', '#flatMetricColumnsContainer .metric-field-select')
				.on('change.reportDefinitionEditor', '#flatMetricColumnsContainer .metric-field-select', (event) => {
					const $row = $(event.currentTarget).closest('[data-metric-index]');
					const fieldKey = String($(event.currentTarget).val() || '');
					const fieldObj = (this.availableFields || []).find(f => f.key === fieldKey);
					const isNumeric = ['number', 'integer', 'decimal', 'float'].includes(fieldObj?.type || '');
					const allowed = isNumeric
						? ['DistinctCount', 'Count', 'Sum', 'Average', 'Min', 'Max', 'Formula']
						: ['DistinctCount', 'Count', 'Formula'];

					const $fn = $row.find('.metric-fn-select');
					const prevFn = String($fn.val() || 'DistinctCount');
					$fn.html(allowed.map(fn => `<option value="${fn}">${fn === 'Formula' ? 'Formula (KPI)' : fn}</option>`).join(''));
					$fn.val(allowed.includes(prevFn) ? prevFn : 'DistinctCount');

					const $label = $row.find('.metric-label-input');
					if (fieldKey && !$label.val().trim()) {
						$label.val(`Total ${this.humanizeFieldName(fieldKey)}`);
					}

					this.collectFlatMetricColumns();
				});

			$(document)
				.off('change.reportDefinitionEditor', '#flatMetricColumnsContainer .metric-fn-select')
				.on('change.reportDefinitionEditor', '#flatMetricColumnsContainer .metric-fn-select', () => {
					this.collectFlatMetricColumns();
					this.renderFlatGroupingEditor();
				});

			$(document)
				.off('input.reportDefinitionEditor change.reportDefinitionEditor', '#flatMetricColumnsContainer :input')
				.on('input.reportDefinitionEditor change.reportDefinitionEditor', '#flatMetricColumnsContainer :input', (event) => {
					const $target = $(event.currentTarget);
					if ($target.hasClass('cf-op')) {
						this.handleThresholdOperatorChange($target);
					}
					this.collectFlatMetricColumns();
				});

			$(document)
				.off('click.reportDefinitionEditor', '.btn-add-flat-cf')
				.on('click.reportDefinitionEditor', '.btn-add-flat-cf', (event) => {
					const idx = Number($(event.currentTarget).closest('[data-metric-index]').attr('data-metric-index'));
					if (Number.isNaN(idx)) return;
					this.collectFlatMetricColumns();
					this.flatMetricColumns[idx].conditionalFormats.push({
						operator: 'Gte',
						value: 80,
						valueTo: null,
						badgeClass: 'bg-success'
					});
					this.syncGroupedFlatColumns();
					this.renderFlatGroupingEditor();
				});

			$(document)
				.off('click.reportDefinitionEditor', '.btn-remove-flat-cf')
				.on('click.reportDefinitionEditor', '.btn-remove-flat-cf', (event) => {
					const mIdx = Number($(event.currentTarget).closest('[data-metric-index]').attr('data-metric-index'));
					const cfIdx = Number($(event.currentTarget).closest('[data-cf-index]').attr('data-cf-index'));
					if (Number.isNaN(mIdx) || Number.isNaN(cfIdx)) return;
					this.collectFlatMetricColumns();
					this.flatMetricColumns[mIdx].conditionalFormats.splice(cfIdx, 1);
					this.syncGroupedFlatColumns();
					this.renderFlatGroupingEditor();
				});

			// =================================================================
			// Matrix Row Group, Column Group & Metric Events
			// =================================================================
			$(document)
				.off('click.reportDefinitionEditor', '.btn-add-matrix-row-group')
				.on('click.reportDefinitionEditor', '.btn-add-matrix-row-group', () => {
					this.collectMatrixConfig();
					this.matrixConfiguration.rowGroups.push({
						field: '',
						label: '',
						dateGrain: '',
						sortByField: '',
						sortDirection: 'asc'
					});
					this.renderMatrixEditor();
				});

			$(document)
				.off('click.reportDefinitionEditor', '.btn-remove-matrix-row-group')
				.on('click.reportDefinitionEditor', '.btn-remove-matrix-row-group', (event) => {
					this.collectMatrixConfig();
					const idx = Number($(event.currentTarget).closest('[data-matrix-row-index]').data('matrix-row-index'));
					this.matrixConfiguration.rowGroups.splice(idx, 1);
					this.renderMatrixEditor();
				});

			$(document)
				.off('click.reportDefinitionEditor', '.btn-add-matrix-col-group')
				.on('click.reportDefinitionEditor', '.btn-add-matrix-col-group', () => {
					this.collectMatrixConfig();
					if (this.matrixConfiguration.columnGroups.length >= 2) {
						this.showError('Matrix reports support up to 2 hierarchical column pivot levels (Category and Sub-Category).');
						return;
					}
					this.matrixConfiguration.columnGroups.push({
						field: '',
						label: '',
						dateGrain: '',
						sortByField: '',
						sortDirection: 'asc',
						expectedValues: []
					});
					this.renderMatrixEditor();
				});

			$(document)
				.off('click.reportDefinitionEditor', '.btn-remove-matrix-col-group')
				.on('click.reportDefinitionEditor', '.btn-remove-matrix-col-group', (event) => {
					this.collectMatrixConfig();
					const idx = Number($(event.currentTarget).closest('[data-matrix-col-index]').data('matrix-col-index'));
					this.matrixConfiguration.columnGroups.splice(idx, 1);
					this.renderMatrixEditor();
				});

			$(document)
				.off('click.reportDefinitionEditor', '.btn-add-matrix-metric')
				.on('click.reportDefinitionEditor', '.btn-add-matrix-metric', () => {
					this.collectMatrixConfig();
					this.matrixConfiguration.metrics.push({
						key: this.createConfigKey('metric'),
						field: '',
						label: 'Total',
						function: 'Sum',
						format: 'N0',
						formula: '',
						showValueAs: 'None',
						conditionalFormats: []
					});
					this.renderMatrixEditor();
				});

			$(document)
				.off('click.reportDefinitionEditor', '.btn-remove-matrix-metric')
				.on('click.reportDefinitionEditor', '.btn-remove-matrix-metric', (event) => {
					this.collectMatrixConfig();
					const idx = Number($(event.currentTarget).closest('[data-matrix-metric-index]').data('matrix-metric-index'));
					this.matrixConfiguration.metrics.splice(idx, 1);
					this.renderMatrixEditor();
				});

			$(document)
				.off('click.reportDefinitionEditor', '.btn-add-matrix-cf')
				.on('click.reportDefinitionEditor', '.btn-add-matrix-cf', (event) => {
					this.collectMatrixConfig();
					const idx = Number($(event.currentTarget).closest('[data-matrix-metric-index]').data('matrix-metric-index'));
					this.matrixConfiguration.metrics[idx].conditionalFormats.push({
						operator: 'Gte',
						value: 80,
						valueTo: null,
						badgeClass: 'bg-success'
					});
					this.renderMatrixEditor();
				});

			$(document)
				.off('click.reportDefinitionEditor', '.btn-remove-matrix-cf')
				.on('click.reportDefinitionEditor', '.btn-remove-matrix-cf', (event) => {
					this.collectMatrixConfig();
					const mIdx = Number($(event.currentTarget).closest('[data-matrix-metric-index]').data('matrix-metric-index'));
					const cfIdx = Number($(event.currentTarget).closest('[data-cf-index]').data('cf-index'));
					this.matrixConfiguration.metrics[mIdx].conditionalFormats.splice(cfIdx, 1);
					this.renderMatrixEditor();
				});

			$(document)
				.off('change.reportDefinitionEditor', '#reportMatrixConfigContainer .matrix-row-field, #reportMatrixConfigContainer .matrix-col-field, #reportMatrixConfigContainer .metric-field-select')
				.on('change.reportDefinitionEditor', '#reportMatrixConfigContainer .matrix-row-field, #reportMatrixConfigContainer .matrix-col-field, #reportMatrixConfigContainer .metric-field-select', (event) => {
					const $select = $(event.currentTarget);
					const val = String($select.val() || '');
					const $labelInput = $select.closest('.row').find('.matrix-auto-label, .metric-label-input');
					if (val && !$labelInput.val()) {
						$labelInput.val(this.humanizeFieldName(val));
					}
					this.collectMatrixConfig();
					if ($select.hasClass('matrix-row-field') || $select.hasClass('matrix-col-field')) {
						this.renderMatrixEditor();
					}
				});

			$(document)
				.off('change.reportDefinitionEditor', '#reportMatrixConfigContainer .metric-fn-select')
				.on('change.reportDefinitionEditor', '#reportMatrixConfigContainer .metric-fn-select', () => {
					this.collectMatrixConfig();
					this.renderMatrixEditor();
				});

			$(document)
				.off('input.reportDefinitionEditor change.reportDefinitionEditor', '#reportMatrixConfigContainer :input')
				.on('input.reportDefinitionEditor change.reportDefinitionEditor', '#reportMatrixConfigContainer :input', (event) => {
					const $target = $(event.currentTarget);
					if ($target.hasClass('cf-op')) {
						this.handleThresholdOperatorChange($target);
					}
					this.collectMatrixConfig();
				});

			// Clickable formula token insertion across Flat Metrics, Matrix Metrics & Summary KPI Cards
			$(document)
				.off('click.reportDefinitionEditor', '.js-insert-report-token')
				.on('click.reportDefinitionEditor', '.js-insert-report-token', (event) => {
					const token = String($(event.currentTarget).data('token') || '');
					const $container = $(event.currentTarget).closest('[data-metric-index], [data-matrix-metric-index], [data-card-index]');
					const inputEl = $container.find('.metric-formula-input')[0];
					if (!inputEl) return;
					const start = inputEl.selectionStart ?? inputEl.value.length;
					const end = inputEl.selectionEnd ?? inputEl.value.length;
					inputEl.value = inputEl.value.slice(0, start) + token + inputEl.value.slice(end);
					inputEl.focus();
					inputEl.setSelectionRange(start + token.length, start + token.length);
					$(inputEl).trigger('input');
				});

			// Open Visual Report Formula Modal for Flat Metric, Matrix Metric, or Summary KPI Card
			$(document)
				.off('click.reportDefinitionEditor', '.js-open-report-formula-modal')
				.on('click.reportDefinitionEditor', '.js-open-report-formula-modal', (event) => {
					const $container = $(event.currentTarget).closest('[data-metric-index], [data-matrix-metric-index], [data-card-index]');
					this.openReportFormulaModal($container);
				});

			$(document)
				.off('click.reportDefinitionEditor', '.js-rf-insert-token')
				.on('click.reportDefinitionEditor', '.js-rf-insert-token', (event) => {
					const token = String($(event.currentTarget).data('token') || '');
					const textarea = document.getElementById('rfFormulaTextarea');
					if (!textarea) return;
					const start = textarea.selectionStart ?? textarea.value.length;
					const end = textarea.selectionEnd ?? textarea.value.length;
					textarea.value = textarea.value.slice(0, start) + token + textarea.value.slice(end);
					textarea.focus();
					textarea.setSelectionRange(start + token.length, start + token.length);
				});

			$(document)
				.off('click.reportDefinitionEditor', '#btnRfInsertRatio')
				.on('click.reportDefinitionEditor', '#btnRfInsertRatio', () => {
					const chips = this.activeFormulaContext?.chips || [];
					const numFields = chips.filter(c => c.role.toLowerCase() === 'metric' || ['number', 'integer', 'decimal', 'float'].includes(c.type));
					const pool = numFields.length ? numFields : chips;
					const num = pool[0]?.key || 'NumeratorField';
					const den = pool[1]?.key || pool[0]?.key || 'DenominatorField';
					$('#rfFormulaTextarea').val(`([${num}] / NULLIF([${den}], 0)) * 100`).focus();
				});

			$(document)
				.off('click.reportDefinitionEditor', '#btnConfirmReportFormula')
				.on('click.reportDefinitionEditor', '#btnConfirmReportFormula', () => {
					this.applyReportFormulaFromModal();
				});

			$(document)
				.off('change.reportDefinitionEditor', '#reportTableConfigContainer .data-mapping[data-config="itemsPath"]')
				.on('change.reportDefinitionEditor', '#reportTableConfigContainer .data-mapping[data-config="itemsPath"]', () => {
					if (!this.tableEditor || typeof this.tableEditor.getAvailableFields !== 'function') return;
					const inspected = this.tableEditor.getAvailableFields(
						$('#reportTableConfigContainer .data-mapping[data-config="itemsPath"]').val()
					);
					if (inspected && inspected.length) {
						this.availableFields = inspected;
					}
					this.renderFlatGroupingEditor();
					this.renderMatrixEditor();
					this.renderSummaryCardsEditor();
				});

			// =================================================================
			// Unified KPI & Summary Cards Events
			// =================================================================
			$(document)
				.off('click.reportDefinitionEditor', '.btn-add-unified-card')
				.on('click.reportDefinitionEditor', '.btn-add-unified-card', () => {
					this.collectUnifiedSummaryCards();
					this.unifiedSummaryCards.push({
						cardKey: this.createConfigKey('summary'),
						aggKey: this.createConfigKey('kpi'),
						title: '',
						subtitle: '',
						visualizationType: 'Metric',
						field: '',
						function: 'Count',
						formula: '',
						formatString: 'N0',
						conditionalFormats: [],
						groupBy: [],
						sortDirection: 'desc',
						top: null
					});
					this.renderSummaryCardsEditor();
				});

			$(document)
				.off('click.reportDefinitionEditor', '.btn-remove-unified-card')
				.on('click.reportDefinitionEditor', '.btn-remove-unified-card', (event) => {
					this.collectUnifiedSummaryCards();
					const index = Number($(event.currentTarget).closest('[data-card-index]').data('card-index'));
					this.unifiedSummaryCards.splice(index, 1);
					this.renderSummaryCardsEditor();
				});

			$(document)
				.off('change.reportDefinitionEditor', '#reportSummaryCardsContainer .metric-field-select')
				.on('change.reportDefinitionEditor', '#reportSummaryCardsContainer .metric-field-select', (event) => {
					const $card = $(event.currentTarget).closest('[data-card-index]');
					const field = this.availableFields.find(x => x.key === String($(event.currentTarget).val()));
					const type = field?.type || 'unknown';
					const allowed = ['Count', 'DistinctCount'];
					if (['number', 'integer', 'decimal', 'float'].includes(type)) allowed.push('Sum', 'Average', 'Min', 'Max');
					else if (type === 'date') allowed.push('Min', 'Max');
					allowed.push('Formula');

					const $fn = $card.find('.metric-fn-select');
					const previous = String($fn.val() || 'Count');
					$fn.html(allowed.map(fn => `<option value="${fn}">${fn === 'Formula' ? 'Formula (KPI)' : fn}</option>`).join(''));
					$fn.val(allowed.includes(previous) ? previous : 'Count');

					const $title = $card.find('.card-title-input');
					if (field && !$title.val().trim()) {
						$title.val(`Total ${field.label || this.humanizeFieldName(field.key)}`);
					}

					this.collectUnifiedSummaryCards();
				});

			$(document)
				.off('change.reportDefinitionEditor', '#reportSummaryCardsContainer .metric-fn-select, #reportSummaryCardsContainer .card-viz-select, #reportSummaryCardsContainer .card-groupby-select')
				.on('change.reportDefinitionEditor', '#reportSummaryCardsContainer .metric-fn-select, #reportSummaryCardsContainer .card-viz-select, #reportSummaryCardsContainer .card-groupby-select', (event) => {
					const $target = $(event.currentTarget);
					const $card = $target.closest('[data-card-index]');

					if ($target.hasClass('card-groupby-select')) {
						const hasGroups = ($target.val() || []).length > 0;
						const $viz = $card.find('.card-viz-select');
						const curViz = String($viz.val() || 'Metric');
						const scalarSet = new Set(['Metric', 'Gauge']);
						if (hasGroups && scalarSet.has(curViz)) {
							$viz.val('BarChart');
						} else if (!hasGroups && !scalarSet.has(curViz)) {
							$viz.val('Metric');
						}
					}

					this.collectUnifiedSummaryCards();
					this.renderSummaryCardsEditor();
				});

			$(document)
				.off('click.reportDefinitionEditor', '.btn-add-card-cf')
				.on('click.reportDefinitionEditor', '.btn-add-card-cf', (event) => {
					this.collectUnifiedSummaryCards();
					const idx = Number($(event.currentTarget).closest('[data-card-index]').data('card-index'));
					this.unifiedSummaryCards[idx].conditionalFormats.push({
						operator: 'Gte',
						value: 80,
						valueTo: null,
						badgeClass: 'bg-success'
					});
					this.renderSummaryCardsEditor();
				});

			$(document)
				.off('click.reportDefinitionEditor', '.btn-remove-card-cf')
				.on('click.reportDefinitionEditor', '.btn-remove-card-cf', (event) => {
					this.collectUnifiedSummaryCards();
					const cIdx = Number($(event.currentTarget).closest('[data-card-index]').data('card-index'));
					const cfIdx = Number($(event.currentTarget).closest('[data-cf-index]').data('cf-index'));
					this.unifiedSummaryCards[cIdx].conditionalFormats.splice(cfIdx, 1);
					this.renderSummaryCardsEditor();
				});

			$(document)
				.off('input.reportDefinitionEditor change.reportDefinitionEditor', '#reportSummaryCardsContainer :input')
				.on('input.reportDefinitionEditor change.reportDefinitionEditor', '#reportSummaryCardsContainer :input', (event) => {
					const $target = $(event.currentTarget);
					if ($target.hasClass('cf-op')) {
						this.handleThresholdOperatorChange($target);
					}
					this.collectUnifiedSummaryCards();
				});

			$(document)
				.off('click.reportDefinitionEditor', '#btnPreviewReport')
				.on('click.reportDefinitionEditor', '#btnPreviewReport', () => {
					this.previewReport();
				});

			$(document)
				.off('click.reportDefinitionEditor', '#btnPreviewRefresh')
				.on('click.reportDefinitionEditor', '#btnPreviewRefresh', () => {
					if (this.previewViewerInstance) {
						this.previewViewerInstance.load(1, this.previewViewerInstance.pageSize);
					}
				});

			$(document)
				.off('click.reportDefinitionEditor', '#btnPreviewExportExcel')
				.on('click.reportDefinitionEditor', '#btnPreviewExportExcel', () => {
					if (this.previewViewerInstance) {
						this.previewViewerInstance.exportToExcel();
					}
				});

			$(document)
				.off('submit.reportDefinitionEditor', '#reportDefinitionForm')
				.on('submit.reportDefinitionEditor', '#reportDefinitionForm', (event) => {
					event.preventDefault();
					this.save();
				});


		}

		async hydrateEditorPage() {
			if (!this.$editor.length) return;

			try {
				const selectedDatasetId = this.getSelectedDatasetId();
				const existingTableConfig = this.readJsonConfig('TableConfiguration');

				this.renderMode = String(existingTableConfig?.renderMode || 'flat').toLowerCase() === 'matrix'
					? 'matrix'
					: 'flat';

				this.flatGroupBy = Array.isArray(existingTableConfig?.groupBy)
					? existingTableConfig.groupBy.map(String)
					: [];

				this.flatGroupByDateGrains = (existingTableConfig?.groupByDateGrains && typeof existingTableConfig.groupByDateGrains === 'object')
					? { ...existingTableConfig.groupByDateGrains }
					: {};

				this.flatMetricColumns = Array.isArray(existingTableConfig?.metricColumns)
					? existingTableConfig.metricColumns.map(m => ({
						key: String(m?.key || this.createConfigKey('metric')),
						field: String(m?.field || ''),
						function: String(m?.function || 'Count'),
						label: String(m?.label || ''),
						formula: String(m?.formula || ''),
						formatString: String(m?.formatString || 'N0'),
						showValueAs: String(m?.showValueAs || 'None'),
						conditionalFormats: this.normalizeConditionalFormats(m?.conditionalFormats)
					}))
					: [];

				this.matrixConfiguration = this.normalizeMatrixConfig(existingTableConfig?.matrix);

				this.aggregationConfiguration = this.normalizeAggregationConfig(
					this.readJsonConfig('AggregationConfiguration')
				);
				this.summaryConfiguration = this.normalizeSummaryConfig(
					this.readJsonConfig('SummaryConfiguration')
				);
				this.unifiedSummaryCards = this.mergeConfigsIntoUnifiedCards(
					this.aggregationConfiguration,
					this.summaryConfiguration
				);

				await Promise.all([
					this.loadDatasetsDropdown(selectedDatasetId),
					this.loadLookupDataProviders()
				]);

				this.initializeAccessSelectors();
				this.initializeValidation();

				await this.renderTableEditor(existingTableConfig);
				this.isDirty = false;
			} catch (err) {
				console.error('Error initializing report editor:', err);
				this.showError(
					err?.responseJSON?.message ||
					err?.message ||
					'Unable to initialize report editor.'
				);
			}
		}

		mergeConfigsIntoUnifiedCards(aggConfig, sumConfig) {
			const aggs = Array.isArray(aggConfig?.aggregations) ? aggConfig.aggregations : [];
			const cards = Array.isArray(sumConfig?.cards) ? sumConfig.cards : [];
			const aggByKey = new Map(aggs.map(a => [String(a.key).toLowerCase(), a]));
			const referencedAggKeys = new Set();

			const unified = cards.map(c => {
				const matchedAgg = aggByKey.get(String(c.aggregationKey || '').toLowerCase());
				if (matchedAgg) referencedAggKeys.add(String(matchedAgg.key).toLowerCase());

				return {
					cardKey: c.key || this.createConfigKey('summary'),
					aggKey: matchedAgg?.key || c.aggregationKey || this.createConfigKey('kpi'),
					title: c.title || matchedAgg?.label || '',
					subtitle: c.subtitle || '',
					visualizationType: c.visualizationType || 'Metric',
					field: matchedAgg?.field || '',
					function: matchedAgg?.function || 'Count',
					formula: matchedAgg?.formula || '',
					formatString: matchedAgg?.formatString || (c.format === 'percent' ? 'P2' : (c.decimalPlaces > 0 ? 'N2' : 'N0')),
					conditionalFormats: this.normalizeConditionalFormats(matchedAgg?.conditionalFormats || c.conditionalFormats),
					groupBy: Array.isArray(matchedAgg?.groupBy) ? [...matchedAgg.groupBy] : [],
					sortDirection: matchedAgg?.sortDirection || 'desc',
					top: matchedAgg?.top ?? null
				};
			});

			// Preserve any legacy unreferenced aggregations so no existing data is lost on edit
			aggs.forEach(a => {
				if (referencedAggKeys.has(String(a.key).toLowerCase())) return;
				const grouped = Array.isArray(a.groupBy) && a.groupBy.length > 0;
				unified.push({
					cardKey: this.createConfigKey('summary'),
					aggKey: a.key,
					title: a.label || this.humanizeFieldName(a.key),
					subtitle: '',
					visualizationType: grouped ? 'BarChart' : 'Metric',
					field: a.field || '',
					function: a.function || 'Count',
					formula: a.formula || '',
					formatString: a.formatString || 'N0',
					conditionalFormats: this.normalizeConditionalFormats(a.conditionalFormats),
					groupBy: grouped ? [...a.groupBy] : [],
					sortDirection: a.sortDirection || 'desc',
					top: a.top ?? null
				});
			});

			return unified;
		}

		handleThresholdOperatorChange($target) {
			if (!$target.hasClass('cf-op')) return;
			const op = String($target.val());
			const isStrOp = ['StrEq', 'StrNeq', 'Contains', 'StartsWith', 'EndsWith', 'In'].includes(op);
			const $cfRow = $target.closest('[data-cf-index]');
			const $valInput = $cfRow.find('.cf-val');
			$valInput.attr('type', isStrOp ? 'text' : 'number');
			if (isStrOp) {
				$valInput.removeAttr('step').attr('placeholder', op === 'In' ? 'Val1, Val2' : 'Text...').css('width', '125px');
			} else {
				$valInput.attr('step', 'any').attr('placeholder', '0').css('width', '85px');
			}
			$cfRow.find('.cf-val-to').toggleClass('d-none', op !== 'Between');
		}

		isStringThresholdOp(op) {
			return ['StrEq', 'StrNeq', 'Contains', 'StartsWith', 'EndsWith', 'In'].includes(String(op || ''));
		}

		normalizeConditionalFormats(rules) {
			if (!Array.isArray(rules)) return [];
			return rules.map(r => {
				const op = String(r?.operator || 'Gte');
				const isStr = this.isStringThresholdOp(op);
				return {
					operator: op,
					value: isStr ? String(r?.value ?? '') : Number(r?.value ?? 0),
					valueTo: r?.valueTo != null && r.valueTo !== '' ? Number(r.valueTo) : null,
					badgeClass: String(r?.badgeClass || 'bg-success')
				};
			});
		}

		renderConditionalFormatRulesHtml(rules, removeBtnClass) {
			const list = Array.isArray(rules) ? rules : [];
			if (!list.length) return '';

			const ops = [
				{ val: 'Gte', label: '>=' },
				{ val: 'Gt', label: '>' },
				{ val: 'Lte', label: '<=' },
				{ val: 'Lt', label: '<' },
				{ val: 'Eq', label: '=' },
				{ val: 'Between', label: 'Between' },
				{ val: 'StrEq', label: 'Text =' },
				{ val: 'StrNeq', label: 'Text !=' },
				{ val: 'Contains', label: 'Contains' },
				{ val: 'StartsWith', label: 'Starts With' },
				{ val: 'EndsWith', label: 'Ends With' },
				{ val: 'In', label: 'In List' }
			];

			const styles = [
				{ val: 'bg-success', label: 'Green (Success)' },
				{ val: 'bg-warning', label: 'Yellow (Warning)' },
				{ val: 'bg-danger', label: 'Red (Danger)' },
				{ val: 'bg-info', label: 'Blue (Info)' },
				{ val: 'bg-secondary', label: 'Gray (Neutral)' }
			];

			return list.map((r, cfIdx) => {
				const isStr = this.isStringThresholdOp(r.operator);
				return `
                <div class="d-flex flex-wrap align-items-center gap-1 mt-1 cf-rule-row" data-cf-index="${cfIdx}">
                    <span class="small text-muted">When</span>
                    <select class="form-select form-select-sm w-auto cf-op">
                        ${ops.map(o => `<option value="${o.val}" ${r.operator === o.val ? 'selected' : ''}>${o.label}</option>`).join('')}
                    </select>
                    <input type="${isStr ? 'text' : 'number'}" ${isStr ? '' : 'step="any"'}
                           class="form-control form-control-sm cf-val"
                           style="width: ${isStr ? '125px' : '85px'};"
                           placeholder="${isStr ? (r.operator === 'In' ? 'Val1, Val2' : 'Text...') : '0'}"
                           value="${this.escapeHtml(r.value)}" />
                    <input type="number" step="any" class="form-control form-control-sm cf-val-to ${r.operator === 'Between' ? '' : 'd-none'}" style="width: 85px;" placeholder="Max" value="${this.escapeHtml(r.valueTo ?? '')}" />
                    <span class="small text-muted">Highlight</span>
                    <select class="form-select form-select-sm w-auto cf-badge">
                        ${styles.map(s => `<option value="${s.val}" ${r.badgeClass === s.val ? 'selected' : ''}>${s.label}</option>`).join('')}
                    </select>
                    <button type="button" class="btn btn-sm btn-outline-danger ${removeBtnClass}" title="Remove rule"><i class="fa fa-x"></i></button>
                </div>
            `;
			}).join('');
		}

		// =====================================================================
		// SHARED METRIC / FORMULA BUILDER CARD (Used by Flat, Matrix & Summary)
		// =====================================================================
		renderUnifiedMetricRowHtml(config) {
			const {
				rowAttr,
				keyValue,
				keyClass,
				fnValue,
				allowedFunctions,
				fieldValue,
				fieldOptionsHtml,
				formulaValue,
				formulaPlaceholder,
				availableChips,
				labelValue,
				labelPlaceholder,
				labelClass = 'metric-label-input',
				formatValue,
				showValueAsOptionsHtml = '',
				showValueAsValue = 'None',
				conditionalFormats = [],
				addCfBtnClass,
				removeCfBtnClass,
				removeRowBtnClass,
				disableRemoveRow = false
			} = config;

			const isFormula = String(fnValue || '').toLowerCase() === 'formula';

			const fieldOrFormulaHtml = isFormula
				? `<div class="d-flex justify-content-between align-items-center mb-1">
                       <label class="form-label small mb-0">Formula <span class="text-danger">*</span></label>
                       <button type="button" class="btn btn-xs btn-outline-primary py-0 px-2 js-open-report-formula-modal">
                           <i class="fas fa-calculator me-1"></i> Visual Builder
                       </button>
                   </div>
                   <input type="text" class="form-control form-control-sm font-monospace metric-formula-input"
                          value="${this.escapeHtml(formulaValue || '')}" placeholder="${this.escapeHtml(formulaPlaceholder)}">
                   <div class="mt-1 d-flex flex-wrap gap-1">${availableChips || '<span class="text-muted" style="font-size:0.7rem;">Select a dataset to reference [field]</span>'}</div>`
				: `<label class="form-label small mb-1">Source Field</label>
                   <select class="form-select form-select-sm metric-field-select">
                       <option value="">Select field</option>
                       ${fieldOptionsHtml}
                   </select>`;

			const showValueAsSelectHtml = showValueAsOptionsHtml
				? `<select class="form-select form-select-sm mt-1 metric-showas-select">${showValueAsOptionsHtml}</select>`
				: '';

			return `
                <div class="border rounded bg-white p-2 mb-2" ${rowAttr}>
                    <div class="row g-2 align-items-start">
                        <div class="col-md-2">
                            <label class="form-label small mb-1">Key</label>
                            <input type="text" class="form-control form-control-sm font-monospace ${keyClass}" value="${this.escapeHtml(keyValue)}">
                        </div>
                        <div class="col-md-2">
                            <label class="form-label small mb-1">Calculation</label>
                            <select class="form-select form-select-sm metric-fn-select">
                                ${allowedFunctions.map(fn => `<option value="${fn}" ${fnValue === fn ? 'selected' : ''}>${fn === 'Formula' ? 'Formula (KPI)' : fn}</option>`).join('')}
                            </select>
                        </div>
                        <div class="col-md-3">
                            ${fieldOrFormulaHtml}
                        </div>
                        <div class="col-md-2">
                            <label class="form-label small mb-1">Display Label</label>
                            <input type="text" class="form-control form-control-sm ${labelClass}" value="${this.escapeHtml(labelValue)}" placeholder="${this.escapeHtml(labelPlaceholder)}">
                        </div>
                        <div class="col-md-2">
                            <label class="form-label small mb-1">Format${showValueAsOptionsHtml ? ' / Show As' : ''}</label>
                            <select class="form-select form-select-sm metric-format-select">
                                <option value="N0" ${formatValue !== 'N2' && formatValue !== 'P2' && formatValue !== 'Text' ? 'selected' : ''}>Integer (N0)</option>
                                <option value="N2" ${formatValue === 'N2' ? 'selected' : ''}>Decimal (N2)</option>
                                <option value="P2" ${formatValue === 'P2' ? 'selected' : ''}>Percent (0.00%)</option>
                                <option value="Text" ${formatValue === 'Text' ? 'selected' : ''}>Text (CONCAT)</option>
                            </select>
                            ${showValueAsSelectHtml}
                        </div>
                        <div class="col-md-1 text-end pt-4">
                            <button type="button" class="btn btn-sm btn-outline-danger ${removeRowBtnClass}" title="Remove" ${disableRemoveRow ? 'disabled' : ''}>
                                <i class="fas fa-trash"></i>
                            </button>
                        </div>
                    </div>
                    <div class="mt-2 pt-1 border-top">
                        <button type="button" class="btn btn-sm btn-outline-secondary py-0 px-2 ${addCfBtnClass}">+ Threshold Highlight</button>
                        ${this.renderConditionalFormatRulesHtml(conditionalFormats, removeCfBtnClass)}
                    </div>
                </div>
            `;
		}

		async loadLookupDataProviders() {
			if (!this.urls.providers) return [];
			try {
				const response = await $.ajax({
					url: this.urls.providers,
					type: 'GET'
				});
				if (response && response.success === true && Array.isArray(response.data)) {
					this.dataProviders = response.data;
				}
			} catch (err) {
				console.warn('Could not load lookup data providers:', err);
			}
			return this.dataProviders;
		}

		async loadDatasetsDropdown(selectedDatasetId = null) {
			const $select = this.getDatasetSelect();
			if (!$select.length) return [];

			if (!this.urls.datasets) {
				throw new Error('The datasets endpoint is not configured.');
			}

			const rawSelected = String(
				selectedDatasetId ?? this.getSelectedDatasetId() ?? ''
			).trim();
			const selectedVal = rawSelected === '0' ? '' : rawSelected;

			const response = await $.ajax({
				url: this.urls.datasets,
				type: 'GET'
			});

			if (!response || response.success !== true) {
				throw new Error(response?.message || 'Unable to load datasets.');
			}

			this.datasets = Array.isArray(response.data) ? response.data : [];
			this.datasetsById.clear();

			$select.empty().append(new Option('Select dataset', ''));

			this.datasets.forEach(ds => {
				const idStr = String(ds.datasetDefinitionID);
				this.datasetsById.set(idStr, ds);

				const option = new Option(ds.displayName, idStr);
				$(option)
					.attr('data-description', ds.description || '')
					.attr('data-dataset-key', ds.datasetKey || '');

				$select.append(option);
			});

			if (selectedVal) {
				$select.val(selectedVal);

				if (String($select.val() || '') !== selectedVal) {
					console.warn('The saved report dataset is not available:', selectedVal);
					this.showError('The previously selected dataset is no longer available.');
				}
			} else {
				$select.val('');
			}

			if ($select.hasClass('select2-hidden-accessible')) {
				$select.select2('destroy');
			}

			if ($.fn.select2) {
				$select.select2({
					theme: 'bootstrap-5',
					placeholder: 'Select dataset',
					width: '100%',
					allowClear: true
				});
			}

			$select.attr('data-selected-value', String($select.val() || ''));

			return this.datasets;
		}

		getFieldsFromDataset(datasetId) {
			if (!datasetId) return [];
			const descriptor = this.datasetsById.get(String(datasetId).trim());
			if (!descriptor) return [];

			const dims = Array.isArray(descriptor.availableDimensions) ? descriptor.availableDimensions : [];
			const metrics = Array.isArray(descriptor.availableMetrics) ? descriptor.availableMetrics : [];

			const mapField = (item, defaultRole, fallbackType) => {
				if (typeof item === 'string') {
					return {
						key: item,
						label: this.humanizeFieldName(item),
						type: fallbackType,
						role: defaultRole
					};
				}
				return {
					key: item.key,
					label: item.label || this.humanizeFieldName(item.key),
					type: item.dataType || fallbackType,
					role: item.role || defaultRole
				};
			};

			return [
				...dims.map(d => mapField(d, 'Dimension', 'string')),
				...metrics.map(m => mapField(m, 'Metric', 'number'))
			];
		}

		getDimensionFields() {
			return (this.availableFields || []).filter(
				f => String(f.role || '').toLowerCase() !== 'metric'
			);
		}

		getMetricFields() {
			return (this.availableFields || []).filter(
				f => String(f.role || '').toLowerCase() === 'metric'
			);
		}

		humanizeFieldName(name) {
			return String(name || '')
				.replace(/([a-z0-9])([A-Z])/g, '$1 $2')
				.replace(/^./, s => s.toUpperCase());
		}

		getSelectedDatasetId() {
			const $select = this.getDatasetSelect();
			if (!$select.length) return '';

			const selectedValue =
				$select.attr('data-selected-value') ??
				$select.data('selected-value') ??
				$('#selectedReportDatasetDefinition').val() ??
				$('#selectedReportDataProvider').val() ??
				$select.val() ??
				'';

			const normalized = String(selectedValue).trim();
			return normalized === '0' ? '' : normalized;
		}

		ensureMatrixLayoutContainers($container) {
			if ($('#reportRenderModeToolbar').length) return;

			const toolbarHtml = `
                <div id="reportRenderModeToolbar" class="d-flex flex-wrap align-items-center justify-content-between gap-2 bg-light border rounded p-3 mb-3">
                    <div>
                        <strong class="d-block small text-uppercase text-muted">Report Layout Mode</strong>
                        <span class="small text-muted">Choose a flat table (raw or grouped) or a multi-tier cross-tab matrix.</span>
                    </div>
                    <div class="btn-group" role="group" aria-label="Report render mode">
                        <input type="radio" class="btn-check" name="reportRenderModeSwitch" id="renderModeFlat" value="flat" ${this.renderMode === 'flat' ? 'checked' : ''}>
                        <label class="btn btn-sm btn-outline-primary" for="renderModeFlat">
                            <i class="fas fa-table me-1"></i> Flat Table
                        </label>
                        <input type="radio" class="btn-check" name="reportRenderModeSwitch" id="renderModeMatrix" value="matrix" ${this.renderMode === 'matrix' ? 'checked' : ''}>
                        <label class="btn btn-sm btn-outline-primary" for="renderModeMatrix">
                            <i class="fas fa-border-all me-1"></i> Cross-Tab Matrix
                        </label>
                    </div>
                </div>
                <div id="flatGroupingConfigHost" class="mb-3"></div>
                <div id="reportMatrixConfigContainer" class="mb-3"></div>
                <div id="reportFlatTableEditorHost"></div>
                <div id="reportDrillThroughConfigHost" class="mt-4"></div>
            `;

			$container.empty().append(toolbarHtml);
		}


		getDefaultDrillThroughConfiguration() {
			return {
				enabled: false,
				pageSize: 15,
				showPagination: true,
				showSearch: true,
				columns: []
			};
		}

		normalizeDrillThroughConfiguration(config, legacyEnabled, fields = []) {
			const source = config && typeof config === 'object' ? config : null;

			// Older reports only have enableDrillThrough. Preserve their previous
			// behavior by selecting all registered dataset fields until configured.
			const legacyColumns = !source && legacyEnabled === true
				? (fields || []).map(field => ({
					key: String(field.key || ''),
					label: String(field.label || this.humanizeFieldName(field.key)),
					visible: true,
					sortable: true,
					formatString: null
				}))
				: [];

			const rawColumns = Array.isArray(source?.columns)
				? source.columns
				: legacyColumns;

			const fieldMap = new Map(
				(fields || []).map(field => [String(field.key || '').toLowerCase(), field])
			);

			const columns = rawColumns
				.filter(column => column && String(column.key || '').trim())
				.map(column => {
					const key = String(column.key).trim();
					const field = fieldMap.get(key.toLowerCase());
					return {
						key,
						label: String(column.label || field?.label || this.humanizeFieldName(key)),
						visible: column.visible !== false,
						sortable: column.sortable !== false,
						formatString: column.formatString || null
					};
				})
				.filter(column => fieldMap.has(column.key.toLowerCase()));

			return {
				enabled: source ? source.enabled === true : legacyEnabled === true,
				pageSize: Number(source?.pageSize) > 0
					? Math.min(100, Math.max(1, Number(source.pageSize)))
					: 15,
				showPagination: source?.showPagination !== false,
				showSearch: source?.showSearch !== false,
				columns
			};
		}

		collectDrillThroughConfiguration() {
			const $host = $('#reportDrillThroughConfigHost');
			if (!$host.length || !$host.find('.drill-through-enabled').length) {
				return this.drillThroughConfiguration;
			}

			const enabled = $host.find('.drill-through-enabled').is(':checked');
			const columns = [];

			$host.find('.drill-through-column-row').each((_, element) => {
				const $row = $(element);
				if (!$row.find('.drill-through-column-enabled').is(':checked')) return;

				const key = String($row.attr('data-field-key') || '').trim();
				if (!key) return;

				const field = (this.drillThroughFields || []).find(
					item => String(item.key || '').toLowerCase() === key.toLowerCase()
				);

				columns.push({
					key,
					label: String($row.find('.drill-through-column-label').val() || '').trim()
						|| field?.label
						|| this.humanizeFieldName(key),
					visible: true,
					sortable: $row.find('.drill-through-column-sortable').is(':checked'),
					formatString: null
				});
			});

			this.drillThroughConfiguration = {
				enabled,
				pageSize: Math.min(100, Math.max(1,
					Number($host.find('.drill-through-page-size').val()) || 15
				)),
				showPagination: $host.find('.drill-through-show-pagination').is(':checked'),
				showSearch: $host.find('.drill-through-show-search').is(':checked'),
				columns
			};

			return this.drillThroughConfiguration;
		}

		renderDrillThroughEditor() {
			const $host = $('#reportDrillThroughConfigHost');
			if (!$host.length) return;

			const config = this.drillThroughConfiguration || this.getDefaultDrillThroughConfiguration();
			const fields = this.drillThroughFields || [];
			const configured = new Map(
				(config.columns || []).map(column => [String(column.key || '').toLowerCase(), column])
			);

			const rowsHtml = fields.map(field => {
				const key = String(field.key || '');
				const saved = configured.get(key.toLowerCase());
				const included = Boolean(saved && saved.visible !== false);
				const label = saved?.label || field.label || this.humanizeFieldName(key);

				return `
					<tr class="drill-through-column-row" data-field-key="${this.escapeHtml(key)}">
						<td class="align-middle">
							<input type="checkbox" class="form-check-input drill-through-column-enabled"
								   aria-label="Include ${this.escapeHtml(label)}" ${included ? 'checked' : ''}>
						</td>
						<td class="align-middle">
							<span class="fw-semibold">${this.escapeHtml(field.label || key)}</span>
							<div class="small text-muted font-monospace">${this.escapeHtml(key)}</div>
						</td>
						<td>
							<input type="text" class="form-control form-control-sm drill-through-column-label"
								   value="${this.escapeHtml(label)}" ${included ? '' : 'disabled'}
								   aria-label="Display label for ${this.escapeHtml(key)}">
						</td>
						<td class="text-center align-middle">
							<input type="checkbox" class="form-check-input drill-through-column-sortable"
								   aria-label="Allow sorting by ${this.escapeHtml(key)}"
								   ${saved?.sortable !== false ? 'checked' : ''} ${included ? '' : 'disabled'}>
						</td>
					</tr>`;
			}).join('');

			$host.html(`
				<div class="card border-secondary">
					<div class="card-header d-flex flex-wrap justify-content-between align-items-center gap-2">
						<div>
							<strong class="small">Drill-through Details</strong>
							<div class="small text-muted">Configure the fields shown when users open the underlying records of a report cell or row.</div>
						</div>
						<div class="form-check form-switch mb-0">
							<input class="form-check-input drill-through-enabled" type="checkbox"
								   id="reportDrillThroughEnabled" ${config.enabled ? 'checked' : ''}>
							<label class="form-check-label small" for="reportDrillThroughEnabled">Enable drill-through</label>
						</div>
					</div>
					<div class="card-body ${config.enabled ? '' : 'd-none'}" id="reportDrillThroughOptions">
						<div class="row g-3 mb-3">
							<div class="col-md-4">
								<label class="form-label small">Page Size</label>
								<input type="number" min="1" max="100"
									   class="form-control form-control-sm drill-through-page-size"
									   value="${Number(config.pageSize || 15)}">
							</div>
							<div class="col-md-4 d-flex align-items-end">
								<div class="form-check mb-2">
									<input type="checkbox" class="form-check-input drill-through-show-pagination"
										   id="drillThroughShowPagination" ${config.showPagination !== false ? 'checked' : ''}>
									<label class="form-check-label small" for="drillThroughShowPagination">Show pagination</label>
								</div>
							</div>
							<div class="col-md-4 d-flex align-items-end">
								<div class="form-check mb-2">
									<input type="checkbox" class="form-check-input drill-through-show-search"
										   id="drillThroughShowSearch" ${config.showSearch !== false ? 'checked' : ''}>
									<label class="form-check-label small" for="drillThroughShowSearch">Show search</label>
								</div>
							</div>
						</div>
						<div class="d-flex justify-content-between align-items-center mb-2">
							<label class="form-label fw-semibold small mb-0">Fields to display</label>
							<span class="small text-muted">Select fields and customize their display labels.</span>
						</div>
						<div class="table-responsive border rounded">
							<table class="table table-sm table-hover align-middle mb-0">
								<thead class="table-light">
									<tr>
										<th style="width: 44px;">Use</th>
										<th>Dataset Field</th>
										<th>Display Label</th>
										<th class="text-center" style="width: 90px;">Sortable</th>
									</tr>
								</thead>
								<tbody>
									${rowsHtml || '<tr><td colspan="4" class="text-muted text-center py-3">No dataset fields are available.</td></tr>'}
								</tbody>
							</table>
						</div>
					</div>
				</div>
			`);

			$host.find('.drill-through-enabled').off('change.drillThroughUi').on('change.drillThroughUi', function () {
				$host.find('#reportDrillThroughOptions').toggleClass('d-none', !this.checked);
			});

			$host.find('.drill-through-column-enabled').off('change.drillThroughUi').on('change.drillThroughUi', function () {
				const $row = $(this).closest('.drill-through-column-row');
				$row.find('.drill-through-column-label, .drill-through-column-sortable').prop('disabled', !this.checked);
			});
		}

		toggleRenderModePanels() {
			const isMatrix = this.renderMode === 'matrix';
			$('#reportMatrixConfigContainer').toggleClass('d-none', !isMatrix);
			$('#flatGroupingConfigHost').toggleClass('d-none', isMatrix);

			if (this.tableEditor && typeof this.tableEditor.setMatrixMode === 'function') {
				this.tableEditor.setMatrixMode(isMatrix);
			}
		}

		// =====================================================================
		// Visual Flat Table SQL Group-By, Date Grain & Metric Columns Builder
		// =====================================================================
		renderFlatGroupingEditor() {
			const $host = $('#flatGroupingConfigHost');
			if (!$host.length) return;

			if (this.renderMode !== 'flat' || !this.isCurrentSelectionRegisteredDataset()) {
				$host.empty();
				return;
			}

			const fields = this.availableFields || [];
			const dimensionFields = this.getDimensionFields();
			const checkboxesHtml = dimensionFields.map(f => {
				const checked = this.flatGroupBy.includes(f.key);
				const isDate = this.isDateField(f.key);
				const curGrain = this.flatGroupByDateGrains[f.key] || 'None';

				const grainSelectHtml = (checked && isDate)
					? `<select class="form-select form-select-sm mt-1 flat-groupby-grain" data-field-key="${this.escapeHtml(f.key)}">
                           <option value="None" ${curGrain === 'None' ? 'selected' : ''}>Exact Date</option>
                           <option value="Day" ${curGrain === 'Day' ? 'selected' : ''}>Bucket by Day</option>
                           <option value="Month" ${curGrain === 'Month' ? 'selected' : ''}>Bucket by Month</option>
                           <option value="Quarter" ${curGrain === 'Quarter' ? 'selected' : ''}>Bucket by Quarter</option>
                           <option value="Year" ${curGrain === 'Year' ? 'selected' : ''}>Bucket by Year</option>
                       </select>`
					: '';

				return `
                    <div class="col-md-4 col-sm-6 mb-2">
                        <div class="form-check">
                            <input class="form-check-input flat-groupby-check" type="checkbox"
                                   value="${this.escapeHtml(f.key)}" id="fgb_${this.escapeHtml(f.key)}" ${checked ? 'checked' : ''}>
                            <label class="form-check-label small" for="fgb_${this.escapeHtml(f.key)}">
                                ${this.escapeHtml(f.label)} <span class="text-muted">(${this.escapeHtml(f.key)})</span>
                            </label>
                            ${grainSelectHtml}
                        </div>
                    </div>`;
			}).join('');

			const metricRowsHtml = this.flatMetricColumns.length
				? this.flatMetricColumns.map((m, idx) => {
					const isFormula = String(m.function || '').toLowerCase() === 'formula';
					const selectedField = fields.find(f => f.key === m.field);
					const isNumeric = ['number', 'integer', 'decimal', 'float'].includes(selectedField?.type || '');
					const allowedFns = isNumeric || isFormula
						? ['DistinctCount', 'Count', 'Sum', 'Average', 'Min', 'Max', 'Formula']
						: ['DistinctCount', 'Count', 'Formula'];

					const fieldOptionsHtml = fields.map(f =>
						`<option value="${this.escapeHtml(f.key)}" ${m.field === f.key ? 'selected' : ''}>${this.escapeHtml(f.label)} (${this.escapeHtml(f.key)})</option>`
					).join('');

					const otherMetricChips = this.getDatasetFormulaChips()
						.map(df => `<button type="button" class="btn btn-sm btn-outline-primary py-0 px-2 js-insert-report-token" data-token="[${this.escapeHtml(df.key)}]">[${this.escapeHtml(df.key)}]</button>`)
						.join(' ');

					const showValueAsOptionsHtml = `
                        <option value="None" ${m.showValueAs === 'None' || !m.showValueAs ? 'selected' : ''}>Normal Value</option>
                        <option value="PercentOfGrandTotal" ${m.showValueAs === 'PercentOfGrandTotal' ? 'selected' : ''}>% of Grand Total</option>
                        <option value="RunningTotal" ${m.showValueAs === 'RunningTotal' ? 'selected' : ''}>Running Total</option>
                    `;

					return this.renderUnifiedMetricRowHtml({
						rowAttr: `data-metric-index="${idx}"`,
						keyValue: m.key,
						keyClass: 'flat-metric-key',
						fnValue: m.function,
						allowedFunctions: allowedFns,
						fieldValue: m.field,
						fieldOptionsHtml,
						formulaValue: m.formula,
						formulaPlaceholder: 'e.g. ([metric_1] / NULLIF([metric_2], 0)) * 100',
						availableChips: otherMetricChips,
						labelValue: m.label,
						labelPlaceholder: 'e.g. Approval Rate',
						formatValue: m.formatString,
						showValueAsOptionsHtml,
						showValueAsValue: m.showValueAs,
						conditionalFormats: m.conditionalFormats,
						addCfBtnClass: 'btn-add-flat-cf',
						removeCfBtnClass: 'btn-remove-flat-cf',
						removeRowBtnClass: 'btn-remove-flat-metric',
						disableRemoveRow: false
					});
				}).join('')
				: `<div class="text-muted small fst-italic">No aggregated columns configured. Select at least one Group By field above, then click "+ Add Metric / KPI Column" to add totals, ratios, or threshold badges.</div>`;

			const isGrouped = this.flatGroupBy.length > 0;

			$host.html(`
                <div class="card border-info shadow-sm">
                    <div class="card-header bg-info bg-opacity-10 py-2 d-flex justify-content-between align-items-center">
                        <div>
                            <strong class="text-dark small"><i class="fas fa-layer-group me-1 text-info"></i> Row Grouping &amp; Aggregated Columns (Optional SQL GROUP BY)</strong>
                            <span class="d-block text-muted" style="font-size: 0.75rem;">Leave unchecked for raw detail records (configure formatting &amp; thresholds in the Columns table below), or check dimensions to group rows.</span>
                        </div>
                        <span class="badge ${isGrouped ? 'bg-success' : 'bg-secondary'}">
                            ${isGrouped ? `Grouped (${this.flatGroupBy.length} field${this.flatGroupBy.length > 1 ? 's' : ''})` : 'Ungrouped Raw Rows'}
                        </span>
                    </div>
                    <div class="card-body bg-light">
                        <div class="mb-3">
                            <label class="form-label fw-semibold small mb-1">1. Group Rows By (Unique Row Grain — up to 8 fields)</label>
                            <div class="row border rounded p-2 mx-0 bg-white" style="max-height: 210px; overflow-y: auto;">
                                ${checkboxesHtml}
                            </div>
                        </div>

                        <div>
                            <div class="d-flex justify-content-between align-items-center mb-2">
                                <label class="form-label fw-semibold small mb-0">2. Aggregated Metric Columns &amp; Computed KPIs</label>
                                <button type="button" class="btn btn-sm btn-outline-primary py-0 btn-add-flat-metric">
                                    + Add Custom / Metric Column
                                </button>
                            </div>
                            <div id="flatMetricColumnsContainer">
                                ${metricRowsHtml}
                            </div>
                        </div>
                    </div>
                </div>
            `);
		}

		collectFlatMetricColumns() {
			const updated = [];
			const existing = this.flatMetricColumns || [];
			$('#flatMetricColumnsContainer [data-metric-index]').each((_, el) => {
				const $row = $(el);
				const idx = Number($row.attr('data-metric-index'));
				const prev = existing[idx] || {};
				const key = String($row.find('.flat-metric-key').val() || prev.key || this.createConfigKey('metric')).trim().replace(/[^a-zA-Z0-9_]/g, '');
				const fn = String($row.find('.metric-fn-select').val() || 'Count').trim();
				const isFormula = fn.toLowerCase() === 'formula';
				const field = isFormula ? '' : String($row.find('.metric-field-select').val() || '').trim();
				const formula = isFormula ? String($row.find('.metric-formula-input').val() || '').trim() : '';
				const label = String($row.find('.metric-label-input').val() || '').trim();
				const formatString = String($row.find('.metric-format-select').val() || 'N0').trim();
				const showValueAs = String($row.find('.metric-showas-select').val() || 'None').trim();

				const conditionalFormats = [];
				$row.find('.cf-rule-row').each((__, cfEl) => {
					const $cf = $(cfEl);
					const op = String($cf.find('.cf-op').val() || 'Gte');
					const isStr = this.isStringThresholdOp(op);
					const rawVal = String($cf.find('.cf-val').val() ?? '');
					const val = isStr ? rawVal.trim() : Number(rawVal || 0);
					const valToRaw = String($cf.find('.cf-val-to').val() || '').trim();
					conditionalFormats.push({
						operator: op,
						value: val,
						valueTo: op === 'Between' && valToRaw !== '' ? Number(valToRaw) : null,
						badgeClass: String($cf.find('.cf-badge').val() || 'bg-success')
					});
				});

				updated.push({
					key,
					field,
					function: fn,
					label: label || (isFormula ? key : (field ? `${fn} (${this.humanizeFieldName(field)})` : fn)),
					formula: formula || null,
					formatString,
					showValueAs,
					conditionalFormats
				});
			});

			this.flatMetricColumns = updated;
			this.syncGroupedFlatColumns();
		}

		syncGroupedFlatColumns() {
			if (this.renderMode !== 'flat' || !this.isCurrentSelectionRegisteredDataset()) return;

			const currentSerialized = this.tableEditor && typeof this.tableEditor.serialize === 'function'
				? (this.tableEditor.serialize() || {})
				: (this.readJsonConfig('TableConfiguration') || {});

			const baseDatasetFields = this.availableFields || [];
			const baseKeys = new Set(baseDatasetFields.map(f => f.key.toLowerCase()));

			if (this.tableEditor) {
				this.tableEditor.schemaFields = [
					...baseDatasetFields,
					...this.flatMetricColumns
						.filter(m => m.key && !baseKeys.has(m.key.toLowerCase()))
						.map(m => ({
							key: m.key,
							label: m.label || m.key,
							type: m.formatString === 'Text' ? 'string' : 'number'
						}))
				];
			}

			const existingColMap = new Map(
				(currentSerialized.columns || []).map(c => [c.key.toLowerCase(), c])
			);
			const isGrouped = this.flatGroupBy.length > 0;
			const groupSet = new Set(this.flatGroupBy.map(k => k.toLowerCase()));

			const allDatasetCols = baseDatasetFields.map(f => {
				const prev = existingColMap.get(f.key.toLowerCase());
				return {
					key: f.key,
					label: prev?.label || f.label || this.humanizeFieldName(f.key),
					visible: isGrouped ? groupSet.has(f.key.toLowerCase()) : (prev ? prev.visible !== false : true),
					filterable: Boolean(prev?.filterable),
					sortable: prev ? prev.sortable !== false : true,
					formatString: prev?.formatString || null,
					conditionalFormats: prev?.conditionalFormats || []
				};
			});

			const metricCols = this.flatMetricColumns.map(m => ({
				key: m.key,
				label: m.label || `${m.function} (${m.field})`,
				visible: true,
				filterable: false,
				sortable: isGrouped,
				formatString: m.formatString,
				conditionalFormats: m.conditionalFormats
			}));

			const updatedConfig = {
				...currentSerialized,
				groupBy: [...this.flatGroupBy],
				groupByDateGrains: Object.keys(this.flatGroupByDateGrains).length ? { ...this.flatGroupByDateGrains } : null,
				metricColumns: [...this.flatMetricColumns],
				columns: [...allDatasetCols, ...metricCols]
			};

			if (this.tableEditor && typeof this.tableEditor.setConfig === 'function') {
				this.tableEditor.setConfig(updatedConfig);
			}

			this.syncTableConfigurationJson();
		}

		async renderTableEditor(config) {
			const $container = $('#reportTableConfigContainer');
			if (!$container.length) return;

			const renderVersion = ++this.configurationRenderVersion;
			const datasetId = String(this.getDatasetSelect().val() || '').trim();
			const dataset = this.datasetsById.get(datasetId) || null;

			this.currentDatasetId = datasetId;
			this.destroyTableEditor();

			if (!dataset) {
				this.availableFields = [];
				this.drillThroughFields = [];
				this.drillThroughConfiguration = this.getDefaultDrillThroughConfiguration();
				$container.html(
					'<div class="text-muted small">Select a dataset to configure the report.</div>'
				);
				this.writeJsonConfig('TableConfiguration', {});
				this.renderReportConfigurations(false);
				return;
			}

			if (config && config.renderMode) {
				this.renderMode = String(config.renderMode).toLowerCase() === 'matrix' ? 'matrix' : 'flat';
			}
			if (config && config.matrix) {
				this.matrixConfiguration = this.normalizeMatrixConfig(config.matrix);
			}

			this.ensureMatrixLayoutContainers($container);
			const $flatHost = $('#reportFlatTableEditorHost');

			const datasetFields = this.getFieldsFromDataset(datasetId);
			this.drillThroughFields = datasetFields;
			this.drillThroughConfiguration = this.normalizeDrillThroughConfiguration(
				config?.drillThroughConfiguration,
				config?.enableDrillThrough,
				datasetFields
			);

			const datasetProviderAdapter = {
				dataProviderID: dataset.datasetDefinitionID,
				name: dataset.displayName,
				description: dataset.description || '',
				dataSource: dataset.datasetKey
			};

			if (typeof window.WidgetConfigEditor === 'function') {
				const editor = new window.WidgetConfigEditor({
					$container: $flatHost,
					dataProviders: this.dataProviders,
					datasetMode: true,
					datasets: this.datasets,
					currentDatasetKey: dataset.datasetKey,
					filterOptionsUrl: this.urls.filterOptions
				});

				this.tableEditor = editor;
				editor.setDataProvider(datasetProviderAdapter);
				editor.setDataProviders(this.dataProviders);

				const supportedFilters = datasetFields.map(f => f.key);
				const activeSchemaFields = this.renderMode === 'flat'
					? [
						...datasetFields,
						...this.flatMetricColumns
							.filter(m => m.key && !datasetFields.some(df => df.key.toLowerCase() === m.key.toLowerCase()))
							.map(m => ({
								key: m.key,
								label: m.label || m.key,
								type: m.formatString === 'Text' ? 'string' : 'number'
							}))
					]
					: datasetFields;

				const finalConfig = await editor.render('Table', config || {}, {
					dataProvider: datasetProviderAdapter,
					dataProviders: this.dataProviders,
					supportedFilters: supportedFilters,
					inspectDataSource: false,
					schemaFields: activeSchemaFields,
					isMatrixMode: this.renderMode === 'matrix',
					allowExportDataSource: false,
					datasetMode: true,
					datasets: this.datasets,
					currentDatasetKey: dataset.datasetKey,
					filterOptionsUrl: this.urls.filterOptions
				});

				if (
					renderVersion !== this.configurationRenderVersion ||
					editor !== this.tableEditor
				) {
					return;
				}

				const inspectedFields = typeof editor.getAvailableFields === 'function'
					? editor.getAvailableFields(finalConfig?.data?.itemsPath)
					: [];

				const savedMetricKeys = new Set(
					(this.flatMetricColumns || []).map(m => String(m.key || '').toLowerCase())
				);
				const cleanInspected = inspectedFields.filter(
					f => !savedMetricKeys.has(String(f.key || '').toLowerCase())
				);

				this.availableFields = cleanInspected.length > 0 ? cleanInspected : datasetFields;
			} else {
				this.availableFields = datasetFields;
			}

			this.renderFlatGroupingEditor();
			this.renderMatrixEditor();
			this.renderDrillThroughEditor();
			this.toggleRenderModePanels();
			this.syncTableConfigurationJson();
			this.renderReportConfigurations(false);
		}

		normalizeMatrixConfig(matrix) {
			if (!matrix || typeof matrix !== 'object') {
				return this.getDefaultMatrixConfig();
			}

			return {
				rowGroups: Array.isArray(matrix.rowGroups)
					? matrix.rowGroups.map(rg => ({
						field: String(rg?.field || ''),
						label: String(rg?.label || ''),
						dateGrain: String(rg?.dateGrain || ''),
						sortByField: String(rg?.sortByField || ''),
						sortDirection: String(rg?.sortDirection || 'asc').toLowerCase() === 'desc' ? 'desc' : 'asc'
					}))
					: [],
				columnGroups: Array.isArray(matrix.columnGroups)
					? matrix.columnGroups.slice(0, 2).map(cg => ({
						field: String(cg?.field || ''),
						label: String(cg?.label || ''),
						dateGrain: String(cg?.dateGrain || ''),
						sortByField: String(cg?.sortByField || ''),
						sortDirection: String(cg?.sortDirection || 'asc').toLowerCase() === 'desc' ? 'desc' : 'asc',
						expectedValues: Array.isArray(cg?.expectedValues)
							? cg.expectedValues.map(ev => ({
								value: String(ev?.value || ''),
								label: String(ev?.label || ev?.value || '')
							}))
							: []
					}))
					: [],
				metrics: Array.isArray(matrix.metrics) && matrix.metrics.length
					? matrix.metrics.map(m => ({
						key: String(m?.key || this.createConfigKey('metric')),
						field: String(m?.field || ''),
						label: String(m?.label || 'Total'),
						function: String(m?.function || 'Sum'),
						format: String(m?.format || 'N0'),
						formula: String(m?.formula || ''),
						showValueAs: String(m?.showValueAs || 'None'),
						conditionalFormats: this.normalizeConditionalFormats(m?.conditionalFormats)
					}))
					: [{
						key: this.createConfigKey('metric'),
						field: 'RecordCount',
						label: 'Total',
						function: 'Sum',
						format: 'N0',
						formula: '',
						showValueAs: 'None',
						conditionalFormats: []
					}],
				showRowSubTotals: matrix.showRowSubTotals !== false,
				showColumnSubTotals: matrix.showColumnSubTotals !== false,
				columnSubTotalLabel: String(matrix.columnSubTotalLabel || 'Total'),
				showRowGrandTotal: matrix.showRowGrandTotal !== false,
				showColumnGrandTotal: matrix.showColumnGrandTotal !== false
			};
		}

		formatExpectedValuesInput(expectedValues) {
			if (!Array.isArray(expectedValues) || !expectedValues.length) return '';
			return expectedValues
				.map(ev => ev.label && ev.label !== ev.value ? `${ev.value}=${ev.label}` : ev.value)
				.join(', ');
		}

		parseExpectedValuesInput(rawString) {
			const str = String(rawString || '').trim();
			if (!str) return null;

			const result = str.split(',')
				.map(part => part.trim())
				.filter(Boolean)
				.map(token => {
					const eqIndex = token.indexOf('=');
					if (eqIndex > 0) {
						const value = token.slice(0, eqIndex).trim();
						const label = token.slice(eqIndex + 1).trim() || value;
						return { value, label };
					}
					return { value: token, label: token };
				});

			return result.length ? result : null;
		}

		renderDateGrainSelectHtml(selectClass, currentGrain) {
			const g = String(currentGrain || 'None');
			return `
                <select class="form-select form-select-sm ${selectClass}">
                    <option value="None" ${g === 'None' || !g ? 'selected' : ''}>Exact Date</option>
                    <option value="Day" ${g === 'Day' ? 'selected' : ''}>Day</option>
                    <option value="Month" ${g === 'Month' ? 'selected' : ''}>Month</option>
                    <option value="Quarter" ${g === 'Quarter' ? 'selected' : ''}>Quarter</option>
                    <option value="Year" ${g === 'Year' ? 'selected' : ''}>Year</option>
                </select>`;
		}

		renderMatrixEditor() {
			const $host = $('#reportMatrixConfigContainer');
			if (!$host.length) return;

			const allFields = this.availableFields || [];
			const dimFields = this.getDimensionFields();
			const metricFields = this.getMetricFields();

			const buildOptionsFrom = (list, selectedField, includeEmpty = 'Select field') => {
				const exists = list.some(f => f.key === selectedField);
				const missingOpt = selectedField && !exists
					? `<option value="${this.escapeHtml(selectedField)}" selected>${this.escapeHtml(selectedField)} (invalid role)</option>`
					: '';
				return `<option value="">${this.escapeHtml(includeEmpty)}</option>${missingOpt}` +
					list.map(f => `<option value="${this.escapeHtml(f.key)}" ${f.key === selectedField ? 'selected' : ''}>${this.escapeHtml(f.label)} (${this.escapeHtml(f.key)})</option>`).join('');
			};

			const rowsHtml = this.matrixConfiguration.rowGroups.map((rg, index) => {
				const isDate = this.isDateField(rg.field);
				return `
                <div class="border rounded bg-white p-2 mb-2" data-matrix-row-index="${index}">
                    <div class="row g-2 align-items-end">
                        <div class="col-md-3">
                            <label class="form-label small mb-1">Row Field (Y-Axis)</label>
                            <select class="form-select form-select-sm matrix-row-field">${buildOptionsFrom(dimFields, rg.field)}</select>
                        </div>
                        <div class="${isDate ? 'col-md-2' : 'col-md-3'}">
                            <label class="form-label small mb-1">Header Label</label>
                            <input type="text" class="form-control form-control-sm matrix-row-label matrix-auto-label" value="${this.escapeHtml(rg.label)}" placeholder="e.g. Class">
                        </div>
                        ${isDate ? `
                        <div class="col-md-2">
                            <label class="form-label small mb-1">Date Bucket</label>
                            ${this.renderDateGrainSelectHtml('matrix-row-grain', rg.dateGrain)}
                        </div>` : ''}
                        <div class="${isDate ? 'col-md-2' : 'col-md-3'}">
                            <label class="form-label small mb-1">Sort By Field</label>
                            <select class="form-select form-select-sm matrix-row-sort-field">${buildOptionsFrom(allFields, rg.sortByField, 'Same as Row')}</select>
                        </div>
                        <div class="col-md-2">
                            <label class="form-label small mb-1">Order</label>
                            <select class="form-select form-select-sm matrix-row-sort-dir">
                                <option value="asc" ${rg.sortDirection === 'asc' ? 'selected' : ''}>Ascending</option>
                                <option value="desc" ${rg.sortDirection === 'desc' ? 'selected' : ''}>Descending</option>
                            </select>
                        </div>
                        <div class="col-md-1 text-end">
                            <button type="button" class="btn btn-sm btn-outline-danger btn-remove-matrix-row-group" title="Remove">
                                <i class="fas fa-trash"></i>
                            </button>
                        </div>
                    </div>
                </div>`;
			}).join('');

			const colsHtml = this.matrixConfiguration.columnGroups.map((cg, index) => {
				const isDate = this.isDateField(cg.field);
				return `
                <div class="border rounded bg-white p-2 mb-2" data-matrix-col-index="${index}">
                    <div class="d-flex justify-content-between align-items-center mb-1">
                        <span class="badge bg-secondary">Tier ${index + 1} (${index === 0 ? 'Primary Column Category' : 'Sub-Category Breakdown'})</span>
                        <button type="button" class="btn btn-sm btn-outline-danger py-0 px-2 btn-remove-matrix-col-group">Remove</button>
                    </div>
                    <div class="row g-2">
                        <div class="col-md-3">
                            <label class="form-label small mb-1">Pivot Field (X-Axis)</label>
                            <select class="form-select form-select-sm matrix-col-field">${buildOptionsFrom(dimFields, cg.field)}</select>
                        </div>
                        <div class="col-md-2">
                            <label class="form-label small mb-1">Label</label>
                            <input type="text" class="form-control form-control-sm matrix-col-label matrix-auto-label" value="${this.escapeHtml(cg.label)}" placeholder="e.g. Subject">
                        </div>
                        ${isDate ? `
                        <div class="col-md-2">
                            <label class="form-label small mb-1">Date Bucket</label>
                            ${this.renderDateGrainSelectHtml('matrix-col-grain', cg.dateGrain)}
                        </div>` : ''}
                        <div class="${isDate ? 'col-md-2' : 'col-md-3'}">
                            <label class="form-label small mb-1">Sort By Field</label>
                            <select class="form-select form-select-sm matrix-col-sort-field">${buildOptionsFrom(allFields, cg.sortByField, 'Same as Pivot')}</select>
                        </div>
                        <div class="col-md-1">
                            <label class="form-label small mb-1">Order</label>
                            <select class="form-select form-select-sm matrix-col-sort-dir">
                                <option value="asc" ${cg.sortDirection === 'asc' ? 'selected' : ''}>Asc</option>
                                <option value="desc" ${cg.sortDirection === 'desc' ? 'selected' : ''}>Desc</option>
                            </select>
                        </div>
                        <div class="${isDate ? 'col-md-2' : 'col-md-3'}">
                            <label class="form-label small mb-1">Expected Values</label>
                            <input type="text" class="form-control form-control-sm matrix-col-expected"
                                   value="${this.escapeHtml(this.formatExpectedValuesInput(cg.expectedValues))}"
                                   placeholder="Optional: Val=Alias">
                        </div>
                    </div>
                </div>`;
			}).join('');

			const functions = ['Sum', 'Count', 'Average', 'Min', 'Max', 'DistinctCount', 'Formula'];
			const fieldOptionsHtmlCache = (metricFields.length ? metricFields : allFields)
				.map(f => `<option value="${this.escapeHtml(f.key)}">${this.escapeHtml(f.label)} (${this.escapeHtml(f.key)})</option>`)
				.join('');

			const metricsHtml = this.matrixConfiguration.metrics.map((m, index) => {
				const otherMetricChips = this.getDatasetFormulaChips()
					.map(df => `<button type="button" class="btn btn-sm btn-outline-primary py-0 px-2 js-insert-report-token" data-token="[${this.escapeHtml(df.key)}]">[${this.escapeHtml(df.key)}]</button>`)
					.join(' ');

				const fieldOptionsHtml = (metricFields.length ? metricFields : allFields)
					.map(f => `<option value="${this.escapeHtml(f.key)}" ${f.key === m.field ? 'selected' : ''}>${this.escapeHtml(f.label)} (${this.escapeHtml(f.key)})</option>`)
					.join('');

				const showValueAsOptionsHtml = `
                    <option value="None" ${m.showValueAs === 'None' || !m.showValueAs ? 'selected' : ''}>Normal Value</option>
                    <option value="PercentOfColumnTotal" ${m.showValueAs === 'PercentOfColumnTotal' ? 'selected' : ''}>% of Column Total</option>
                    <option value="PercentOfRowTotal" ${m.showValueAs === 'PercentOfRowTotal' ? 'selected' : ''}>% of Row Total</option>
                    <option value="PercentOfGrandTotal" ${m.showValueAs === 'PercentOfGrandTotal' ? 'selected' : ''}>% of Grand Total</option>
                    <option value="RunningTotal" ${m.showValueAs === 'RunningTotal' ? 'selected' : ''}>Running Total</option>
                `;

				return this.renderUnifiedMetricRowHtml({
					rowAttr: `data-matrix-metric-index="${index}"`,
					keyValue: m.key,
					keyClass: 'matrix-metric-key',
					fnValue: m.function,
					allowedFunctions: functions,
					fieldValue: m.field,
					fieldOptionsHtml,
					formulaValue: m.formula,
					formulaPlaceholder: 'e.g. ([metric_1] / NULLIF([metric_2], 0)) * 100',
					availableChips: otherMetricChips,
					labelValue: m.label,
					labelPlaceholder: 'e.g. Total',
					formatValue: m.format,
					showValueAsOptionsHtml,
					showValueAsValue: m.showValueAs,
					conditionalFormats: m.conditionalFormats,
					addCfBtnClass: 'btn-add-matrix-cf',
					removeCfBtnClass: 'btn-remove-matrix-cf',
					removeRowBtnClass: 'btn-remove-matrix-metric',
					disableRemoveRow: this.matrixConfiguration.metrics.length <= 1
				});
			}).join('');

			const mCfg = this.matrixConfiguration;

			$host.html(`
                <div class="card border-primary shadow-sm">
                    <div class="card-header bg-primary bg-opacity-10 py-2 d-flex justify-content-between align-items-center">
                        <strong class="text-primary small"><i class="fas fa-border-all me-1"></i> Cross-Tab Matrix Configuration</strong>
                        <span class="badge bg-primary">${allFields.length} Fields Discovered</span>
                    </div>
                    <div class="card-body bg-light">
                        <div class="mb-3">
                            <div class="d-flex justify-content-between align-items-center mb-2">
                                <label class="form-label fw-semibold small mb-0">1. Row Groupings (Y-Axis)</label>
                                <button type="button" class="btn btn-sm btn-outline-primary py-0 btn-add-matrix-row-group">+ Add Row Dimension</button>
                            </div>
                            ${rowsHtml || '<div class="text-muted small fst-italic mb-2">No row dimensions added yet. Click "+ Add Row Dimension" (e.g. ClassName).</div>'}
                        </div>

                        <div class="mb-3">
                            <div class="d-flex justify-content-between align-items-center mb-2">
                                <label class="form-label fw-semibold small mb-0">2. Column Pivot Hierarchy (X-Axis)</label>
                                <button type="button" class="btn btn-sm btn-outline-primary py-0 btn-add-matrix-col-group" ${mCfg.columnGroups.length >= 2 ? 'disabled' : ''}>+ Add Column Pivot Tier</button>
                            </div>
                            ${colsHtml || '<div class="text-muted small fst-italic mb-2">No column pivots added yet. Add Tier 1 (e.g. SocialCategoryName) and optional Tier 2 (e.g. GenderName).</div>'}
                        </div>

                        <div class="mb-3">
                            <div class="d-flex justify-content-between align-items-center mb-2">
                                <label class="form-label fw-semibold small mb-0">3. Intersecting Cell Metrics &amp; KPIs</label>
                                <button type="button" class="btn btn-sm btn-outline-primary py-0 btn-add-matrix-metric">+ Add Metric</button>
                            </div>
                            ${metricsHtml}
                        </div>

                        <div class="border-top pt-2 d-flex flex-wrap align-items-center gap-4">
                            <div class="d-flex align-items-center gap-2">
                                <div class="form-check mb-0">
                                    <input class="form-check-input matrix-opt-col-subtotals" type="checkbox" id="chkMatrixColSub" ${mCfg.showColumnSubTotals ? 'checked' : ''}>
                                    <label class="form-check-label small" for="chkMatrixColSub">Show Category Sub-Total Columns</label>
                                </div>
                                <input type="text"
                                       class="form-control form-control-sm matrix-opt-col-subtotal-label"
                                       style="width: 95px;"
                                       value="${this.escapeHtml(mCfg.columnSubTotalLabel || 'Total')}"
                                       placeholder="Total / T"
                                       title="Header label for each category sub-total column"
                                       ${mCfg.showColumnSubTotals ? '' : 'disabled'}>
                            </div>
                            <div class="form-check mb-0">
                                <input class="form-check-input matrix-opt-row-grand" type="checkbox" id="chkMatrixRowGrand" ${mCfg.showRowGrandTotal ? 'checked' : ''}>
                                <label class="form-check-label small" for="chkMatrixRowGrand">Show Far-Right Row Grand Totals</label>
                            </div>
                            <div class="form-check mb-0">
                                <input class="form-check-input matrix-opt-col-grand" type="checkbox" id="chkMatrixColGrand" ${mCfg.showColumnGrandTotal ? 'checked' : ''}>
                                <label class="form-check-label small" for="chkMatrixColGrand">Show Bottom Summary Footer Row</label>
                            </div>
                        </div>
                    </div>
                </div>
            `);
		}

		collectMatrixConfig() {
			const $host = $('#reportMatrixConfigContainer');
			if (!$host.length || !$host.children().length) return;

			const rowGroups = [];
			$host.find('[data-matrix-row-index]').each((_, el) => {
				const $el = $(el);
				const field = String($el.find('.matrix-row-field').val() || '').trim();
				const label = String($el.find('.matrix-row-label').val() || '').trim() || field;
				const grainVal = String($el.find('.matrix-row-grain').val() || '').trim();
				const dateGrain = (grainVal && grainVal !== 'None') ? grainVal : null;
				const sortByField = String($el.find('.matrix-row-sort-field').val() || '').trim() || null;
				const sortDirection = String($el.find('.matrix-row-sort-dir').val() || 'asc').toLowerCase();
				rowGroups.push({ field, label, dateGrain, sortByField, sortDirection });
			});

			const columnGroups = [];
			$host.find('[data-matrix-col-index]').each((_, el) => {
				const $el = $(el);
				const field = String($el.find('.matrix-col-field').val() || '').trim();
				const label = String($el.find('.matrix-col-label').val() || '').trim() || field;
				const grainVal = String($el.find('.matrix-col-grain').val() || '').trim();
				const dateGrain = (grainVal && grainVal !== 'None') ? grainVal : null;
				const sortByField = String($el.find('.matrix-col-sort-field').val() || '').trim() || null;
				const sortDirection = String($el.find('.matrix-col-sort-dir').val() || 'asc').toLowerCase();
				const expectedRaw = $el.find('.matrix-col-expected').val();
				const expectedValues = this.parseExpectedValuesInput(expectedRaw);
				const groupObj = { field, label, dateGrain, sortByField, sortDirection };
				if (expectedValues) {
					groupObj.expectedValues = expectedValues;
				}
				columnGroups.push(groupObj);
			});

			const metrics = [];
			$host.find('[data-matrix-metric-index]').each((_, el) => {
				const $el = $(el);
				const key = String($el.find('.matrix-metric-key').val() || this.createConfigKey('metric')).trim().replace(/[^a-zA-Z0-9_]/g, '');
				const fn = String($el.find('.metric-fn-select').val() || 'Sum').trim();
				const isFormula = fn.toLowerCase() === 'formula';
				const field = isFormula ? '' : String($el.find('.metric-field-select').val() || '').trim();
				const formula = isFormula ? String($el.find('.metric-formula-input').val() || '').trim() : '';
				const label = String($el.find('.metric-label-input').val() || 'Total').trim();
				const format = String($el.find('.metric-format-select').val() || 'N0').trim();
				const showValueAs = String($el.find('.metric-showas-select').val() || 'None').trim();

				const conditionalFormats = [];
				$el.find('.cf-rule-row').each((__, cfEl) => {
					const $cf = $(cfEl);
					const op = String($cf.find('.cf-op').val() || 'Gte');
					const isStr = this.isStringThresholdOp(op);
					const rawVal = String($cf.find('.cf-val').val() ?? '');
					const val = isStr ? rawVal.trim() : Number(rawVal || 0);
					const valToRaw = String($cf.find('.cf-val-to').val() || '').trim();
					conditionalFormats.push({
						operator: op,
						value: val,
						valueTo: op === 'Between' && valToRaw !== '' ? Number(valToRaw) : null,
						badgeClass: String($cf.find('.cf-badge').val() || 'bg-success')
					});
				});

				metrics.push({
					key,
					field,
					label,
					function: fn,
					format,
					formula: formula || null,
					showValueAs,
					conditionalFormats
				});
			});

			const showColSub = $host.find('.matrix-opt-col-subtotals').is(':checked');
			$host.find('.matrix-opt-col-subtotal-label').prop('disabled', !showColSub);
			const colSubLabel = String($host.find('.matrix-opt-col-subtotal-label').val() || '').trim() || 'Total';

			this.matrixConfiguration = {
				rowGroups,
				columnGroups,
				metrics,
				showRowSubTotals: true,
				showColumnSubTotals: showColSub,
				columnSubTotalLabel: colSubLabel,
				showRowGrandTotal: $host.find('.matrix-opt-row-grand').is(':checked'),
				showColumnGrandTotal: $host.find('.matrix-opt-col-grand').is(':checked')
			};

			this.syncTableConfigurationJson();
		}

		buildCombinedTableConfiguration() {
			const baseConfig = this.tableEditor && typeof this.tableEditor.serialize === 'function'
				? (this.tableEditor.serialize() || {})
				: (this.readJsonConfig('TableConfiguration') || {});

			this.collectMatrixConfig();
			const drillThroughConfiguration = this.collectDrillThroughConfiguration();

			if (this.renderMode === 'matrix') {
				return {
					...baseConfig,
					pageSize: Number(baseConfig.pageSize || 10),
					showPagination: baseConfig.showPagination !== false,
					showSearch: baseConfig.showSearch !== false,
					enableDrillThrough: drillThroughConfiguration.enabled,
					drillThroughConfiguration,
					renderMode: 'matrix',
					groupBy: [],
					groupByDateGrains: null,
					metricColumns: [],
					matrix: this.matrixConfiguration
				};
			}

			const hasCustomPaths = baseConfig.data && baseConfig.data.itemsPath;
			return {
				...baseConfig,
				data: hasCustomPaths ? baseConfig.data : {
					itemsPath: 'data.items',
					totalPath: 'data.totalCount',
					pagePath: 'data.page',
					pageSizePath: 'data.pageSize'
				},
				renderMode: 'flat',
				enableDrillThrough: drillThroughConfiguration.enabled,
				drillThroughConfiguration,
				groupBy: this.isCurrentSelectionRegisteredDataset() ? [...this.flatGroupBy] : [],
				groupByDateGrains: this.isCurrentSelectionRegisteredDataset() && Object.keys(this.flatGroupByDateGrains).length
					? { ...this.flatGroupByDateGrains }
					: null,
				metricColumns: this.isCurrentSelectionRegisteredDataset() ? [...this.flatMetricColumns] : [],
				matrix: null
			};
		}

		syncTableConfigurationJson() {
			const editorSerialized = this.tableEditor && typeof this.tableEditor.serialize === 'function'
				? (this.tableEditor.serialize() || {})
				: (this.readJsonConfig('TableConfiguration') || {});

			const drillThroughConfiguration = this.collectDrillThroughConfiguration();
			const updated = {
				...editorSerialized,
				renderMode: this.renderMode,
				enableDrillThrough: drillThroughConfiguration.enabled,
				drillThroughConfiguration,
				groupBy: this.renderMode === 'flat' && this.isCurrentSelectionRegisteredDataset() ? [...this.flatGroupBy] : [],
				groupByDateGrains: this.renderMode === 'flat' && this.isCurrentSelectionRegisteredDataset() && Object.keys(this.flatGroupByDateGrains).length
					? { ...this.flatGroupByDateGrains }
					: null,
				metricColumns: this.renderMode === 'flat' && this.isCurrentSelectionRegisteredDataset() ? [...this.flatMetricColumns] : [],
				matrix: this.renderMode === 'matrix' ? this.matrixConfiguration : null
			};
			this.writeJsonConfig('TableConfiguration', updated);
		}

		normalizeAggregationConfig(config) {
			return {
				aggregations: Array.isArray(config?.aggregations)
					? config.aggregations.map(item => ({
						key: String(item?.key || this.createConfigKey('aggregation')),
						field: item?.field == null ? '' : String(item.field),
						function: String(item?.function || 'Count'),
						label: item?.label == null ? '' : String(item.label),
						formula: item?.formula == null ? '' : String(item.formula),
						formatString: item?.formatString == null ? '' : String(item.formatString),
						conditionalFormats: this.normalizeConditionalFormats(item?.conditionalFormats),
						groupBy: Array.isArray(item?.groupBy)
							? item.groupBy.map(String)
							: [],
						sortDirection: String(item?.sortDirection || 'desc').toLowerCase(),
						top: item?.top == null || item.top === ''
							? null
							: Number(item.top)
					})) : []
			};
		}

		normalizeSummaryConfig(config) {
			return {
				cards: Array.isArray(config?.cards)
					? config.cards.map(item => ({
						key: String(item?.key || this.createConfigKey('summary')),
						title: String(item?.title || ''),
						subtitle: String(item?.subtitle || ''),
						aggregationKey: String(item?.aggregationKey || ''),
						visualizationType: String(item?.visualizationType || item?.widgetType || 'Metric'),
						format: String(item?.format || 'number'),
						prefix: String(item?.prefix || ''),
						suffix: String(item?.suffix || ''),
						decimalPlaces: Number.isInteger(Number(item?.decimalPlaces))
							? Math.min(6, Math.max(0, Number(item.decimalPlaces)))
							: 0,
						conditionalFormats: this.normalizeConditionalFormats(item?.conditionalFormats)
					})) : []
			};
		}

		createConfigKey(prefix) {
			return `${prefix}_${Date.now().toString(36)}_${Math.random().toString(36).slice(2, 7)}`;
		}

		escapeHtml(value) {
			return String(value ?? '').replace(/[&<>"']/g, char => ({
				'&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;'
			}[char]));
		}

		renderReportConfigurations(refreshFields = false) {
			if (refreshFields && this.tableEditor && typeof this.tableEditor.getAvailableFields === 'function') {
				const tableConfig = this.readJsonConfig('TableConfiguration');
				const inspected = this.tableEditor.getAvailableFields(tableConfig?.data?.itemsPath);
				if (inspected && inspected.length > 0) {
					this.availableFields = inspected;
				}
			}
			this.renderFlatGroupingEditor();
			this.renderMatrixEditor();
			this.renderDrillThroughEditor();
			this.renderSummaryCardsEditor();
		}

		// =====================================================================
		// UNIFIED KPI & SUMMARY CARDS BUILDER (Merges Aggregation + Summary Card)
		// =====================================================================
		renderSummaryCardsEditor() {
			const $host = $('#reportSummaryCardsContainer');
			if (!$host.length) return;

			const fields = this.availableFields || [];
			const dimensionFields = this.getDimensionFields();
			const allCards = this.unifiedSummaryCards || [];

			const scalarViz = ['Metric', 'Gauge'];
			const groupedViz = ['BarChart', 'PieChart', 'DonutChart', 'LineChart', 'ProgressList', 'List'];
			const allViz = [...scalarViz, ...groupedViz];

			const html = allCards.map((card, index) => {
				const isFormula = String(card.function || '').toLowerCase() === 'formula';
				const type = fields.find(field => field.key === card.field)?.type || 'unknown';
				const allowedFns = ['Count', 'DistinctCount', 'Formula'];
				if (['number', 'integer', 'decimal', 'float'].includes(type)) allowedFns.splice(2, 0, 'Sum', 'Average', 'Min', 'Max');
				else if (type === 'date') allowedFns.splice(2, 0, 'Min', 'Max');

				const fieldOptionsHtml = fields.map(field =>
					`<option value="${this.escapeHtml(field.key)}" ${field.key === card.field ? 'selected' : ''}>${this.escapeHtml(field.label)} (${this.escapeHtml(field.type)})</option>`
				).join('');

				const groupBy = Array.isArray(card.groupBy) ? card.groupBy : [];
				const groupingEnabled = groupBy.length > 0;
				const groupOptionsHtml = dimensionFields.map(field =>
					`<option value="${this.escapeHtml(field.key)}" ${groupBy.includes(field.key) ? 'selected' : ''}>${this.escapeHtml(field.label)}</option>`
				).join('');

				const scalarChips = this.getDatasetFormulaChips()
					.map(df => `<button type="button" class="btn btn-sm btn-outline-primary py-0 px-2 js-insert-report-token" data-token="[${this.escapeHtml(df.key)}]">[${this.escapeHtml(df.key)}]</button>`)
					.join(' ');

				const metricCoreHtml = this.renderUnifiedMetricRowHtml({
					rowAttr: `data-inner-metric="${index}"`,
					keyValue: card.aggKey,
					keyClass: 'card-agg-key',
					fnValue: card.function,
					allowedFunctions: allowedFns,
					fieldValue: card.field,
					fieldOptionsHtml,
					formulaValue: card.formula,
					formulaPlaceholder: 'e.g. ([kpi_1] / NULLIF([kpi_2], 0)) * 100',
					availableChips: scalarChips,
					labelValue: card.title,
					labelPlaceholder: 'e.g. Approval Rate',
					labelClass: 'card-title-input',
					formatValue: card.formatString,
					conditionalFormats: card.conditionalFormats,
					addCfBtnClass: 'btn-add-card-cf',
					removeCfBtnClass: 'btn-remove-card-cf',
					removeRowBtnClass: 'btn-remove-unified-card',
					disableRemoveRow: false
				});

				const sortDirection = ['asc', 'desc'].includes(String(card.sortDirection).toLowerCase())
					? String(card.sortDirection).toLowerCase()
					: 'desc';
				const topValue = card.top == null ? '' : this.escapeHtml(card.top);

				const breakdownHtml = isFormula ? '' : `
                    <div class="row g-2 mt-2 pt-2 border-top align-items-end">
                        <div class="col-md-5">
                            <label class="form-label small mb-1">Breakdown Group By (Optional — turns card into Chart/List)</label>
                            <select multiple class="form-select form-select-sm card-groupby-select" size="${Math.min(Math.max(dimensionFields.length, 2), 4)}">
                                ${groupOptionsHtml}
                            </select>
                        </div>
                        <div class="col-md-3">
                            <label class="form-label small mb-1">Visualization Type</label>
                            <select class="form-select form-select-sm card-viz-select">
                                ${allViz.map(v => `<option value="${v}" ${String(card.visualizationType || 'Metric').toLowerCase() === v.toLowerCase() ? 'selected' : ''}>${v.replace('Chart', ' Chart')}</option>`).join('')}
                            </select>
                        </div>
                        <div class="col-md-2">
                            <label class="form-label small mb-1">Sort Order</label>
                            <select class="form-select form-select-sm card-sort-dir" ${groupingEnabled ? '' : 'disabled'}>
                                <option value="desc" ${sortDirection === 'desc' ? 'selected' : ''}>Descending</option>
                                <option value="asc" ${sortDirection === 'asc' ? 'selected' : ''}>Ascending</option>
                            </select>
                        </div>
                        <div class="col-md-2">
                            <label class="form-label small mb-1">Top N</label>
                            <input type="number" min="1" step="1" class="form-control form-control-sm card-top-input" value="${topValue}" placeholder="All" ${groupingEnabled ? '' : 'disabled'}>
                        </div>
                    </div>
                `;

				const formulaVizHtml = !isFormula ? '' : `
                    <div class="row g-2 mt-2 pt-2 border-top align-items-end">
                        <div class="col-md-4">
                            <label class="form-label small mb-1">Visualization Type</label>
                            <select class="form-select form-select-sm card-viz-select">
                                ${scalarViz.map(v => `<option value="${v}" ${String(card.visualizationType || 'Metric').toLowerCase() === v.toLowerCase() ? 'selected' : ''}>${v}</option>`).join('')}
                            </select>
                        </div>
                        <div class="col-md-8">
                            <span class="text-muted small">KPI formulas evaluate across the scalar summary cards above.</span>
                        </div>
                    </div>
                `;

				return `
                    <div class="border rounded bg-light p-3 mb-3" data-card-index="${index}">
                        <div class="d-flex justify-content-between align-items-center mb-2">
                            <strong class="small text-uppercase text-primary">Summary Card ${index + 1}</strong>
                            <span class="badge bg-secondary">${groupingEnabled && !isFormula ? 'Grouped Chart / List' : 'Scalar KPI Card'}</span>
                        </div>
                        ${metricCoreHtml}
                        ${breakdownHtml}
                        ${formulaVizHtml}
                    </div>
                `;
			}).join('');

			const emptyState = html
				? ''
				: '<div class="text-muted small mb-2">No KPI or summary cards configured. Click <strong>+ Add KPI / Summary Card</strong> to display top-level totals, ratios, or charts above the report.</div>';

			$host.html(`${fields.length ? '' : '<div class="alert alert-warning py-2 small">Select a dataset first to configure summary cards.</div>'}${emptyState}${html}<button type="button" class="btn btn-sm btn-outline-primary btn-add-unified-card" ${fields.length ? '' : 'disabled'}>+ Add KPI / Summary Card</button>`);
			this.syncSplitSummaryConfigs();
		}

		collectUnifiedSummaryCards() {
			const $host = $('#reportSummaryCardsContainer');
			if (!$host.length || !$host.find('[data-card-index]').length && this.unifiedSummaryCards.length === 0) {
				this.syncSplitSummaryConfigs();
				return;
			}

			const existing = this.unifiedSummaryCards || [];
			const collected = [];

			$host.find('[data-card-index]').each((_, el) => {
				const $card = $(el);
				const idx = Number($card.attr('data-card-index'));
				const prev = existing[idx] || {};

				const aggKey = String($card.find('.card-agg-key').val() || prev.aggKey || this.createConfigKey('kpi')).trim().replace(/[^a-zA-Z0-9_]/g, '');
				const fn = String($card.find('.metric-fn-select').val() || 'Count').trim();
				const isFormula = fn.toLowerCase() === 'formula';
				const field = isFormula ? '' : String($card.find('.metric-field-select').val() || '').trim();
				const formula = isFormula ? String($card.find('.metric-formula-input').val() || '').trim() : '';
				const title = String($card.find('.card-title-input').val() || '').trim();
				const formatString = String($card.find('.metric-format-select').val() || 'N0').trim();
				const visualizationType = String($card.find('.card-viz-select').val() || 'Metric').trim();

				const conditionalFormats = [];
				$card.find('.cf-rule-row').each((__, cfEl) => {
					const $cf = $(cfEl);
					const op = String($cf.find('.cf-op').val() || 'Gte');
					const isStr = this.isStringThresholdOp(op);
					const rawVal = String($cf.find('.cf-val').val() ?? '');
					const val = isStr ? rawVal.trim() : Number(rawVal || 0);
					const valToRaw = String($cf.find('.cf-val-to').val() || '').trim();
					conditionalFormats.push({
						operator: op,
						value: val,
						valueTo: op === 'Between' && valToRaw !== '' ? Number(valToRaw) : null,
						badgeClass: String($cf.find('.cf-badge').val() || 'bg-success')
					});
				});

				const groupBy = isFormula ? [] : ($card.find('.card-groupby-select').val() || []).map(String);
				const sortDirection = String($card.find('.card-sort-dir').val() || 'desc').toLowerCase();
				const topRaw = String($card.find('.card-top-input').val() || '').trim();

				collected.push({
					cardKey: prev.cardKey || this.createConfigKey('summary'),
					aggKey,
					title,
					subtitle: prev.subtitle || '',
					visualizationType,
					field,
					function: fn,
					formula,
					formatString,
					conditionalFormats,
					groupBy,
					sortDirection,
					top: topRaw !== '' ? Number(topRaw) : null
				});
			});

			this.unifiedSummaryCards = collected;
			this.syncSplitSummaryConfigs();
		}

		syncSplitSummaryConfigs() {
			const aggregations = [];
			const cards = [];

			(this.unifiedSummaryCards || []).forEach(c => {
				const isFormula = String(c.function || '').toLowerCase() === 'formula';
				const aggItem = {
					key: c.aggKey,
					field: isFormula ? '' : c.field,
					function: c.function,
					label: c.title || c.aggKey,
					formula: isFormula ? (c.formula || null) : null,
					formatString: c.formatString || 'N0',
					conditionalFormats: c.conditionalFormats || []
				};

				if (!isFormula && Array.isArray(c.groupBy) && c.groupBy.length > 0) {
					aggItem.groupBy = [...c.groupBy];
					aggItem.sortDirection = c.sortDirection || 'desc';
					if (c.top != null) aggItem.top = c.top;
				}

				aggregations.push(aggItem);

				const isPct = c.formatString === 'P2';
				const isDec = c.formatString === 'N2' || isPct;

				cards.push({
					key: c.cardKey,
					title: c.title || c.aggKey,
					subtitle: c.subtitle || '',
					aggregationKey: c.aggKey,
					visualizationType: c.visualizationType || 'Metric',
					format: isPct ? 'percent' : 'number',
					prefix: '',
					suffix: isPct ? '%' : '',
					decimalPlaces: isDec ? 2 : 0,
					conditionalFormats: c.conditionalFormats || []
				});
			});

			this.aggregationConfiguration = { aggregations };
			this.summaryConfiguration = { cards };
			this.writeJsonConfig('AggregationConfiguration', this.aggregationConfiguration);
			this.writeJsonConfig('SummaryConfiguration', this.summaryConfiguration);
		}

		validateFlatGroupingConfiguration() {
			if (this.renderMode !== 'flat' || !this.isCurrentSelectionRegisteredDataset()) return true;

			if (this.flatGroupBy.length > 8) {
				this.showError('Grouped flat tables support up to 8 Group By dimensions.');
				return false;
			}

			const hasNonFormulaMetric = this.flatMetricColumns.some(
				m => String(m.function || '').toLowerCase() !== 'formula'
			);
			if (hasNonFormulaMetric && this.flatGroupBy.length === 0) {
				this.showError('Select at least one Group By dimension when using Sum, Count, Average, Min, or Max columns.');
				return false;
			}

			const seenKeys = new Set();
			for (const m of this.flatMetricColumns) {
				if (!m.key) {
					this.showError('Every Aggregated Metric Column must have a Key.');
					return false;
				}
				if (seenKeys.has(m.key.toLowerCase())) {
					this.showError(`Duplicate metric key '${m.key}'.`);
					return false;
				}
				seenKeys.add(m.key.toLowerCase());

				const isFormula = String(m.function || '').toLowerCase() === 'formula';
				if (isFormula && !m.formula) {
					this.showError(`Formula metric '${m.key}' requires a formula expression.`);
					return false;
				}
				if ((!isFormula && !m.function) || (!isFormula && !m.field && m.function !== 'Count')) {
					this.showError('Complete every Aggregated Metric Column field and function.');
					return false;
				}
			}

			return true;
		}

		validateMatrixConfiguration() {
			if (this.renderMode !== 'matrix') return true;

			this.collectMatrixConfig();
			const m = this.matrixConfiguration;
			const dimKeys = new Set(this.getDimensionFields().map(f => f.key.toLowerCase()));

			if (!m.rowGroups.length || m.rowGroups.some(rg => !rg.field)) {
				this.showError('Matrix reports require at least one Row Dimension field (Y-Axis).');
				return false;
			}
			if (m.rowGroups.some(rg => !dimKeys.has(rg.field.toLowerCase()))) {
				this.showError('Matrix Row Groupings must use Dimension or Date fields, not Metrics.');
				return false;
			}
			if (!m.columnGroups.length || m.columnGroups.some(cg => !cg.field)) {
				this.showError('Matrix reports require at least one Column Pivot field (X-Axis).');
				return false;
			}
			if (m.columnGroups.some(cg => !dimKeys.has(cg.field.toLowerCase()))) {
				this.showError('Matrix Column Pivots must use Dimension or Date fields, not Metrics.');
				return false;
			}

			const pivotFields = [
				...m.rowGroups.map(r => r.field.toLowerCase()),
				...m.columnGroups.map(c => c.field.toLowerCase())
			];
			if (new Set(pivotFields).size !== pivotFields.length) {
				this.showError('Row Groupings and Column Pivots cannot use the same field twice.');
				return false;
			}

			const distinctGroupFields = new Set([
				...pivotFields,
				...m.rowGroups.filter(r => r.sortByField).map(r => r.sortByField.toLowerCase()),
				...m.columnGroups.filter(c => c.sortByField).map(c => c.sortByField.toLowerCase())
			]);
			if (distinctGroupFields.size > 8) {
				this.showError('Matrix reports support a maximum of 8 combined Row, Sort-By, and Column pivot fields.');
				return false;
			}

			if (!m.metrics.length) {
				this.showError('Matrix reports require at least one Metric.');
				return false;
			}

			const seenMetricKeys = new Set();
			for (const met of m.metrics) {
				if (!met.key) {
					this.showError('Every Matrix Metric must have a Key.');
					return false;
				}
				if (seenMetricKeys.has(met.key.toLowerCase())) {
					this.showError(`Duplicate matrix metric key '${met.key}'.`);
					return false;
				}
				seenMetricKeys.add(met.key.toLowerCase());

				const isFormula = String(met.function || '').toLowerCase() === 'formula';
				if (isFormula && !met.formula) {
					this.showError(`Formula metric '${met.key}' requires a formula expression.`);
					return false;
				}
				if (!isFormula && !met.field && met.function !== 'Count') {
					this.showError('Matrix metrics require a Metric field (unless Function is Count or Formula).');
					return false;
				}
			}

			return true;
		}

		validateReportConfigurations() {
			if (!this.validateFlatGroupingConfiguration()) return false;
			if (!this.validateMatrixConfiguration()) return false;

			this.collectUnifiedSummaryCards();
			const aggregations = this.aggregationConfiguration.aggregations;
			const keys = aggregations.map(x => x.key);

			for (let i = 0; i < this.unifiedSummaryCards.length; i++) {
				const c = this.unifiedSummaryCards[i];
				if (!c.title) {
					this.showError(`Summary Card ${i + 1}: Display Label / Title is required.`);
					return false;
				}
				if (!c.aggKey) {
					this.showError(`Summary Card ${i + 1}: Key is required.`);
					return false;
				}
				const isFormula = String(c.function || '').toLowerCase() === 'formula';
				if (isFormula && !c.formula) {
					this.showError(`Summary Card '${c.title}': KPI Formula expression is required.`);
					return false;
				}
				if (!isFormula && !c.field && c.function !== 'Count') {
					this.showError(`Summary Card '${c.title}': Source Field is required.`);
					return false;
				}
			}

			if (new Set(keys.map(x => x.toLowerCase())).size !== keys.length) {
				this.showError('Summary card keys must be unique.');
				return false;
			}

			const aggregationByKey = new Map(aggregations.map(item => [item.key, item]));
			const collectionVisualizations = new Set([
				'ProgressList', 'List', 'BarChart', 'PieChart', 'DonutChart', 'LineChart'
			]);
			const scalarVisualizations = new Set(['Metric', 'Gauge']);

			for (const card of this.summaryConfiguration.cards) {
				const aggregation = aggregationByKey.get(card.aggregationKey);
				const visualization = String(card.visualizationType || 'Metric');
				const grouped = Array.isArray(aggregation?.groupBy) && aggregation.groupBy.length > 0;
				if (!scalarVisualizations.has(visualization) && !collectionVisualizations.has(visualization)) {
					this.showError(`Unsupported summary visualization '${visualization}'.`);
					return false;
				}
				if (scalarVisualizations.has(visualization) && grouped) {
					this.showError(`${visualization} cannot have a Breakdown Group By field.`);
					return false;
				}
				if (collectionVisualizations.has(visualization) && !grouped) {
					this.showError(`${visualization} requires a Breakdown Group By field.`);
					return false;
				}
			}

			return true;
		}

		getDatasetFormulaChips() {
			return (this.availableFields || []).map(f => ({
				key: f.key,
				label: f.label || this.humanizeFieldName(f.key),
				type: String(f.type || 'string').toLowerCase(),
				role: String(f.role || 'Dimension')
			}));
		}

		openReportFormulaModal($targetCard) {
			if (!$targetCard || !$targetCard.length) return;

			const modalEl = document.getElementById('reportFormulaModal');
			if (!modalEl) return;

			let scopeLabel = 'Custom Formula';
			if ($targetCard.is('[data-metric-index]')) scopeLabel = 'Flat Table Custom Column';
			else if ($targetCard.is('[data-matrix-metric-index]')) scopeLabel = 'Cross-Tab Matrix Metric';
			else if ($targetCard.is('[data-card-index]')) scopeLabel = 'KPI & Summary Card';

			const chips = this.getDatasetFormulaChips();
			this.activeFormulaContext = { $targetCard, chips };

			$('#rfModalTitle').text(`Visual Formula Builder — ${scopeLabel}`);
			$('#rfModalSubtitle').text('Build a formula using fields and calculated columns from the selected dataset');
			$('#rfValidationError').addClass('d-none').text('');

			const existingFormula = String($targetCard.find('.metric-formula-input').val() || '');
			$('#rfFormulaTextarea').val(existingFormula);

			const $chipsHost = $('#rfAvailableMetricChips').empty();
			if (!chips.length) {
				$chipsHost.html('<span class="text-muted small">Select a dataset first to browse available fields.</span>');
			} else {
				chips.forEach(ch => {
					const isMetric = ch.role.toLowerCase() === 'metric' || ['number', 'integer', 'decimal', 'float'].includes(ch.type);
					const btnClass = isMetric ? 'btn-outline-primary' : 'btn-outline-secondary';
					$chipsHost.append(`
						<button type="button"
								class="btn btn-sm ${btnClass} js-rf-insert-token"
								data-token="[${this.escapeHtml(ch.key)}]"
								title="${this.escapeHtml(ch.label)} (${this.escapeHtml(ch.type)})">
							[${this.escapeHtml(ch.key)}] <span class="text-muted small">(${this.escapeHtml(ch.label)})</span>
						</button>
					`);
				});
			}

			bootstrap.Modal.getOrCreateInstance(modalEl).show();

			window.setTimeout(() => {
				const backdrops = document.querySelectorAll('.modal-backdrop');
				if (backdrops.length > 1) {
					backdrops[backdrops.length - 1].style.zIndex = '1060';
				}
			}, 10);
		}

		applyReportFormulaFromModal() {
			const ctx = this.activeFormulaContext;
			if (!ctx || !ctx.$targetCard) return;

			const formula = String($('#rfFormulaTextarea').val() || '').trim();
			const $err = $('#rfValidationError').addClass('d-none').text('');
			const showErr = (msg) => $err.removeClass('d-none').text(msg);

			if (!formula) return showErr('Formula expression is required.');

			let depth = 0;
			for (let i = 0; i < formula.length; i++) {
				if (formula[i] === '(') depth++;
				else if (formula[i] === ')') depth--;
				if (depth < 0) return showErr('Formula has an unmatched closing parenthesis ")".');
			}
			if (depth !== 0) return showErr('Formula has unclosed parenthesis "(".');

			const refs = [...formula.matchAll(/\[([^\]]+)\]/g)].map(m => m[1].trim());
			if (!refs.length) {
				return showErr('Formula must reference at least one dataset field in brackets, e.g. [FieldName].');
			}

			const validKeys = new Set(ctx.chips.map(c => c.key.toLowerCase()));
			for (const ref of refs) {
				if (!validKeys.has(ref.toLowerCase())) {
					return showErr(`Referenced dataset field '[${ref}]' was not found in the selected dataset.`);
				}
			}

			const $input = ctx.$targetCard.find('.metric-formula-input');
			$input.val(formula).trigger('input');

			const $fmt = ctx.$targetCard.find('.metric-format-select');
			if (/^\s*CONCAT\s*\(/i.test(formula)) {
				$fmt.val('Text').trigger('change');
			} else if (/\*\s*100\b/.test(formula) && $fmt.val() === 'N0') {
				$fmt.val('P2').trigger('change');
			}

			const modalEl = document.getElementById('reportFormulaModal');
			if (modalEl) {
				bootstrap.Modal.getOrCreateInstance(modalEl).hide();
			}
		}

		destroyTableEditor() {
			if (!this.tableEditor) return;
			this.tableEditor = null;
		}

		readJsonConfig(name) {
			const $field = $(`[data-config-json="${name}"]`);
			const raw = $field.val();

			if (!raw) return {};

			try {
				return JSON.parse(raw);
			} catch (error) {
				console.error(`Invalid ${name} JSON:`, error);
				return {};
			}
		}

		writeJsonConfig(name, value) {
			$(`[data-config-json="${name}"]`).val(
				value == null ? '' : JSON.stringify(value)
			);
		}

		initializeAccessSelectors() {
			const $roles = $('#selectedReportRoles');
			const $users = $('#selectedReportUsers');

			if (!$.fn.select2) return;

			[$roles, $users].forEach($select => {
				if ($select.hasClass('select2-hidden-accessible')) {
					$select.select2('destroy');
				}
			});

			$roles.select2({
				theme: 'bootstrap-5',
				width: '100%',
				placeholder: $roles.data('placeholder') || 'Select roles',
				closeOnSelect: false,
				allowClear: true
			});

			$users.select2({
				theme: 'bootstrap-5',
				width: '100%',
				placeholder: $users.data('placeholder') || 'Select users',
				closeOnSelect: false
			});
		}

		collectAccessRules() {
			const roles = $('#selectedReportRoles').val() || [];
			const users = $('#selectedReportUsers').val() || [];

			return [
				...roles.map(subjectID => ({
					accessType: 'Role',
					subjectID: String(subjectID)
				})),
				...users.map(subjectID => ({
					accessType: 'User',
					subjectID: String(subjectID)
				}))
			];
		}

		initializeValidation() {
			if ($.validator && $.validator.unobtrusive) {
				const $form = $('#reportDefinitionForm');
				$form.removeData('validator');
				$form.removeData('unobtrusiveValidation');
				$.validator.unobtrusive.parse($form);
			}
		}

		async previewReport() {
			const rawDatasetVal = this.getDatasetSelect().val();
			const datasetID = Number(rawDatasetVal);
			if (!datasetID || Number.isNaN(datasetID)) {
				this.showError('Select a dataset before previewing.');
				return;
			}

			if (!this.validateReportConfigurations()) return;

			if (typeof window.ReportViewer !== 'function') {
				this.showError('ReportViewer script is not loaded.');
				return;
			}

			const dataset = this.datasetsById.get(String(datasetID)) || null;
			const tableConfig = this.buildCombinedTableConfiguration();
			const aggregationConfig = this.aggregationConfiguration;
			const summaryConfig = this.summaryConfiguration;
			const reportName = ($('#Name').val() || '').trim() || dataset?.displayName || 'Report Preview';
			const reportKey = ($('#ReportKey').val() || '').trim() || dataset?.datasetKey || 'preview';

			$('#reportPreviewModalTitle').text(`Live Report Preview — ${reportName}`);
			$('#btnPreviewExportExcel').toggleClass('d-none', tableConfig.export?.enabled !== true);

			const previewConfig = {
				datasetDefinitionID: datasetID,
				datasetKey: dataset?.datasetKey || '',
				reportKey: reportKey,
				reportName: reportName,
				reportDescription: ($('#Description').val() || '').trim(),
				excelExportUrl: $('#reportPreviewViewerRoot').data('excel-export-url') || '',
				tableConfig: tableConfig,
				aggregationConfig: aggregationConfig,
				summaryConfig: summaryConfig,
				previewUrl: this.urls.preview || '/ReportAdmin/Preview'
			};

			const modalEl = document.getElementById('reportPreviewModal');
			if (modalEl && window.bootstrap?.Modal) {
				bootstrap.Modal.getOrCreateInstance(modalEl).show();
			}

			const $previewRoot = $('#reportPreviewViewerRoot');
			if (!this.previewViewerInstance) {
				this.previewViewerInstance = new window.ReportViewer({
					root: $previewRoot,
					previewConfig: previewConfig
				});
			} else {
				await this.previewViewerInstance.refreshWithConfig(previewConfig);
			}
		}

		async save() {
			const $form = $('#reportDefinitionForm');

			if ($form.data('validator') && !$form.valid()) {
				return;
			}

			const datasetID = Number(this.getDatasetSelect().val());
			if (!datasetID) {
				this.showError('Select a dataset.');
				return;
			}

			if (!this.validateReportConfigurations()) return;

			const drillThroughConfiguration = this.collectDrillThroughConfiguration();
			if (drillThroughConfiguration.enabled && drillThroughConfiguration.columns.length === 0) {
				this.showError('Select at least one field for drill-through, or disable drill-through.');
				return;
			}

			const tableConfiguration = this.buildCombinedTableConfiguration();
			const aggregationConfiguration = this.aggregationConfiguration;
			const summaryConfiguration = this.summaryConfiguration;

			const model = {
				reportID: $('#ReportID').val() || null,
				reportKey: ($('#ReportKey').val() || '').trim(),
				name: ($('#Name').val() || '').trim(),
				description: ($('#Description').val() || '').trim() || null,
				datasetDefinitionID: datasetID,
				tableConfiguration,
				aggregationConfiguration,
				summaryConfiguration,
				isActive: $('#IsActive').is(':checked'),
				displayOrder: Number($('#DisplayOrder').val() || 0),
				accessRules: this.collectAccessRules()
			};

			this.writeJsonConfig('TableConfiguration', tableConfiguration);

			const token = $form.find('input[name="__RequestVerificationToken"]').val();
			const $button = $('#btnSaveReport');
			const originalText = $button.text();

			$button.prop('disabled', true).text('Saving...');

			try {
				let response = await $.ajax({
					url: this.urls.save,
					type: 'POST',
					contentType: 'application/json; charset=utf-8',
					data: JSON.stringify(model),
					headers: token ? { RequestVerificationToken: token } : {}
				});

				if (typeof response === 'string') {
					const trimmed = response.trim();
					if (trimmed.startsWith('{')) {
						try {
							response = JSON.parse(trimmed);
						} catch (_) { /* HTML partial response */ }
					}
				}

				if (typeof response === 'string') {
					this.$formContainer.html(response);
					const selectedDatasetId = this.getSelectedDatasetId();
					const existingTableConfig = this.readJsonConfig('TableConfiguration');
					await Promise.all([
						this.loadDatasetsDropdown(selectedDatasetId),
						this.loadLookupDataProviders()
					]);
					this.initializeAccessSelectors();
					this.initializeValidation();
					await this.renderTableEditor(existingTableConfig);
					return;
				}

				const isSuccess = response?.success === true || response?.Success === true;
				const msg = response?.message || response?.Message;

				if (!isSuccess) {
					this.showError(msg || 'Unable to save report.');
					return;
				}

				this.isDirty = false;
				this.isSubmitting = true;
				this.showSuccess(msg || 'Report saved successfully.');
				window.setTimeout(() => this.notifyOpenerAndClose(), 200);
			} catch (xhr) {
				console.error('Save error:', xhr);
				this.showError(
					xhr?.responseJSON?.message ||
					xhr?.responseJSON?.Message ||
					xhr?.message ||
					xhr?.responseText ||
					'Error saving report.'
				);
			} finally {
				$button.prop('disabled', false).text(originalText);
			}
		}

		async setActive(reportID, isActive) {
			const token = $('input[name="__RequestVerificationToken"]').first().val();

			return $.ajax({
				url: this.urls.active,
				type: 'POST',
				data: {
					reportID,
					isActive,
					__RequestVerificationToken: token
				}
			});
		}

		notifyOpenerAndClose() {
			try {
				if (window.opener && !window.opener.closed) {
					if (typeof window.opener.reloadReportAdminList === 'function') {
						window.opener.reloadReportAdminList();
					} else {
						window.opener.location.reload();
					}
				}
			} catch (e) {
				// Ignore cross-origin opener access errors
			}
			this.closeEditorTab();
		}

		closeEditorTab() {
			window.close();
			window.setTimeout(() => {
				if (!window.closed) {
					window.location.href = this.urls.index;
				}
			}, 150);
		}

		showSuccess(message) {
			if (window.toastr) window.toastr.success(message);
			else console.info(message);
		}

		showError(message) {
			if (window.toastr) toastr.error(message);
			else window.alert(message);
		}
	}

	$(function () {
		const editor = new ReportDefinitionEditor();
		window.reportDefinitionEditor = editor;
		if ($('#reportEditor').length) {
			editor.hydrateEditorPage();
		}

		$(document)
			.off('click.reportDefinitionEditor', '.btn-toggle-report')
			.on('click.reportDefinitionEditor', '.btn-toggle-report', async function () {
				const $button = $(this);
				const id = $button.data('id');
				const isActive = !(
					$button.data('active') === true ||
					$button.data('active') === 'true'
				);

				if (!id) {
					editor.showError('Invalid report ID.');
					return;
				}

				$button.prop('disabled', true);

				try {
					const response = await editor.setActive(id, isActive);
					if (response?.success) {
						toastr.success(response.message || 'Report status updated.');
						window.location.reload();
					} else {
						editor.showError(response?.message || 'Unable to update report status.');
					}
				} catch (xhr) {
					editor.showError(
						xhr?.responseJSON?.message || 'Error updating report status.'
					);
				} finally {
					$button.prop('disabled', false);
				}
			});
	});

})(jQuery, window);
