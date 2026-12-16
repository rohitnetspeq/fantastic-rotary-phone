(function ($) {
	'use strict';
	// Messages as toasts (toastr), the browser's alert only where a host page has no toastr
	const notify = (message, type) => (window.toastr ? window.toastr[type || 'error'](message) : window.alert(message));

	const $editor = $('#datasetEditor');
	if (!$editor.length) return;

	const cfg = {
		datasetId: Number($editor.data('dataset-id') || 0),
		urls: {
			index: $editor.data('index-url'),
			getById: $editor.data('get-by-id-url'),
			getRoots: $editor.data('roots-url'),
			getRootFields: $editor.data('root-fields-url'),
			getJsonSamples: $editor.data('json-samples-url'),
			discoverJsonFields: $editor.data('json-discover-url'),
			save: $editor.data('save-url'),
			preview: $editor.data('preview-url')
		}
	};

	const FILTER_OPERATORS = [
		{ value: 'Eq', label: 'Equals (=)', needsValue: true },
		{ value: 'Neq', label: 'Not Equals (!=)', needsValue: true },
		{ value: 'Gt', label: 'Greater Than (>)', needsValue: true },
		{ value: 'Gte', label: 'Greater or Equal (>=)', needsValue: true },
		{ value: 'Lt', label: 'Less Than (<)', needsValue: true },
		{ value: 'Lte', label: 'Less or Equal (<=)', needsValue: true },
		{ value: 'Contains', label: 'Contains', needsValue: true },
		{ value: 'IsNull', label: 'Is Null', needsValue: false },
		{ value: 'IsNotNull', label: 'Is Not Null', needsValue: false }
	];

	const AGGREGATE_FUNCTIONS = [
		{ value: 'Count', label: 'Count' },
		{ value: 'Sum', label: 'Sum' },
		{ value: 'Average', label: 'Average' },
		{ value: 'Min', label: 'Min' },
		{ value: 'Max', label: 'Max' },
		{ value: 'DistinctCount', label: 'Distinct Count' }
	];

	let jsonModalInstance = null;
	let formulaModalInstance = null;
	let domainRoots = [];
	let rootFieldsCache = {};
	let currentCatalogFields = [];
	let datasetJoins = [];
	let selectedFields = [];
	let baseFilters = [];
	let expandedCatalogGroups = new Set();
	let isDirty = false;
	let isSubmitting = false;

	$(document).ready(function () {
		const joinHelpButton = document.getElementById('btnJoinTypesHelp');
		if (joinHelpButton && window.bootstrap?.Popover) {
			new bootstrap.Popover(joinHelpButton, { sanitize: true });
		}

		const jsonModalEl = document.getElementById('jsonFieldModal');
		if (jsonModalEl && window.bootstrap) {
			jsonModalInstance = new bootstrap.Modal(jsonModalEl);
		}

		const formulaModalEl = document.getElementById('formulaFieldModal');
		if (formulaModalEl && window.bootstrap) {
			formulaModalInstance = new bootstrap.Modal(formulaModalEl);
		}

		bindEvents();

		loadDomainRoots(function () {
			if (cfg.datasetId > 0) {
				loadDatasetForEdit(cfg.datasetId);
			} else {
				renderJoins();
				renderCatalogTree('');
				renderSelectedFields();
				renderBaseFilters();
			}
		});
	});

	function bindEvents() {
		$editor.on('input change', 'input, select, textarea', function () {
			if (this.id === 'catalogFieldSearch') return;
			isDirty = true;
		});

		$(document).on('click', '#btnAddJoin, .js-remove-join, .js-add-join-filter, .js-remove-join-filter, .js-add-catalog-field, .js-remove-selected-field, #btnAddBaseFilter, .js-remove-base-filter, #btnConfirmAddJsonField, #btnConfirmFormulaField, #btnAddDiscoveredJsonFields', function () {
			isDirty = true;
		});

		$(document).on('select2:open', function () {
			const searchField = document.querySelector('.select2-container--open .select2-search__field');
			if (searchField) {
				searchField.focus();
			}
		});

		$(document).on('click', '.js-cancel-editor', function (e) {
			e.preventDefault();
			const confirmed = !isDirty ? Promise.resolve(true) : (window.AppDialog ? window.AppDialog.confirm({ title: 'Unsaved changes', message: 'You have unsaved changes. Cancel and close this tab?', confirmText: 'Discard and close', cancelText: 'Keep editing', variant: 'danger' }) : Promise.resolve(window.confirm('You have unsaved changes. Are you sure you want to cancel and close this tab?')));
			confirmed.then(function (ok) {
				if (!ok) return;
				isSubmitting = true;
				closeEditorTab();
			});
		});

		$(window).on('beforeunload', function (e) {
			if (isDirty && !isSubmitting) {
				e.preventDefault();
				e.returnValue = '';
				return '';
			}
		});

		$('#DatasetDisplayName').on('input', function () {
			if (!$('#DatasetDefinitionID').val()) {
				const slug = $(this).val()
					.trim()
					.toLowerCase()
					.replace(/[^a-z0-9]+/g, '_')
					.replace(/^_+|_+$/g, '');
				$('#DatasetKey').val(slug);
			}
		});

		$('#DomainRootSelect').on('change', function () {
			const rootKey = $(this).val();
			datasetJoins = [];
			selectedFields = [];
			baseFilters = [];
			expandedCatalogGroups.clear();
			renderJoins();
			renderSelectedFields();
			renderBaseFilters();
			$('#datasetPreviewSection').addClass('d-none');

			if (rootKey) {
				loadRootFields(rootKey);
			} else {
				currentCatalogFields = [];
				renderCatalogTree('');
			}
		});

		$('#catalogFieldSearch').on('input', function () {
			renderCatalogTree($(this).val());
		});

		$(document).on('shown.bs.collapse', '#catalogFieldTree .collapse', function () {
			const groupName = $(this).data('group-name');
			if (groupName) expandedCatalogGroups.add(groupName);
		});

		$(document).on('hidden.bs.collapse', '#catalogFieldTree .collapse', function () {
			const groupName = $(this).data('group-name');
			if (groupName) expandedCatalogGroups.delete(groupName);
		});

		$('#btnExpandAllCatalogGroups').on('click', function () {
			$('#catalogFieldTree .js-toggle-catalog-group').attr('aria-expanded', 'true');
			$('#catalogFieldTree .collapse').each(function () {
				const groupName = $(this).data('group-name');
				if (groupName) expandedCatalogGroups.add(groupName);
				bootstrap.Collapse.getOrCreateInstance(this, { toggle: false }).show();
			});
		});

		$('#btnCollapseAllCatalogGroups').on('click', function () {
			expandedCatalogGroups.clear();
			$('#catalogFieldTree .js-toggle-catalog-group').attr('aria-expanded', 'false');
			$('#catalogFieldTree .collapse').each(function () {
				bootstrap.Collapse.getOrCreateInstance(this, { toggle: false }).hide();
			});
		});

		// =========================================================================
		// Joined Entities Events
		// =========================================================================
		$('#btnAddJoin').on('click', function () {
			if (!currentCatalogFields.length) {
				notify('Select a Domain Root Entity first.', 'warning');
				return;
			}
			datasetJoins.push({
				alias: '',
				targetEntityKey: '',
				joinType: 'Left',
				localKeyPath: findDefaultLocalKey(currentCatalogFields),
				foreignKeyPath: '',
				orderByPath: '',
				orderDirection: 'Desc',
				filterLogic: 'And',
				filters: []
			});
			renderJoins();
		});

		$(document).on('click', '.js-remove-join', function () {
			const idx = Number($(this).data('index'));
			const removedAlias = (datasetJoins[idx]?.alias || '').trim();
			datasetJoins.splice(idx, 1);

			if (removedAlias) {
				const prefix = `${removedAlias.toLowerCase()}.`;
				selectedFields = selectedFields.filter(f => !f.sourcePath.toLowerCase().startsWith(prefix));
				baseFilters = baseFilters.filter(bf => !bf.sourcePath.toLowerCase().startsWith(prefix));
			}

			renderJoins();
			renderCatalogTree($('#catalogFieldSearch').val());
			renderSelectedFields();
			renderBaseFilters();
		});

		$(document).on('change', '.js-join-alias', function () {
			const idx = Number($(this).data('index'));
			const oldAlias = (datasetJoins[idx].alias || '').trim();
			const newAlias = $(this).val().trim().replace(/[^a-zA-Z0-9_]/g, '');
			$(this).val(newAlias);
			datasetJoins[idx].alias = newAlias;

			if (oldAlias && newAlias && oldAlias.toLowerCase() !== newAlias.toLowerCase()) {
				const oldPrefix = `${oldAlias}.`;
				selectedFields.forEach(f => {
					if (f.sourcePath.toLowerCase().startsWith(oldPrefix.toLowerCase())) {
						f.sourcePath = `${newAlias}.${f.sourcePath.slice(oldPrefix.length)}`;
					}
				});
				baseFilters.forEach(bf => {
					if (bf.sourcePath.toLowerCase().startsWith(oldPrefix.toLowerCase())) {
						bf.sourcePath = `${newAlias}.${bf.sourcePath.slice(oldPrefix.length)}`;
					}
				});
				datasetJoins.forEach((j, jIdx) => {
					if (jIdx > idx && j.localKeyPath.toLowerCase().startsWith(oldPrefix.toLowerCase())) {
						j.localKeyPath = `${newAlias}.${j.localKeyPath.slice(oldPrefix.length)}`;
					}
				});
			}

			renderJoins();
			renderCatalogTree($('#catalogFieldSearch').val());
			renderSelectedFields();
			renderBaseFilters();
		});

		$(document).on('change', '.js-join-target', function () {
			const idx = Number($(this).data('index'));
			const targetKey = $(this).val();
			const join = datasetJoins[idx];
			join.targetEntityKey = targetKey;
			join.foreignKeyPath = '';
			join.orderByPath = '';
			join.filterLogic = 'And';
			join.filters = [];

			if (!join.alias && targetKey) {
				join.alias = suggestUniqueAlias(targetKey, idx);
			}

			if (!targetKey) {
				renderJoins();
				renderCatalogTree($('#catalogFieldSearch').val());
				renderBaseFilters();
				return;
			}

			fetchRootFieldsCached(targetKey, function (targetFields) {
				join.foreignKeyPath = findDefaultForeignKey(targetFields, join.localKeyPath);
				if (join.joinType === 'LeftLatest') {
					join.orderByPath = findDefaultOrderByField(targetFields);
				}
				renderJoins();
				renderCatalogTree($('#catalogFieldSearch').val());
				renderBaseFilters();
			});
		});

		$(document).on('change', '.js-join-type', function () {
			const idx = Number($(this).data('index'));
			const join = datasetJoins[idx];

			const oldType = join.joinType;
			const newType = $(this).val();

			join.joinType = newType;

			// Cleanup only when leaving LeftAggregate
			if (oldType === 'LeftAggregate' && newType !== 'LeftAggregate') {
				const prefix = `${join.alias}.`;

				selectedFields.forEach(f => {
					if (f.sourcePath.startsWith(prefix)) {
						f.aggregateFunction = null;
					}
				});
			}

			if (newType === 'LeftLatest' && !join.orderByPath && join.targetEntityKey) {
				fetchRootFieldsCached(join.targetEntityKey, function (targetFields) {
					join.orderByPath = findDefaultOrderByField(targetFields);
					renderJoins();
				});
			} else {
				renderJoins();
			}

			renderCatalogTree($('#catalogFieldSearch').val());
			renderSelectedFields();
		});

		$(document).on('change', '.js-join-local-key', function () {
			datasetJoins[Number($(this).data('index'))].localKeyPath = $(this).val();
		});

		$(document).on('change', '.js-join-foreign-key', function () {
			datasetJoins[Number($(this).data('index'))].foreignKeyPath = $(this).val();
		});

		$(document).on('change', '.js-join-orderby', function () {
			datasetJoins[Number($(this).data('index'))].orderByPath = $(this).val();
		});

		$(document).on('change', '.js-join-orderdir', function () {
			datasetJoins[Number($(this).data('index'))].orderDirection = $(this).val();
		});

		$(document).on('click', '.js-add-join-filter', function () {
			const idx = Number($(this).data('index'));
			const join = datasetJoins[idx];
			const targetFields = (rootFieldsCache[join.targetEntityKey] || []).filter(f => !f.isComputed);
			if (!targetFields.length) {
				notify('Select a Target Entity for this join first.', 'warning');
				return;
			}
			join.filters.push({
				sourcePath: targetFields[0].sourcePath,
				operator: 'Eq',
				value: ''
			});
			renderJoins();
		});

		$(document).on('click', '.js-remove-join-filter', function () {
			const jIdx = Number($(this).data('join-index'));
			const fIdx = Number($(this).data('filter-index'));
			datasetJoins[jIdx].filters.splice(fIdx, 1);
			renderJoins();
		});

		$(document).on('change', '.js-jf-path', function () {
			datasetJoins[Number($(this).data('join-index'))].filters[Number($(this).data('filter-index'))].sourcePath = $(this).val();
		});

		$(document).on('change', '.js-jf-op', function () {
			const jIdx = Number($(this).data('join-index'));
			const fIdx = Number($(this).data('filter-index'));
			const op = $(this).val();
			datasetJoins[jIdx].filters[fIdx].operator = op;
			if (op === 'IsNull' || op === 'IsNotNull') {
				datasetJoins[jIdx].filters[fIdx].value = null;
			}
			renderJoins();
		});

		$(document).on('change', '.js-jf-val', function () {
			datasetJoins[Number($(this).data('join-index'))].filters[Number($(this).data('filter-index'))].value = $(this).val();
		});

		$(document).on('change', '.js-join-filter-logic', function () {
			datasetJoins[Number($(this).data('index'))].filterLogic = $(this).val() === 'Or' ? 'Or' : 'And';
		});

		// =========================================================================
		// Catalog Field Selection Events (Root + Joined Fields)
		// =========================================================================
		$(document).on('click', '.js-add-catalog-field', function () {
			const path = $(this).data('path');
			const allMerged = getMergedCatalogFields();
			const node = allMerged.find(f => f.sourcePath === path);
			if (!node) return;

			if (selectedFields.some(f => f.sourcePath === path && !f.jsonPath && (!f.expressionKind || f.expressionKind === 'None'))) {
				return;
			}

			let roleName = mapRoleEnum(node.recommendedRole);
			let aggregateFn = null;

			if (node.joinAlias) {
				const joinDef = datasetJoins.find(j => j.alias.toLowerCase() === node.joinAlias.toLowerCase());
				if (joinDef && joinDef.joinType === 'LeftAggregate') {
					roleName = 'Metric';
					aggregateFn = path.endsWith('.$const:1')
						? 'Count'
						: ((node.dataType || '').toLowerCase() === 'number' ? 'Sum' : 'Count');
				}
			}

			if (!checkSlotCapacity(roleName)) {
				notify(`Maximum slot capacity reached for ${roleName} fields.`, 'warning');
				return;
			}

			const uniqueKey = buildUniqueFieldKey(node.suggestedKey || 'Field');

			selectedFields.push({
				key: uniqueKey,
				label: node.displayLabel,
				sourcePath: node.sourcePath,
				jsonPath: null,
				dataType: aggregateFn ? 'number' : (node.dataType || 'string'),
				role: roleName,
				aggregateFunction: aggregateFn,
				expressionKind: 'None',
				formula: null,
				formatString: null
			});

			renderSelectedFields();
			renderCatalogTree($('#catalogFieldSearch').val());
		});

		$(document).on('change', '.js-field-agg', function () {
			const idx = Number($(this).data('index'));
			selectedFields[idx].aggregateFunction = $(this).val() || null;
		});

		// =========================================================================
		// Virtual JSON Field Modal Events
		// =========================================================================
		$('#btnOpenJsonFieldModal').on('click', function () {
			openJsonFieldModal();
		});

		$('#jfJsonPath').on('blur', function () {
			const pathVal = $(this).val().trim();
			if (pathVal && !$('#jfLabel').val().trim()) {
				$('#jfLabel').val(toTitleCaseLabel(pathVal));
			}
		});

		$('#jfDataType').on('change', function () {
			const dt = $(this).val();
			if (dt === 'number') {
				$('#jfRole').val('Metric');
			} else if (dt === 'date') {
				$('#jfRole').val('Date');
			} else {
				$('#jfRole').val('Dimension');
			}
		});

		$('#btnConfirmAddJsonField').on('click', addJsonVirtualField);

		$('#jfDiscoveryRoot').on('change', function () {
			loadDiscoveryColumns($(this).val());
		});

		$('#jfDiscoveryColumn').on('change', function () {
			$('#btnFetchJsonSchemaRows').prop('disabled', !$(this).val());
			resetDiscoveryRows('Choose a JSON column and fetch rows.');
		});

		$('#btnFetchJsonSchemaRows').on('click', fetchJsonSchemaRows);
		$('#jfDiscoveryRow').on('change', function () {
			$('#btnDiscoverJsonFields').prop('disabled', !$(this).val());
			$('#jfDiscoveredFields').empty();
			$('#btnAddDiscoveredJsonFields').prop('disabled', true);
		});
		$('#btnDiscoverJsonFields').on('click', discoverJsonSchemaFields);
		$('#jfDiscoveredFields').on('change', '.js-discovered-json-field', function () {
			$('#btnAddDiscoveredJsonFields').prop('disabled', !$('#jfDiscoveredFields .js-discovered-json-field:checked').length);
		});
		$('#jfDiscoveredFields').on('click', '.js-toggle-discovered-fields', function () {
			const $checks = $('#jfDiscoveredFields .js-discovered-json-field');
			const selectAll = $checks.filter(':checked').length !== $checks.length;
			$checks.prop('checked', selectAll);
			$(this).text(selectAll ? 'Unselect all' : 'Select all');
			$('#btnAddDiscoveredJsonFields').prop('disabled', !selectAll);
		});
		$('#btnAddDiscoveredJsonFields').on('click', addDiscoveredJsonFields);

		$(document).on('click', '.js-edit-json-field', function () {
			openJsonFieldModal(Number($(this).data('index')));
		});

		$('#jfEnableLookup').on('change', function () {
			const enabled = $(this).is(':checked');
			$('#jfLookupFieldsWrapper').toggleClass('d-none', !enabled);
			if (enabled) {
				if ($('#jfLookupEntity option').length <= 1) {
					populateLookupEntityDropdown();
				}
				initModalSelect2($('#jfLookupEntity'), 'Select lookup entity...');
			}
		});

		$('#jfLookupEntity').on('change', function () {
			loadLookupEntityProperties($(this).val(), null, null);
		});

		// =========================================================================
		// Row-Level Calculated Field Modal Events
		// =========================================================================
		$('#btnOpenFormulaModal').on('click', function () {
			openFormulaModal();
		});

		$(document).on('click', '.js-edit-formula-field', function () {
			openFormulaModal(Number($(this).data('index')));
		});

		$('#ffLabel').on('input', function () {
			if ($('#ffEditIndex').val() === '') {
				const pascalKey = $(this).val()
					.trim()
					.replace(/[^a-zA-Z0-9]+/g, ' ')
					.split(' ')
					.filter(Boolean)
					.map(w => w.charAt(0).toUpperCase() + w.slice(1))
					.join('');
				$('#ffKey').val(pascalKey);
			}
		});

		$('#ffDataType').on('change', function () {
			const dt = $(this).val();
			if (dt === 'number') $('#ffRole').val('Metric');
			else if (dt === 'date') $('#ffRole').val('Date');
			else $('#ffRole').val('Dimension');
		});

		$(document).on('click', '.js-insert-formula-token', function () {
			insertAtCursor(document.getElementById('ffFormulaInput'), $(this).data('token'));
		});

		$('#btnConfirmFormulaField').on('click', saveFormulaField);

		// =========================================================================
		// Selected Fields Table & Base Filters Events
		// =========================================================================
		$(document).on('click', '.js-remove-selected-field', function () {
			const idx = Number($(this).data('index'));
			selectedFields.splice(idx, 1);
			renderSelectedFields();
			renderCatalogTree($('#catalogFieldSearch').val());
		});

		$(document).on('change', '.js-field-key', function () {
			const idx = Number($(this).data('index'));
			const oldKey = selectedFields[idx].key;
			const newKey = $(this).val().trim().replace(/[^a-zA-Z0-9_]/g, '');
			$(this).val(newKey);
			selectedFields[idx].key = newKey;

			if (oldKey && newKey && oldKey.toLowerCase() !== newKey.toLowerCase()) {
				const escapedOld = oldKey.replace(/[.*+?^${}()|[\]\\]/g, '\\$&');
				const regex = new RegExp(`\\[${escapedOld}\\]`, 'gi');
				let updatedAnyFormula = false;

				selectedFields.forEach(f => {
					if (f.formula && regex.test(f.formula)) {
						f.formula = f.formula.replace(regex, `[${newKey}]`);
						updatedAnyFormula = true;
					}
				});

				if (updatedAnyFormula) {
					renderSelectedFields();
				}
			}
		});

		$(document).on('change', '.js-field-label', function () {
			selectedFields[Number($(this).data('index'))].label = $(this).val().trim();
		});

		$(document).on('change', '.js-field-role', function () {
			const idx = Number($(this).data('index'));
			const newRole = $(this).val();
			const oldRole = selectedFields[idx].role;

			selectedFields[idx].role = newRole;
			if (!checkSlotCapacity(newRole, true)) {
				notify(`Maximum slot capacity reached for ${newRole} fields.`, 'warning');
				selectedFields[idx].role = oldRole;
				$(this).val(oldRole);
				return;
			}
			updateSlotCounters();
		});

		$('#btnAddBaseFilter').on('click', function () {
			const allFields = getMergedCatalogFields().filter(f => !f.isComputed);
			if (!allFields.length) {
				notify('Select a Domain Root Entity first.', 'warning');
				return;
			}
			baseFilters.push({
				sourcePath: allFields[0].sourcePath,
				operator: 'Eq',
				value: ''
			});
			renderBaseFilters();
		});

		$(document).on('click', '.js-remove-base-filter', function () {
			baseFilters.splice(Number($(this).data('index')), 1);
			renderBaseFilters();
		});

		$(document).on('change', '.js-bf-path', function () {
			baseFilters[Number($(this).data('index'))].sourcePath = $(this).val();
		});

		$(document).on('change', '.js-bf-op', function () {
			const idx = Number($(this).data('index'));
			const op = $(this).val();
			baseFilters[idx].operator = op;
			if (op === 'IsNull' || op === 'IsNotNull') {
				baseFilters[idx].value = null;
			}
			renderBaseFilters();
		});

		$(document).on('change', '.js-bf-val', function () {
			baseFilters[Number($(this).data('index'))].value = $(this).val();
		});

		$('#btnPreviewDataset').on('click', previewDataset);
		$('#btnClosePreview').on('click', () => $('#datasetPreviewSection').addClass('d-none'));
		$('#btnSaveDataset').on('click', saveDataset);
	}

	// =========================================================================
	// Row-Level Calculated Field Modal Logic
	// =========================================================================
	function openFormulaModal(editIndex) {
		if (!selectedFields.length) {
			notify('Add at least one base or joined field to Selected Dataset Columns before creating a calculated field.', 'warning');
			return;
		}

		const isEdit = typeof editIndex === 'number' && !Number.isNaN(editIndex) && selectedFields[editIndex];
		const skipIdx = isEdit ? editIndex : -1;
		$('#ffValidationError').addClass('d-none').text('');

		if (isEdit) {
			const existing = selectedFields[editIndex];
			$('#ffEditIndex').val(editIndex);
			$('#formulaModalTitle').text('Edit Calculated Field');
			$('#btnConfirmFormulaField').text('Update Calculated Field');

			$('#ffLabel').val(existing.label || '');
			$('#ffKey').val(existing.key || '');
			$('#ffDataType').val(existing.dataType || 'number');
			$('#ffRole').val(existing.role || 'Metric');
			$('#ffFormatString').val(existing.formatString || '');
			$('#ffFormulaInput').val(existing.formula || '');
		} else {
			$('#ffEditIndex').val('');
			$('#formulaModalTitle').text('Add Calculated Field');
			$('#btnConfirmFormulaField').text('Add Calculated Field');

			$('#ffLabel').val('');
			$('#ffKey').val('');
			$('#ffDataType').val('number');
			$('#ffRole').val('Metric');
			$('#ffFormatString').val('');
			$('#ffFormulaInput').val('');
		}

		const $chips = $('#ffAvailableFieldChips').empty();
		selectedFields.forEach((f, idx) => {
			if (idx === skipIdx) return;
			const badgeClass = f.role === 'Metric'
				? 'btn-outline-primary'
				: (f.role === 'Date' ? 'btn-outline-warning text-dark' : 'btn-outline-secondary');

			$chips.append(`
			<button type="button"
					class="btn btn-sm ${badgeClass} js-insert-formula-token"
					data-token="[${escapeHtml(f.key)}]"
					title="${escapeHtml(f.label)} (${escapeHtml(f.role)})">
				[${escapeHtml(f.key)}]
			</button>`);
		});

		if (formulaModalInstance) formulaModalInstance.show();
	}

	function saveFormulaField() {
		const editIndexRaw = $('#ffEditIndex').val();
		const isEdit = editIndexRaw !== '';
		const editIndex = isEdit ? Number(editIndexRaw) : -1;

		const label = ($('#ffLabel').val() || '').trim();
		let key = ($('#ffKey').val() || '').trim().replace(/[^a-zA-Z0-9_]/g, '');
		const dataType = $('#ffDataType').val() || 'number';
		const roleName = $('#ffRole').val() || 'Metric';
		const formatString = ($('#ffFormatString').val() || '').trim() || null;
		const formula = ($('#ffFormulaInput').val() || '').trim();

		const $err = $('#ffValidationError').addClass('d-none').text('');
		function showErr(msg) {
			$err.removeClass('d-none').text(msg);
		}

		if (!label) return showErr('Header Label is required.');
		if (!key) key = buildUniqueFieldKey('CalcField');
		if (!formula) return showErr('Formula expression is required.');

		let depth = 0;
		for (let i = 0; i < formula.length; i++) {
			if (formula[i] === '(') depth++;
			else if (formula[i] === ')') depth--;
			if (depth < 0) return showErr('Formula has an unmatched closing parenthesis ")".');
		}
		if (depth !== 0) return showErr('Formula has unclosed parenthesis "(".');

		const refMatches = [...formula.matchAll(/\[([^\]]+)\]/g)].map(m => m[1].trim());
		if (!refMatches.length) {
			return showErr('Formula must reference at least one field in brackets, e.g. [FieldName].');
		}

		for (const refKey of refMatches) {
			if (refKey.toLowerCase() === key.toLowerCase()) {
				return showErr(`Calculated field cannot reference itself ([${refKey}]).`);
			}
			const target = selectedFields.find((f, idx) => idx !== editIndex && f.key.toLowerCase() === refKey.toLowerCase());
			if (!target) {
				return showErr(`Referenced field '[${refKey}]' was not found in Selected Dataset Columns.`);
			}
		}

		const duplicateKey = selectedFields.some((f, idx) => idx !== editIndex && f.key.toLowerCase() === key.toLowerCase());
		if (duplicateKey) {
			return showErr(`A field with key '${key}' already exists.`);
		}

		if (isEdit) {
			const existing = selectedFields[editIndex];
			const prevRole = existing.role;
			existing.role = roleName;

			if (!checkSlotCapacity(roleName, true)) {
				existing.role = prevRole;
				return showErr(`Maximum slot capacity reached for ${roleName} fields.`);
			}

			existing.key = key;
			existing.label = label;
			existing.sourcePath = '$formula';
			existing.jsonPath = null;
			existing.dataType = dataType;
			existing.aggregateFunction = null;
			existing.expressionKind = 'RowFormula';
			existing.formula = formula;
			existing.formatString = formatString;
		} else {
			if (!checkSlotCapacity(roleName)) {
				return showErr(`Maximum slot capacity reached for ${roleName} fields.`);
			}

			selectedFields.push({
				key: key,
				label: label,
				sourcePath: '$formula',
				jsonPath: null,
				dataType: dataType,
				role: roleName,
				aggregateFunction: null,
				expressionKind: 'RowFormula',
				formula: formula,
				formatString: formatString
			});
		}

		renderSelectedFields();
		if (formulaModalInstance) formulaModalInstance.hide();
	}

	function insertAtCursor(textarea, text) {
		if (!textarea) return;
		const start = textarea.selectionStart ?? textarea.value.length;
		const end = textarea.selectionEnd ?? textarea.value.length;
		const before = textarea.value.substring(0, start);
		const after = textarea.value.substring(end);
		textarea.value = before + text + after;
		textarea.focus();
		const caret = start + text.length;
		textarea.setSelectionRange(caret, caret);
	}

	// =========================================================================
	// Join Rendering & Metadata Helpers
	// =========================================================================
	function renderJoins() {
		const $container = $('#joinsContainer');
		$('#joinCountBadge').text(`${datasetJoins.length} ${datasetJoins.length === 1 ? 'join' : 'joins'}`);

		if (!datasetJoins.length) {
			$container.html(`
				<div class="text-muted small px-2 py-1" id="emptyJoinsMsg">
					No joined entities configured. Click <strong>Add Join</strong> to link tables across modules (e.g., Workflow, Payment, Licensing) or within the same context.
				</div>`);
			return;
		}

		const targetOptionsHtml = buildGroupedRootOptions();
		let html = '';

		datasetJoins.forEach((join, idx) => {
			const targetFields = (rootFieldsCache[join.targetEntityKey] || []).filter(f => !f.isComputed);
			const localKeyOptions = buildLocalKeyOptions(idx);

			const foreignKeyOptions = targetFields
				.map(f => `<option value="${escapeHtml(f.sourcePath)}" ${f.sourcePath === join.foreignKeyPath ? 'selected' : ''}>${escapeHtml(f.displayLabel)} (${escapeHtml(f.sourcePath)})</option>`)
				.join('');

			const orderByOptions = targetFields
				.map(f => `<option value="${escapeHtml(f.sourcePath)}" ${f.sourcePath === join.orderByPath ? 'selected' : ''}>${escapeHtml(f.displayLabel)} (${escapeHtml(f.sourcePath)})</option>`)
				.join('');

			const isLatest = join.joinType === 'LeftLatest';

			let joinFiltersHtml = '';
			const filterLogic = String(join.filterLogic || 'And') === 'Or' ? 'Or' : 'And';
			const joinFilterLogicHtml = (join.filters || []).length > 1 ? `
				<div class="d-flex align-items-center gap-2 mt-2">
					<label class="form-label small mb-0" for="join-filter-logic-${idx}">Match filters:</label>
					<select class="form-select form-select-sm w-auto js-join-filter-logic" id="join-filter-logic-${idx}" data-index="${idx}">
						<option value="And" ${filterLogic === 'And' ? 'selected' : ''}>All (AND)</option>
						<option value="Or" ${filterLogic === 'Or' ? 'selected' : ''}>Any (OR)</option>
					</select>
				</div>` : '';
			if (join.filters && join.filters.length > 0) {
				join.filters.forEach((jf, fIdx) => {
					const opMeta = FILTER_OPERATORS.find(o => o.value.toLowerCase() === String(jf.operator || 'Eq').toLowerCase()) || FILTER_OPERATORS[0];
					const opOptions = FILTER_OPERATORS
						.map(o => `<option value="${o.value}" ${o.value === opMeta.value ? 'selected' : ''}>${escapeHtml(o.label)}</option>`)
						.join('');

					const jfPathOptions = targetFields
						.map(f => `<option value="${escapeHtml(f.sourcePath)}" ${f.sourcePath === jf.sourcePath ? 'selected' : ''}>${escapeHtml(f.displayLabel)} (${escapeHtml(f.sourcePath)})</option>`)
						.join('');

					joinFiltersHtml += `
						<div class="row g-2 align-items-center mt-1">
							<div class="col-md-5">
								<select class="form-select form-select-sm js-jf-path" data-join-index="${idx}" data-filter-index="${fIdx}">
									${jfPathOptions}
								</select>
							</div>
							<div class="col-md-3">
								<select class="form-select form-select-sm js-jf-op" data-join-index="${idx}" data-filter-index="${fIdx}">
									${opOptions}
								</select>
							</div>
							<div class="col-md-3">
								<input type="text" class="form-control form-control-sm js-jf-val"
									data-join-index="${idx}" data-filter-index="${fIdx}"
									value="${escapeHtml(jf.value ?? '')}"
									placeholder="${opMeta.needsValue ? 'Filter value...' : 'No value needed'}"
									${opMeta.needsValue ? '' : 'disabled'} />
							</div>
							<div class="col-md-1 text-end">
								<button type="button" class="btn btn-sm btn-outline-danger js-remove-join-filter" data-join-index="${idx}" data-filter-index="${fIdx}" title="Remove join filter">
									<i class="fa fa-x"></i>
								</button>
							</div>
						</div>`;
				});
			}

			html += `
				<div class="border rounded p-2 mb-2 bg-white join-card" data-join-index="${idx}">
					<div class="row g-2 align-items-end">
						<div class="col-md-2">
							<label class="form-label small mb-1">Alias <span class="text-danger">*</span></label>
							<input type="text" class="form-control form-control-sm js-join-alias" data-index="${idx}" value="${escapeHtml(join.alias)}" placeholder="e.g. wf" />
						</div>
						<div class="col-md-3">
							<label class="form-label small mb-1">Target Entity <span class="text-danger">*</span></label>
							<select class="form-select form-select-sm js-join-target" data-index="${idx}">
								<option value="">Select target entity...</option>
								${targetOptionsHtml}
							</select>
						</div>
						<div class="col-md-2">
							<label class="form-label small mb-1">Join Type</label>
							<select class="form-select form-select-sm js-join-type" data-index="${idx}">
								<option value="Left" ${join.joinType === 'Left' ? 'selected' : ''}>Left (1:1 / N:1)</option>
								<option value="LeftLatest" ${join.joinType === 'LeftLatest' ? 'selected' : ''}>Left Latest (TOP 1)</option>
								<option value="LeftAggregate" ${join.joinType === 'LeftAggregate' ? 'selected' : ''}>Left Aggregate (1:N)</option>
								<option value="Inner" ${join.joinType === 'Inner' ? 'selected' : ''}>Inner Join</option>
							</select>
						</div>
						<div class="col-md-2">
							<label class="form-label small mb-1">Local Key <span class="text-danger">*</span></label>
							<select class="form-select form-select-sm js-join-local-key" data-index="${idx}">
								${localKeyOptions}
							</select>
						</div>
						<div class="col-md-2">
							<label class="form-label small mb-1">Foreign Key <span class="text-danger">*</span></label>
							<select class="form-select form-select-sm js-join-foreign-key" data-index="${idx}" ${targetFields.length ? '' : 'disabled'}>
								<option value="">Select FK...</option>
								${foreignKeyOptions}
							</select>
						</div>
						<div class="col-md-1 text-end">
							<button type="button" class="btn btn-sm btn-outline-danger js-remove-join" data-index="${idx}" title="Remove join">
								<i class="fas fa-trash"></i>
							</button>
						</div>
					</div>

					<div class="row g-2 align-items-center mt-2 pt-2 border-top">
						${isLatest ? `
						<div class="col-md-4">
							<label class="form-label small mb-1">Order By <span class="text-danger">*</span></label>
							<select class="form-select form-select-sm js-join-orderby" data-index="${idx}">
								<option value="">Select order column...</option>
								${orderByOptions}
							</select>
						</div>
						<div class="col-md-3">
							<label class="form-label small mb-1">Direction</label>
							<select class="form-select form-select-sm js-join-orderdir" data-index="${idx}">
								<option value="Desc" ${join.orderDirection === 'Desc' ? 'selected' : ''}>Descending (Latest First)</option>
								<option value="Asc" ${join.orderDirection === 'Asc' ? 'selected' : ''}>Ascending (Oldest First)</option>
							</select>
						</div>` : ''}
						<div class="${isLatest ? 'col-md-5 text-end align-self-end' : 'col-12 d-flex justify-content-between align-items-center'}">
							${!isLatest ? `<span class="text-muted" style="font-size: 0.75rem;">${getJoinHintText(join.joinType)}</span>` : ''}
							<button type="button" class="btn btn-sm btn-outline-secondary js-add-join-filter" data-index="${idx}" ${targetFields.length ? '' : 'disabled'}>
								<i class="fa fa-filter me-1"></i> Add Join Filter (${(join.filters || []).length})
							</button>
						</div>
					</div>
					${joinFilterLogicHtml}
					${joinFiltersHtml}
				</div>`;
		});

		$container.html(html);

		datasetJoins.forEach((join, idx) => {
			const $card = $container.find(`.join-card[data-join-index="${idx}"]`);
			$card.find('.js-join-target').val(join.targetEntityKey);
			$card.find('.js-join-local-key').val(join.localKeyPath);
			if (join.foreignKeyPath) $card.find('.js-join-foreign-key').val(join.foreignKeyPath);
			if (join.orderByPath) $card.find('.js-join-orderby').val(join.orderByPath);

			initPageSelect2($card.find('.js-join-target'), 'Select target entity...');
			initPageSelect2($card.find('.js-join-local-key'), 'Local key...');
			initPageSelect2($card.find('.js-join-foreign-key'), 'Foreign key...');
			if (join.joinType === 'LeftLatest') {
				initPageSelect2($card.find('.js-join-orderby'), 'Select order column...');
			}
			$card.find('.js-jf-path').each(function () {
				initPageSelect2($(this), 'Filter field...');
			});
		});
	}

	function initPageSelect2($el, placeholder) {
		if (!$.fn.select2 || !$el.length) return;
		if ($el.hasClass('select2-hidden-accessible')) {
			$el.select2('destroy');
		}
		$el.select2({
			theme: 'bootstrap-5',
			placeholder: placeholder,
			width: '100%'
		});
	}

	function initModalSelect2($el, placeholder) {
		if (!$.fn.select2 || !$el.length) return;
		if ($el.hasClass('select2-hidden-accessible')) {
			$el.select2('destroy');
		}
		$el.select2({
			theme: 'bootstrap-5',
			placeholder: placeholder,
			width: '100%',
			dropdownParent: $('#jsonFieldModal')
		});
	}

	function buildGroupedRootOptions() {
		const byModule = {};
		domainRoots.forEach(r => {
			const mod = r.moduleName || 'Other';
			if (!byModule[mod]) byModule[mod] = [];
			byModule[mod].push(r);
		});

		let html = '';
		Object.keys(byModule).forEach(mod => {
			html += `<optgroup label="${escapeHtml(mod)}">`;
			byModule[mod].forEach(r => {
				html += `<option value="${escapeHtml(r.rootKey)}">${escapeHtml(r.displayName)} (${escapeHtml(r.rootKey)})</option>`;
			});
			html += '</optgroup>';
		});
		return html;
	}

	function buildLocalKeyOptions(currentJoinIndex) {
		let html = '<optgroup label="Root Entity">';
		currentCatalogFields
			.filter(f => !f.isComputed)
			.forEach(f => {
				html += `<option value="${escapeHtml(f.sourcePath)}">${escapeHtml(f.displayLabel)} (${escapeHtml(f.sourcePath)})</option>`;
			});
		html += '</optgroup>';

		for (let i = 0; i < currentJoinIndex; i++) {
			const upstream = datasetJoins[i];
			if (!upstream.alias || !upstream.targetEntityKey || upstream.joinType === 'LeftAggregate') continue;

			const upFields = (rootFieldsCache[upstream.targetEntityKey] || []).filter(f => !f.isComputed);
			if (!upFields.length) continue;

			html += `<optgroup label="Joined: ${escapeHtml(upstream.alias)}">`;
			upFields.forEach(f => {
				const fullPath = `${upstream.alias}.${f.sourcePath}`;
				html += `<option value="${escapeHtml(fullPath)}">${escapeHtml(upstream.alias)}.${escapeHtml(f.displayLabel)}</option>`;
			});
			html += '</optgroup>';
		}

		return html;
	}

	function getMergedCatalogFields() {
		const rootKey = $('#DomainRootSelect').val();
		const rootDescriptor = domainRoots.find(r => r.rootKey === rootKey);
		const baseGroupTitle = rootDescriptor
			? `Root: ${rootDescriptor.displayName}`
			: 'Base Entity';

		const merged = currentCatalogFields.map(f => ({
			...f,
			groupPath: f.groupPath || baseGroupTitle,
			joinAlias: null
		}));

		datasetJoins.forEach(join => {
			const alias = (join.alias || '').trim();
			if (!alias || !join.targetEntityKey) return;

			const targetFields = rootFieldsCache[join.targetEntityKey] || [];
			const targetRoot = domainRoots.find(r => r.rootKey === join.targetEntityKey);
			const targetTitle = targetRoot ? targetRoot.entityName : join.targetEntityKey;
			const groupHeader = `Joined: ${alias} (${targetTitle})`;

			if (join.joinType === 'LeftAggregate') {
				merged.push({
					sourcePath: `${alias}.$const:1`,
					suggestedKey: `${alias}_Count`,
					displayLabel: `${alias} — Row Count`,
					groupPath: groupHeader,
					dataType: 'number',
					recommendedRole: 'Metric',
					isComputed: false,
					joinAlias: alias
				});
			}

			targetFields
				.filter(f => !f.isComputed)
				.forEach(f => {
					merged.push({
						...f,
						sourcePath: `${alias}.${f.sourcePath}`,
						suggestedKey: `${alias}_${f.suggestedKey || f.sourcePath}`,
						displayLabel: `${alias} — ${f.displayLabel}`,
						groupPath: groupHeader,
						joinAlias: alias
					});
				});
		});

		return merged;
	}

	function fetchRootFieldsCached(rootKey, callback) {
		if (!rootKey) {
			callback([]);
			return;
		}
		if (rootFieldsCache[rootKey]) {
			callback(rootFieldsCache[rootKey]);
			return;
		}
		$.get(cfg.urls.getRootFields, { rootKey: rootKey }, function (res) {
			const fields = (res && res.success && res.data && res.data.availableFields) ? res.data.availableFields : [];
			rootFieldsCache[rootKey] = fields;
			callback(fields);
		});
	}

	function suggestUniqueAlias(targetRootKey, currentIdx) {
		const entityName = (targetRootKey.split('.').pop() || 'join').replace(/[^a-zA-Z0-9]/g, '');
		const shortBase = entityName.replace(/^[A-Z][a-z]+/, '').slice(0, 3).toLowerCase()
			|| entityName.slice(0, 3).toLowerCase()
			|| 'j';

		let candidate = shortBase;
		let counter = 2;
		while (datasetJoins.some((j, idx) => idx !== currentIdx && (j.alias || '').toLowerCase() === candidate.toLowerCase())) {
			candidate = `${shortBase}${counter++}`;
		}
		return candidate;
	}

	function findDefaultLocalKey(fields) {
		const idField = fields.find(f => !f.isComputed && /^id$/i.test(f.sourcePath));
		return idField ? idField.sourcePath : (fields.find(f => !f.isComputed)?.sourcePath || '');
	}

	function findDefaultForeignKey(targetFields, localKeyPath) {
		const nonComputed = targetFields.filter(f => !f.isComputed);
		const subjectId = nonComputed.find(f => /^subjectid$/i.test(f.sourcePath));
		if (subjectId) return subjectId.sourcePath;

		const appId = nonComputed.find(f => /^applicationid$/i.test(f.sourcePath));
		if (appId) return appId.sourcePath;

		const exactMatch = nonComputed.find(f => f.sourcePath.toLowerCase() === (localKeyPath.split('.').pop() || '').toLowerCase());
		return exactMatch ? exactMatch.sourcePath : '';
	}

	function findDefaultOrderByField(targetFields) {
		const candidates = ['StartedOn', 'CreatedOn', 'SubmittedOn', 'IssuedOn', 'PerformedOn', 'Id'];
		for (const name of candidates) {
			const match = targetFields.find(f => !f.isComputed && f.sourcePath.toLowerCase() === name.toLowerCase());
			if (match) return match.sourcePath;
		}
		return '';
	}

	function getJoinHintText(joinType) {
		switch (joinType) {
			case 'LeftAggregate':
				return 'Pre-aggregates 1:N child rows (e.g., SUM of payments) so parent rows are never duplicated.';
			case 'Inner':
				return 'Excludes root rows that have no matching record in the target entity.';
			default:
				return 'Attaches a single matching row (1:1 or N:1) via SQL LEFT JOIN / OUTER APPLY.';
		}
	}

	// =========================================================================
	// Lookup & JSON Virtual Field Helpers
	// =========================================================================
	function populateLookupEntityDropdown() {
		const $sel = $('#jfLookupEntity').empty().append('<option value="">Select lookup entity...</option>');
		$sel.append(buildGroupedRootOptions());
	}

	function loadLookupEntityProperties(rootKey, selectedKeyProp, selectedDisplayProp) {
		const $keySel = $('#jfLookupKeyProp').empty();
		const $dispSel = $('#jfLookupDisplayProp').empty();
		if (!rootKey) return;

		fetchRootFieldsCached(rootKey, function (fields) {
			const directFields = fields.filter(f => !f.isComputed && f.sourcePath && !f.sourcePath.includes('.'));

			directFields.forEach(f => {
				$keySel.append(`<option value="${escapeHtml(f.sourcePath)}">${escapeHtml(f.displayLabel)} (${escapeHtml(f.sourcePath)})</option>`);
				$dispSel.append(`<option value="${escapeHtml(f.sourcePath)}">${escapeHtml(f.displayLabel)} (${escapeHtml(f.sourcePath)})</option>`);
			});

			if (selectedKeyProp) {
				$keySel.val(selectedKeyProp);
			} else {
				const idField = directFields.find(f => /id$/i.test(f.sourcePath));
				if (idField) $keySel.val(idField.sourcePath);
			}

			if (selectedDisplayProp) {
				$dispSel.val(selectedDisplayProp);
			} else {
				const nameField = directFields.find(f => /name|title|label/i.test(f.sourcePath));
				if (nameField) $dispSel.val(nameField.sourcePath);
			}

			initModalSelect2($keySel, 'Select key property...');
			initModalSelect2($dispSel, 'Select display property...');
		});
	}

	function openJsonFieldModal(editIndex) {
		const isEdit = typeof editIndex === 'number' && !Number.isNaN(editIndex) && selectedFields[editIndex];
		const mergedFields = getMergedCatalogFields();

		if (!mergedFields.length) {
			notify('Please select a Domain Root Entity first.', 'warning');
			return;
		}

		const aggAliases = new Set(
			datasetJoins.filter(j => j.joinType === 'LeftAggregate').map(j => (j.alias || '').toLowerCase())
		);

		const stringColumns = mergedFields.filter(f =>
			!f.isComputed &&
			(f.dataType || '').toLowerCase() === 'string' &&
			!f.sourcePath.includes('$const:') &&
			(!f.joinAlias || !aggAliases.has(f.joinAlias.toLowerCase()))
		);

		if (!stringColumns.length) {
			notify('No string/JSON columns are available on the selected Domain Root or joined entities.', 'warning');
			return;
		}

		const $sel = $('#jfSourceColumn').empty();
		stringColumns.forEach(col => {
			const label = col.displayLabel
				? `${col.displayLabel} (${col.sourcePath})`
				: col.sourcePath;
			$sel.append($('<option>', { value: col.sourcePath, text: label }));
		});

		populateLookupEntityDropdown();

		if (isEdit) {
			const existing = selectedFields[editIndex];
			$('#jfEditIndex').val(editIndex);
			$('#jsonFieldModalTitle').text('Edit Virtual JSON Field');
			$('#btnConfirmAddJsonField').text('Update JSON Field');

			$sel.val(existing.sourcePath);
			$('#jfJsonPath').val(existing.jsonPath || '');
			$('#jfLabel').val(existing.label || '');
			$('#jfDataType').val(existing.dataType || 'string');
			$('#jfRole').val(existing.role || 'Dimension');

			if (existing.lookupEntityKey) {
				$('#jfEnableLookup').prop('checked', true);
				$('#jfLookupFieldsWrapper').removeClass('d-none');
				$('#jfLookupEntity').val(existing.lookupEntityKey);
				loadLookupEntityProperties(
					existing.lookupEntityKey,
					existing.lookupKeyProperty,
					existing.lookupDisplayProperty
				);
			} else {
				$('#jfEnableLookup').prop('checked', false);
				$('#jfLookupFieldsWrapper').addClass('d-none');
				$('#jfLookupEntity').val('');
				$('#jfLookupKeyProp').empty();
				$('#jfLookupDisplayProp').empty();
			}
		} else {
			$('#jfEditIndex').val('');
			$('#jsonFieldModalTitle').text('Add Virtual JSON Field');
			$('#btnConfirmAddJsonField').text('Add JSON Field');

			const defaultJsonCol = stringColumns.find(c => /json/i.test(c.sourcePath));
			if (defaultJsonCol) {
				$sel.val(defaultJsonCol.sourcePath);
			}

			$('#jfJsonPath').val('');
			$('#jfLabel').val('');
			$('#jfDataType').val('string');
			$('#jfRole').val('Dimension');

			$('#jfEnableLookup').prop('checked', false);
			$('#jfLookupFieldsWrapper').addClass('d-none');
			$('#jfLookupEntity').val('');
			$('#jfLookupKeyProp').empty();
			$('#jfLookupDisplayProp').empty();
		}

		initModalSelect2($sel, 'Select JSON column...');
		initModalSelect2($('#jfLookupEntity'), 'Select lookup entity...');
		const $discoveryRoot = $('#jfDiscoveryRoot').empty().append('<option value="">Select table...</option>');
		$discoveryRoot.append(buildGroupedRootOptions());
		initModalSelect2($discoveryRoot, 'Select table to inspect...');
		$('#jfDiscoveryColumn').empty().append('<option value="">Select string column...</option>').prop('disabled', true);
		$('#jfDiscoveryRow').empty().append('<option value="">Fetch rows first...</option>').prop('disabled', true);
		initModalSelect2($('#jfDiscoveryRow'), 'Fetch rows first...');
		$('#btnFetchJsonSchemaRows, #btnDiscoverJsonFields, #btnAddDiscoveredJsonFields').prop('disabled', true);
		$('#jfDiscoveredFields').empty();
		$('#jfDiscoveryMessage').text('Choose a registered table to inspect a JSON sample.');

		if (jsonModalInstance) jsonModalInstance.show();
	}

	function loadDiscoveryColumns(rootKey) {
		const $column = $('#jfDiscoveryColumn').empty().append('<option value="">Select string column...</option>');
		$('#jfDiscoveryRoot').val(rootKey || '').trigger('change.select2');
		$('#jfDiscoveredFields').empty();
		$('#btnAddDiscoveredJsonFields').prop('disabled', true);
		resetDiscoveryRows(rootKey ? 'Loading table columns...' : 'Choose a registered table to inspect a JSON sample.');
		if (!rootKey) {
			$column.prop('disabled', true);
			return;
		}

		fetchRootFieldsCached(rootKey, function (fields) {
			if ($('#jfDiscoveryRoot').val() !== rootKey) return;
			const stringFields = fields.filter(field => !field.isComputed
				&& Number(field.joinDepth || 0) === 0
				&& String(field.dataType || '').toLowerCase() === 'string'
				&& field.sourcePath && !String(field.sourcePath).includes('.'));
			stringFields.forEach(field => {
				$column.append($('<option>', {
					value: field.sourcePath,
					text: `${field.displayLabel || field.sourcePath} (${field.sourcePath})`
				}));
			});
			$column.prop('disabled', !stringFields.length);
			const preferred = stringFields.find(field => /schema|json|definition/i.test(field.sourcePath));
			if (preferred) $column.val(preferred.sourcePath);
			$('#btnFetchJsonSchemaRows').prop('disabled', !$column.val());
			$('#jfDiscoveryMessage').text(stringFields.length
				? 'Select a JSON column, then fetch available rows.'
				: 'This table has no direct string columns to inspect.');
		});
	}

	function resetDiscoveryRows(message) {
		$('#jfDiscoveryRow').empty().append($('<option>', { value: '', text: 'Fetch rows first...' })).prop('disabled', true);
		initModalSelect2($('#jfDiscoveryRow'), 'Fetch rows first...');
		$('#btnDiscoverJsonFields').prop('disabled', true);
		$('#jfDiscoveryMessage').text(message || '');
	}

	function fetchJsonSchemaRows() {
		const rootKey = $('#jfDiscoveryRoot').val();
		const sourcePath = $('#jfDiscoveryColumn').val();
		if (!rootKey || !sourcePath) return;

		const $button = $('#btnFetchJsonSchemaRows').prop('disabled', true).text('Loading...');
		resetDiscoveryRows('Fetching rows with JSON data...');
		$.get(cfg.urls.getJsonSamples, { rootKey, sourcePath })
			.done(res => {
				const rows = res?.success && Array.isArray(res.data) ? res.data : [];
				const $row = $('#jfDiscoveryRow').empty().append('<option value="">Select a form row...</option>');
				rows.forEach(item => $row.append($('<option>', { value: item.rowToken, text: item.label || 'Form row' })));
				$row.prop('disabled', !rows.length);
				initModalSelect2($row, rows.length ? 'Select a form row...' : 'No form rows found...');
				$('#jfDiscoveryMessage').text(rows.length
					? `${rows.length} rows loaded. Select one row to discover its fields.`
					: 'No rows with a JSON value were found.');
			})
			.fail(xhr => $('#jfDiscoveryMessage').text(xhr.responseJSON?.message || 'Unable to fetch schema rows.'))
			.always(() => {
				$button.text('Fetch rows').prop('disabled', !$('#jfDiscoveryColumn').val());
			});
	}

	function discoverJsonSchemaFields() {
		const request = {
			rootKey: $('#jfDiscoveryRoot').val(),
			sourcePath: $('#jfDiscoveryColumn').val(),
			rowToken: $('#jfDiscoveryRow').val()
		};
		if (!request.rootKey || !request.sourcePath || !request.rowToken) return;

		const $button = $('#btnDiscoverJsonFields').prop('disabled', true).text('Inspecting...');
		$('#jfDiscoveryMessage').text('Discovering fields from the selected JSON sample...');
		$.ajax({
			url: cfg.urls.discoverJsonFields,
			method: 'POST',
			contentType: 'application/json; charset=utf-8',
			data: JSON.stringify(request)
		}).done(res => {
			const fields = res?.success && Array.isArray(res.data) ? res.data : [];
			if (!fields.length) {
				$('#jfDiscoveredFields').empty();
				$('#jfDiscoveryMessage').text('No reportable fields were found in this JSON sample.');
				return;
			}

			const rowsHtml = fields.map((field, index) => `
				<label class="list-group-item d-flex align-items-start gap-2 py-2">
					<input class="form-check-input mt-1 js-discovered-json-field" type="checkbox" value="${index}" checked>
					<span class="flex-grow-1"><span class="fw-semibold">${escapeHtml(field.label || field.name)}</span>
					<small class="d-block text-muted"><code>${escapeHtml(field.jsonPath)}</code> · ${escapeHtml(field.dataType)}</small></span>
				</label>`).join('');
			$('#jfDiscoveredFields').html(`<div class="d-flex justify-content-between align-items-center mb-1"><span class="small fw-semibold">Discovered fields (${fields.length})</span><button type="button" class="btn btn-link btn-sm p-0 js-toggle-discovered-fields">Unselect all</button></div><div class="list-group small">${rowsHtml}</div>`);
			$('#jfDiscoveredFields').data('fields', fields);
			$('#btnAddDiscoveredJsonFields').prop('disabled', false);
			$('#jfDiscoveryMessage').text('Uncheck fields you do not need, then add the selected fields.');
		})
		.fail(xhr => $('#jfDiscoveryMessage').text(xhr.responseJSON?.message || 'Unable to inspect this JSON sample.'))
		.always(() => $button.text('Discover fields').prop('disabled', !$('#jfDiscoveryRow').val()));
	}

	function addDiscoveredJsonFields() {
		const sourcePath = ($('#jfSourceColumn').val() || '').trim();
		if (!sourcePath) {
			notify('Select the dataset Source JSON Column above before adding discovered fields.', 'warning');
			return;
		}

		const fields = $('#jfDiscoveredFields').data('fields') || [];
		const selected = $('#jfDiscoveredFields .js-discovered-json-field:checked').map((_, el) => fields[Number(el.value)]).get();
		let added = 0;
		let skipped = 0;
		selected.forEach(field => {
			const exists = selectedFields.some(item => item.sourcePath.toLowerCase() === sourcePath.toLowerCase()
				&& String(item.jsonPath || '').toLowerCase() === String(field.jsonPath).toLowerCase());
			if (exists) { skipped++; return; }

			const dataType = field.dataType || 'string';
			const role = field.role || (dataType === 'date' ? 'Date' : dataType === 'number' ? 'Metric' : 'Dimension');
			if (!checkSlotCapacity(role)) { skipped++; return; }
			selectedFields.push({
				key: buildUniqueFieldKey(buildJsonSuggestedKey(sourcePath, field.jsonPath)),
				label: field.label || field.name || toTitleCaseLabel(field.jsonPath),
				sourcePath,
				jsonPath: field.jsonPath,
				dataType,
				role,
				aggregateFunction: null,
				lookupEntityKey: null,
				lookupKeyProperty: null,
				lookupDisplayProperty: null,
				expressionKind: 'None',
				formula: null,
				formatString: null
			});
			added++;
		});

		renderSelectedFields();
		$('#jfDiscoveryMessage').text(`${added} field${added === 1 ? '' : 's'} added${skipped ? `; ${skipped} skipped because they already exist or a slot limit was reached` : ''}. You can edit them in Selected Dataset Columns.`);
	}

	function addJsonVirtualField() {
		const editIndexRaw = $('#jfEditIndex').val();
		const isEdit = editIndexRaw !== '';
		const editIndex = isEdit ? Number(editIndexRaw) : -1;

		const sourcePath = ($('#jfSourceColumn').val() || '').trim();
		const normalizedPath = normalizeJsonPath($('#jfJsonPath').val());
		const label = ($('#jfLabel').val() || '').trim() || toTitleCaseLabel(normalizedPath);
		const dataType = $('#jfDataType').val() || 'string';
		const roleName = $('#jfRole').val() || 'Dimension';

		const useLookup = $('#jfEnableLookup').is(':checked');
		const lookupEntityKey = useLookup ? ($('#jfLookupEntity').val() || null) : null;
		const lookupKeyProperty = useLookup ? ($('#jfLookupKeyProp').val() || null) : null;
		const lookupDisplayProperty = useLookup ? ($('#jfLookupDisplayProp').val() || null) : null;

		if (!sourcePath) {
			notify('Source JSON column is required.', 'warning');
			return;
		}
		if (!normalizedPath || normalizedPath === '$.') {
			notify('Please enter a valid JSON path (e.g., $.gender).', 'warning');
			return;
		}
		if (useLookup && (!lookupEntityKey || !lookupKeyProperty || !lookupDisplayProperty)) {
			notify('Please select the Lookup Entity, Key Property, and Display Property.', 'warning');
			return;
		}

		const duplicatePath = selectedFields.some((f, idx) =>
			idx !== editIndex &&
			f.sourcePath.toLowerCase() === sourcePath.toLowerCase() &&
			(f.jsonPath || '').toLowerCase() === normalizedPath.toLowerCase()
		);
		if (duplicatePath) {
			notify(`A field for '${sourcePath}' -> '${normalizedPath}' has already been added.`, 'warning');
			return;
		}

		if (isEdit) {
			const existing = selectedFields[editIndex];
			const previousRole = existing.role;
			existing.role = roleName;

			if (!checkSlotCapacity(roleName, true)) {
				existing.role = previousRole;
				notify(`Maximum slot capacity reached for ${roleName} fields.`, 'warning');
				return;
			}

			existing.label = label;
			existing.sourcePath = sourcePath;
			existing.jsonPath = normalizedPath;
			existing.dataType = dataType;
			existing.lookupEntityKey = lookupEntityKey;
			existing.lookupKeyProperty = lookupKeyProperty;
			existing.lookupDisplayProperty = lookupDisplayProperty;
		} else {
			if (!checkSlotCapacity(roleName)) {
				notify(`Maximum slot capacity reached for ${roleName} fields.`, 'warning');
				return;
			}

			const baseKey = buildJsonSuggestedKey(sourcePath, normalizedPath);
			const uniqueKey = buildUniqueFieldKey(baseKey);

			selectedFields.push({
				key: uniqueKey,
				label: label,
				sourcePath: sourcePath,
				jsonPath: normalizedPath,
				dataType: dataType,
				role: roleName,
				aggregateFunction: null,
				lookupEntityKey: lookupEntityKey,
				lookupKeyProperty: lookupKeyProperty,
				lookupDisplayProperty: lookupDisplayProperty,
				expressionKind: 'None',
				formula: null,
				formatString: null
			});
		}

		renderSelectedFields();
		if (jsonModalInstance) jsonModalInstance.hide();
	}

	function normalizeJsonPath(rawPath) {
		const trimmed = (rawPath || '').trim();
		if (!trimmed) return '';
		if (trimmed.startsWith('$.') || trimmed.startsWith('$[')) {
			return trimmed;
		}
		return '$.' + trimmed.replace(/^[\$\.]+/, '');
	}

	function buildJsonSuggestedKey(sourcePath, jsonPath) {
		const cleanSource = sourcePath
			.replace(/\./g, '_')
			.replace(/[^a-zA-Z0-9]+/g, '_');

		const cleanJson = jsonPath
			.replace(/^\$\.?/, '')
			.replace(/[^a-zA-Z0-9]+/g, '_')
			.replace(/^_+|_+$/g, '');

		return `${cleanSource}_${cleanJson || 'json'}`;
	}

	function buildUniqueFieldKey(baseKey) {
		let candidate = baseKey || 'Field';
		let counter = 2;
		while (selectedFields.some(f => f.key.toLowerCase() === candidate.toLowerCase())) {
			candidate = `${baseKey}${counter++}`;
		}
		return candidate;
	}

	function toTitleCaseLabel(rawName) {
		return (rawName || '')
			.replace(/^\$\.?/, '')
			.split('.').pop()
			.replace(/([a-z0-9])([A-Z])/g, '$1 $2')
			.replace(/[_-]+/g, ' ')
			.replace(/\b\w/g, c => c.toUpperCase())
			.trim();
	}

	// =========================================================================
	// Domain Roots, Page Hydration & Rendering
	// =========================================================================
	function loadDomainRoots(onLoaded) {
		$.get(cfg.urls.getRoots, function (res) {
			if (res && res.success) {
				domainRoots = res.data || [];
				const $sel = $('#DomainRootSelect');
				$sel.empty().append('<option value="">Select domain root...</option>');
				$sel.append(buildGroupedRootOptions());
				initPageSelect2($sel, 'Select domain root...');
			}
			if (typeof onLoaded === 'function') onLoaded();
		});
	}

	function loadRootFields(rootKey, onLoaded) {
		$('#catalogFieldTree').html('<div class="text-center py-4 text-muted small">Loading metadata...</div>');
		fetchRootFieldsCached(rootKey, function (fields) {
			currentCatalogFields = fields;
			renderCatalogTree($('#catalogFieldSearch').val());
			renderJoins();
			renderBaseFilters();
			if (typeof onLoaded === 'function') onLoaded();
		});
	}

	function loadDatasetForEdit(id) {
		$.get(cfg.urls.getById, { id: id }, function (res) {
			if (!res || !res.success || !res.data) {
				notify(res?.message || 'Unable to load dataset.', 'error');
				return;
			}

			const ds = res.data;
			expandedCatalogGroups.clear();
			$('#datasetEditorTitle').text(`Edit Dataset — ${ds.displayName}`);
			$('#DatasetDefinitionID').val(ds.datasetDefinitionID);
			$('#DatasetDisplayName').val(ds.displayName);
			$('#DatasetKey').val(ds.datasetKey);
			$('#DatasetDescription').val(ds.description || '');
			$('#DomainRootSelect').val(ds.domainRootKey).trigger('change.select2');
			$('#catalogFieldSearch').val('');
			$('#datasetPreviewSection').addClass('d-none');

			datasetJoins = (ds.joins || []).map(j => ({
				alias: j.alias || '',
				targetEntityKey: j.targetEntityKey || '',
				joinType: normalizeJoinType(j.joinType),
				localKeyPath: j.localKeyPath || '',
				foreignKeyPath: j.foreignKeyPath || '',
				orderByPath: j.orderByPath || '',
				orderDirection: normalizeSortDir(j.orderDirection),
				filterLogic: String(j.filterLogic || 'And').toLowerCase() === 'or' ? 'Or' : 'And',
				filters: (j.filters || []).map(f => ({
					sourcePath: f.sourcePath,
					operator: normalizeOperator(f.operator),
					value: f.value
				}))
			}));

			selectedFields = (ds.fields || []).map(f => ({
				key: f.key,
				label: f.label,
				sourcePath: f.sourcePath,
				jsonPath: f.jsonPath || null,
				dataType: f.dataType,
				role: f.role,
				aggregateFunction: normalizeAggregateFn(f.aggregateFunction),
				lookupEntityKey: f.lookupEntityKey || null,
				lookupKeyProperty: f.lookupKeyProperty || null,
				lookupDisplayProperty: f.lookupDisplayProperty || null,
				expressionKind: normalizeExpressionKind(f.expressionKind),
				formula: f.formula || null,
				formatString: f.formatString || null
			}));

			baseFilters = (ds.baseFilters || []).map(bf => ({
				sourcePath: bf.sourcePath,
				operator: normalizeOperator(bf.operator),
				value: bf.value
			}));

			const uniqueJoinTargets = [...new Set(datasetJoins.map(j => j.targetEntityKey).filter(Boolean))];
			let pending = 1 + uniqueJoinTargets.length;

			function onAllMetadataLoaded() {
				pending--;
				if (pending > 0) return;

				renderJoins();
				renderCatalogTree('');
				renderSelectedFields();
				renderBaseFilters();
				isDirty = false;
			}

			fetchRootFieldsCached(ds.domainRootKey, function (fields) {
				currentCatalogFields = fields;
				onAllMetadataLoaded();
			});

			uniqueJoinTargets.forEach(targetKey => {
				fetchRootFieldsCached(targetKey, function () {
					onAllMetadataLoaded();
				});
			});
		});
	}

	function renderCatalogTree(searchTerm) {
		const $tree = $('#catalogFieldTree');
		const mergedFields = getMergedCatalogFields();
		$('#catalogFieldCountBadge').text(`${mergedFields.length} fields`);

		if (!mergedFields.length) {
			$tree.html('<div class="text-center text-muted py-5 small">Select a <strong>Domain Root Entity</strong> above to browse fields.</div>');
			return;
		}

		const term = (searchTerm || '').trim().toLowerCase();
		const filtered = term
			? mergedFields.filter(f =>
				(f.displayLabel || '').toLowerCase().includes(term) ||
				(f.sourcePath || '').toLowerCase().includes(term) ||
				(f.groupPath || '').toLowerCase().includes(term))
			: mergedFields;

		if (!filtered.length) {
			$tree.html('<div class="text-center text-muted py-4 small">No matching fields found.</div>');
			return;
		}

		const groups = {};
		filtered.forEach(f => {
			const g = f.groupPath || 'Base Entity';
			if (!groups[g]) groups[g] = [];
			groups[g].push(f);
		});

		let html = '';
		Object.keys(groups).forEach((groupName, gIdx) => {
			const items = groups[groupName];
			const isJoinedGroup = groupName.startsWith('Joined:');
			const collapseId = `catalogGroupBody_${gIdx}`;
			const isExpanded = Boolean(term) || expandedCatalogGroups.has(groupName);
			const addedInGroup = items.filter(f => selectedFields.some(sf => sf.sourcePath === f.sourcePath && !sf.jsonPath && (!sf.expressionKind || sf.expressionKind === 'None'))).length;

			const typeBadge = isJoinedGroup
				? '<span class="badge bg-label-info ms-1" style="font-size: 0.65rem;">JOIN</span>'
				: '<span class="badge bg-label-primary ms-1" style="font-size: 0.65rem;">ROOT</span>';

			const addedBadge = addedInGroup > 0
				? `<span class="badge bg-success-subtle text-success me-1" style="font-size: 0.68rem;">${addedInGroup} selected</span>`
				: '';

			html += `
				<div class="border rounded mb-2 overflow-hidden">
					<div class="d-flex justify-content-between align-items-center px-2 py-2 bg-light js-toggle-catalog-group"
						 data-bs-toggle="collapse"
						 data-bs-target="#${collapseId}"
						 aria-expanded="${isExpanded ? 'true' : 'false'}"
						 aria-controls="${collapseId}">
						<div class="d-flex align-items-center text-truncate me-2">
							<i class="fa fa-chevron-down js-group-chevron text-muted me-2" style="font-size: 0.7rem;"></i>
							<span class="small fw-semibold text-truncate ${isJoinedGroup ? 'text-info' : 'text-primary'}" title="${escapeHtml(groupName)}">
								${escapeHtml(groupName)}
							</span>
							${typeBadge}
						</div>
						<div class="d-flex align-items-center flex-shrink-0">
							${addedBadge}
							<span class="badge bg-secondary-subtle text-secondary" style="font-size: 0.68rem;">${items.length}</span>
						</div>
					</div>
					<div id="${collapseId}" class="collapse ${isExpanded ? 'show' : ''}" data-group-name="${escapeHtml(groupName)}">`;

			items.forEach(f => {
				const isAdded = selectedFields.some(sf => sf.sourcePath === f.sourcePath && !sf.jsonPath && (!sf.expressionKind || sf.expressionKind === 'None'));
				const roleBadge = mapRoleEnum(f.recommendedRole) === 'Metric'
					? '<span class="badge bg-primary ms-1">Metric</span>'
					: mapRoleEnum(f.recommendedRole) === 'Date'
						? '<span class="badge bg-warning ms-1">Date</span>'
						: '';

				html += `
						<div class="d-flex justify-content-between align-items-center px-2 py-1 border-top small bg-white">
							<div class="text-truncate me-2" title="${escapeHtml(f.sourcePath)}">
								<div class="fw-medium">${escapeHtml(f.displayLabel)} ${roleBadge}</div>
								<div class="text-muted" style="font-size: 0.72rem;"><code>${escapeHtml(f.sourcePath)}</code></div>
							</div>
							<button type="button"
									class="btn btn-sm ${isAdded ? 'btn-success disabled' : 'btn-outline-primary'} js-add-catalog-field"
									data-path="${escapeHtml(f.sourcePath)}"
									${isAdded ? 'disabled' : ''}>
								<i class="fa ${isAdded ? 'fa-check' : 'fa-plus'}"></i>
							</button>
						</div>`;
			});

			html += `
					</div>
				</div>`;
		});

		$tree.html(html);
	}

	function renderSelectedFields() {
		const $tbody = $('#selectedFieldsBody');
		if (!selectedFields.length) {
			$tbody.html(`<tr id="emptySelectedRow">
				<td colspan="6" class="text-center text-muted py-4 small">
					Click <strong>+</strong> on any field on the left, or use <strong>Add JSON Field</strong> / <strong>Add Calculated Field</strong>.
				</td>
			</tr>`);
			updateSlotCounters();
			return;
		}

		const aggAliasSet = new Set(
			datasetJoins.filter(j => j.joinType === 'LeftAggregate').map(j => (j.alias || '').toLowerCase())
		);

		let html = '';
		selectedFields.forEach((f, idx) => {
			let jsonPathCell = '<span class="text-muted">—</span>';
			let editBtn = '';
			let sourceCellHtml = `<div class="text-truncate"><code>${escapeHtml(f.sourcePath)}</code></div>`;
			const isFormula = f.expressionKind && f.expressionKind !== 'None';

			if (isFormula) {
				const fmtTag = f.formatString ? ` <span class="text-muted" style="font-size: 0.68rem;">(${escapeHtml(f.formatString)})</span>` : '';
				sourceCellHtml = `<span class="badge bg-label-warning" style="font-size: 0.65rem;">FORMULA</span>${fmtTag}`;
				jsonPathCell = `<code class="text-success" title="${escapeHtml(f.formula || '')}">${escapeHtml(f.formula || '')}</code>`;
				editBtn = `<button type="button" class="btn btn-sm btn-outline-secondary js-edit-formula-field me-1" data-index="${idx}" title="Edit Calculated Field">
					<i class="fa fa-pen"></i>
				</button>`;
			} else if (f.jsonPath) {
				const lookupTag = f.lookupEntityKey
					? `<div class="text-muted" style="font-size: 0.7rem;" title="${escapeHtml(f.lookupEntityKey)}.${escapeHtml(f.lookupDisplayProperty || '')}"><i class="bx bx-link-alt"></i> ${escapeHtml(f.lookupEntityKey)}</div>`
					: '';
				jsonPathCell = `<code class="text-primary">${escapeHtml(f.jsonPath)}</code>${lookupTag}`;
				editBtn = `<button type="button" class="btn btn-sm btn-outline-secondary js-edit-json-field me-1" data-index="${idx}" title="Edit JSON / Lookup config">
					<i class="fa fa-pen"></i>
				</button>`;
			}

			const prefix = !isFormula && f.sourcePath.includes('.') ? f.sourcePath.split('.')[0].toLowerCase() : '';
			const isAggField = prefix && aggAliasSet.has(prefix);
			let aggSelectorHtml = '';

			if (isAggField) {
				const currentAgg = f.aggregateFunction || 'Count';
				f.aggregateFunction = currentAgg;
				const aggOpts = AGGREGATE_FUNCTIONS
					.map(a => `<option value="${a.value}" ${a.value === currentAgg ? 'selected' : ''}>${escapeHtml(a.label)}</option>`)
					.join('');

				aggSelectorHtml = `
					<select class="form-select form-select-sm mt-1 js-field-agg" data-index="${idx}" title="Aggregate Function">
						${aggOpts}
					</select>`;
			}

			html += `<tr>
				<td><input type="text" class="form-control form-control-sm js-field-key" data-index="${idx}" value="${escapeHtml(f.key)}" /></td>
				<td><input type="text" class="form-control form-control-sm js-field-label" data-index="${idx}" value="${escapeHtml(f.label)}" /></td>
				<td>
					<select class="form-select form-select-sm js-field-role" data-index="${idx}">
						<option value="Dimension" ${f.role === 'Dimension' ? 'selected' : ''}>Dimension</option>
						<option value="Metric" ${f.role === 'Metric' ? 'selected' : ''}>Metric</option>
						<option value="Date" ${f.role === 'Date' ? 'selected' : ''}>Date</option>
					</select>
				</td>
				<td class="small text-muted" style="max-width: 165px;" title="${escapeHtml(isFormula ? (f.formula || '') : f.sourcePath)}">
					${sourceCellHtml}
					${aggSelectorHtml}
				</td>
				<td class="small text-truncate" style="max-width: 150px;" title="${escapeHtml(isFormula ? (f.formula || '') : (f.jsonPath || ''))}">
					${jsonPathCell}
				</td>
				<td class="text-end text-nowrap">
					${editBtn}<button type="button" class="btn btn-sm btn-outline-danger js-remove-selected-field" data-index="${idx}" title="Remove">
						<i class="fa fa-x"></i>
					</button>
				</td>
			</tr>`;
		});

		$tbody.html(html);
		updateSlotCounters();
	}

	function renderBaseFilters() {
		const $container = $('#baseFiltersContainer');
		if (!baseFilters.length) {
			$container.html('<div class="text-muted small px-2 py-1">No base filters configured. All rows from the root entity will be included.</div>');
			return;
		}

		const aggAliases = new Set(
			datasetJoins.filter(j => j.joinType === 'LeftAggregate').map(j => (j.alias || '').toLowerCase())
		);

		const pathOptions = getMergedCatalogFields()
			.filter(f => !f.isComputed && (!f.joinAlias || !aggAliases.has(f.joinAlias.toLowerCase())))
			.map(f => `<option value="${escapeHtml(f.sourcePath)}">${escapeHtml(f.displayLabel)} (${escapeHtml(f.sourcePath)})</option>`)
			.join('');

		let html = '';
		baseFilters.forEach((bf, idx) => {
			const opMeta = FILTER_OPERATORS.find(o => o.value.toLowerCase() === String(bf.operator || 'Eq').toLowerCase()) || FILTER_OPERATORS[0];
			const opOptions = FILTER_OPERATORS
				.map(o => `<option value="${o.value}" ${o.value === opMeta.value ? 'selected' : ''}>${escapeHtml(o.label)}</option>`)
				.join('');

			html += `<div class="row g-2 align-items-center mb-2">
				<div class="col-md-5">
					<select class="form-select form-select-sm js-bf-path" data-index="${idx}">${pathOptions}</select>
				</div>
				<div class="col-md-3">
					<select class="form-select form-select-sm js-bf-op" data-index="${idx}">
						${opOptions}
					</select>
				</div>
				<div class="col-md-3">
					<input type="text" class="form-control form-control-sm js-bf-val" data-index="${idx}"
						value="${escapeHtml(bf.value ?? '')}"
						placeholder="${opMeta.needsValue ? 'Value...' : 'No value needed'}"
						${opMeta.needsValue ? '' : 'disabled'} />
				</div>
				<div class="col-md-1 text-end">
					<button type="button" class="btn btn-sm btn-outline-danger js-remove-base-filter" data-index="${idx}">
						<i class="fas fa-trash"></i>
					</button>
				</div>
			</div>`;
		});

		$container.html(html);
		baseFilters.forEach((bf, idx) => {
			const $pathSel = $container.find(`.js-bf-path[data-index="${idx}"]`);
			$pathSel.val(bf.sourcePath);
			initPageSelect2($pathSel, 'Select field...');
		});
	}

	function validateJoinsBeforeSubmit() {
		const seenAliases = new Set();
		for (let i = 0; i < datasetJoins.length; i++) {
			const j = datasetJoins[i];
			const alias = (j.alias || '').trim();
			if (!alias) {
				notify(`Join #${i + 1}: Alias is required.`, 'warning');
				return false;
			}
			if (seenAliases.has(alias.toLowerCase())) {
				notify(`Duplicate join alias '${alias}'.`, 'warning');
				return false;
			}
			seenAliases.add(alias.toLowerCase());

			if (!j.targetEntityKey) {
				notify(`Join '${alias}': Target Entity is required.`, 'warning');
				return false;
			}
			if (!j.localKeyPath) {
				notify(`Join '${alias}': Local Key is required.`, 'warning');
				return false;
			}
			if (!j.foreignKeyPath) {
				notify(`Join '${alias}': Foreign Key is required.`, 'warning');
				return false;
			}
			if (j.joinType === 'LeftLatest' && !j.orderByPath) {
				notify(`Join '${alias}' (Left Latest): Order By column is required.`, 'warning');
				return false;
			}
		}
		return true;
	}

	function buildPayload() {
		const idVal = $('#DatasetDefinitionID').val();
		return {
			datasetDefinitionID: idVal ? Number(idVal) : null,
			datasetKey: $('#DatasetKey').val().trim(),
			displayName: $('#DatasetDisplayName').val().trim(),
			description: $('#DatasetDescription').val().trim() || null,
			domainRootKey: $('#DomainRootSelect').val(),
			joins: datasetJoins.map(j => ({
				alias: (j.alias || '').trim(),
				targetEntityKey: j.targetEntityKey,
				joinType: j.joinType,
				localKeyPath: j.localKeyPath,
				foreignKeyPath: j.foreignKeyPath,
				orderByPath: j.joinType === 'LeftLatest' ? (j.orderByPath || null) : null,
				orderDirection: j.orderDirection || 'Desc',
				filterLogic: j.filterLogic === 'Or' ? 'Or' : 'And',
				filters: (j.filters || [])
					.filter(f => f.sourcePath)
					.map(f => ({
						sourcePath: f.sourcePath,
						operator: f.operator,
						value: (f.operator === 'IsNull' || f.operator === 'IsNotNull') ? null : (f.value ?? '')
					}))
			})),
			fields: selectedFields.map(f => ({
				key: f.key,
				label: f.label,
				sourcePath: f.expressionKind && f.expressionKind !== 'None' ? '$formula' : f.sourcePath,
				jsonPath: f.jsonPath || null,
				dataType: f.dataType,
				role: f.role,
				aggregateFunction: f.aggregateFunction || null,
				lookupEntityKey: f.lookupEntityKey || null,
				lookupKeyProperty: f.lookupKeyProperty || null,
				lookupDisplayProperty: f.lookupDisplayProperty || null,
				expressionKind: f.expressionKind || 'None',
				formula: f.formula || null,
				formatString: f.formatString || null
			})),
			baseFilters: baseFilters
				.filter(bf => bf.sourcePath)
				.map(bf => ({
					sourcePath: bf.sourcePath,
					operator: bf.operator,
					value: (bf.operator === 'IsNull' || bf.operator === 'IsNotNull') ? null : (bf.value ?? '')
				})),
			isActive: true
		};
	}

	function validateAndBuildPayload() {
		if (!validateJoinsBeforeSubmit()) return null;

		const payload = buildPayload();
		if (!payload.displayName) {
			notify('Display Name is required.', 'warning');
			$('#DatasetDisplayName').focus();
			return null;
		}
		if (!payload.datasetKey) {
			notify('Dataset Key is required.', 'warning');
			$('#DatasetKey').focus();
			return null;
		}
		if (!payload.domainRootKey) {
			notify('Domain Root Entity is required.', 'warning');
			return null;
		}
		if (!payload.fields.length) {
			notify('Select at least one field for this dataset.', 'warning');
			return null;
		}

		for (let i = 0; i < payload.fields.length; i++) {
			const f = payload.fields[i];
			if (!f.key || !f.label) {
				notify(`Field #${i + 1}: Field Key and Header Label are required.`, 'warning');
				return null;
			}
		}

		return payload;
	}

	function extractAjaxErrorMessage(xhr, fallbackMsg) {
		const res = xhr?.responseJSON;
		if (!res) return fallbackMsg;
		if (res.message) return res.message;
		if (res.errors && typeof res.errors === 'object') {
			const firstKey = Object.keys(res.errors)[0];
			if (firstKey && Array.isArray(res.errors[firstKey]) && res.errors[firstKey].length) {
				return res.errors[firstKey][0];
			}
		}
		return res.title || fallbackMsg;
	}

	function previewDataset() {
		const payload = validateAndBuildPayload();
		if (!payload) return;

		const $btn = $('#btnPreviewDataset')
			.prop('disabled', true)
			.html('<span class="spinner-border spinner-border-sm me-1"></span> Running...');

		$.ajax({
			url: cfg.urls.preview,
			type: 'POST',
			contentType: 'application/json',
			data: JSON.stringify(payload),
			success: function (res) {
				$btn.prop('disabled', false).html('<i class="fa fa-circle-play me-1"></i> Preview Top 10 Rows');
				if (!res || !res.success) {
					notify(res?.message || 'Preview failed.', 'error');
					return;
				}
				renderPreviewTable(res.data || []);
			},
			error: function (xhr) {
				$btn.prop('disabled', false).html('<i class="fa fa-circle-play me-1"></i> Preview Top 10 Rows');
				notify(extractAjaxErrorMessage(xhr, 'Error executing preview query.'), 'error');
			}
		});
	}

	function formatPreviewValue(val, formatString) {
		if (val === null || val === undefined) {
			return '<span class="text-muted">NULL</span>';
		}
		if (formatString && typeof val === 'number') {
			if (formatString === '0.00%') {
				return `${val.toFixed(2)}%`;
			}
			if (formatString === '#,##0.00') {
				return val.toLocaleString(undefined, { minimumFractionDigits: 2, maximumFractionDigits: 2 });
			}
			if (formatString === '#,##0') {
				return Math.round(val).toLocaleString();
			}
			if (formatString === "0 'days'") {
				return `${Math.round(val)} days`;
			}
		}
		return escapeHtml(String(val));
	}

	function renderPreviewTable(rows) {
		const $section = $('#datasetPreviewSection').removeClass('d-none');
		const $thead = $('#datasetPreviewTable thead').empty();
		const $tbody = $('#datasetPreviewTable tbody').empty();

		$thead.append('<tr>' + selectedFields.map(f => `<th>${escapeHtml(f.key)}</th>`).join('') + '</tr>');

		if (!rows.length) {
			$tbody.append(`<tr><td colspan="${selectedFields.length}" class="text-center text-muted py-3">Query executed successfully, 0 rows returned.</td></tr>`);
		} else {
			rows.forEach(r => {
				const cells = selectedFields.map(f => {
					const c = f.key;
					const val = r[c] !== undefined ? r[c] : r[c.charAt(0).toLowerCase() + c.slice(1)];
					return `<td>${formatPreviewValue(val, f.formatString)}</td>`;
				}).join('');
				$tbody.append(`<tr>${cells}</tr>`);
			});
		}

		$section[0]?.scrollIntoView({ behavior: 'smooth', block: 'nearest' });
	}

	function saveDataset() {
		const payload = validateAndBuildPayload();
		if (!payload) return;

		const $btn = $('#btnSaveDataset').prop('disabled', true);

		$.ajax({
			url: cfg.urls.save,
			type: 'POST',
			contentType: 'application/json',
			data: JSON.stringify(payload),
			success: function (res) {
				$btn.prop('disabled', false);
				if (!res || !res.success) {
					notify(res?.message || 'Save failed.', 'error');
					return;
				}
				isDirty = false;
				isSubmitting = true;
				notifyOpenerAndClose();
			},
			error: function (xhr) {
				$btn.prop('disabled', false);
				notify(extractAjaxErrorMessage(xhr, 'Error saving dataset.'), 'error');
			}
		});
	}

	function notifyOpenerAndClose() {
		try {
			if (window.opener && !window.opener.closed) {
				if (typeof window.opener.reloadDatasetAdminList === 'function') {
					window.opener.reloadDatasetAdminList();
				} else {
					window.opener.location.reload();
				}
			}
		} catch (e) {
			// Ignore cross-origin opener access errors
		}
		closeEditorTab();
	}

	function closeEditorTab() {
		window.close();
		setTimeout(function () {
			if (!window.closed) {
				window.location.href = cfg.urls.index;
			}
		}, 150);
	}

	function updateSlotCounters() {
		const dim = selectedFields.filter(f => f.role === 'Dimension').length;
		const met = selectedFields.filter(f => f.role === 'Metric').length;
		const dt = selectedFields.filter(f => f.role === 'Date').length;

		$('#slotCounterDim').text(`Dim: ${dim}/24`);
		$('#slotCounterMet').text(`Metric: ${met}/12`);
		$('#slotCounterDate').text(`Date: ${dt}/4`);
	}

	function checkSlotCapacity(role, alreadyIncluded) {
		const count = selectedFields.filter(f => f.role === role).length + (alreadyIncluded ? 0 : 1);
		if (role === 'Metric') return count <= 12;
		if (role === 'Date') return count <= 4;
		return count <= 24;
	}

	function mapRoleEnum(roleVal) {
		if (roleVal === 2 || String(roleVal).toLowerCase() === 'metric') return 'Metric';
		if (roleVal === 3 || String(roleVal).toLowerCase() === 'date') return 'Date';
		return 'Dimension';
	}

	function normalizeJoinType(val) {
		const map = { 1: 'Left', 2: 'Inner', 3: 'LeftLatest', 4: 'LeftAggregate' };
		return map[val] || String(val || 'Left');
	}

	function normalizeSortDir(val) {
		if (val === 1 || String(val).toLowerCase() === 'asc') return 'Asc';
		return 'Desc';
	}

	function normalizeOperator(val) {
		const map = {
			1: 'Eq', 2: 'Neq', 3: 'Gt', 4: 'Gte', 5: 'Lt', 6: 'Lte',
			7: 'Contains', 8: 'IsNull', 9: 'IsNotNull',
			eq: 'Eq', neq: 'Neq', gt: 'Gt', gte: 'Gte', lt: 'Lt', lte: 'Lte',
			contains: 'Contains', isnull: 'IsNull', isnotnull: 'IsNotNull'
		};
		return map[val] || map[String(val).toLowerCase()] || 'Eq';
	}

	function normalizeAggregateFn(val) {
		if (!val) return null;
		const map = { 1: 'Count', 2: 'DistinctCount', 3: 'Sum', 4: 'Average', 5: 'Min', 6: 'Max' };
		return map[val] || String(val);
	}

	function normalizeExpressionKind(val) {
		if (!val) return 'None';
		const map = { 0: 'None', 1: 'RowFormula', none: 'None', rowformula: 'RowFormula' };
		return map[val] || map[String(val).toLowerCase()] || 'None';
	}

	function escapeHtml(str) {
		return String(str ?? '')
			.replace(/&/g, '&amp;')
			.replace(/</g, '&lt;')
			.replace(/>/g, '&gt;')
			.replace(/"/g, '&quot;')
			.replace(/'/g, '&#39;');
	}
})(jQuery);
