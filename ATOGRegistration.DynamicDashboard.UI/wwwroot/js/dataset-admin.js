(function ($) {
	'use strict';

	const $page = $('#datasetAdmin');
	if (!$page.length) return;

	const cfg = {
		urls: {
			getAll: $page.data('get-all-url'),
			setActive: $page.data('active-url'),
			deleteUrl: $page.data('delete-url')
		}
	};

	$(document).ready(function () {
		bindEvents();
		window.reloadDatasetAdminList = reloadDatasetList;
	});

	function bindEvents() {
		$(document).on('click', 'a.js-open-dataset-editor', function (event) {
			if ((event.which && event.which !== 1) || event.ctrlKey || event.metaKey || event.shiftKey || event.altKey) return;
			event.preventDefault();
			openEditorWindow(this.href);
		});

		$(document).on('change', '.js-toggle-dataset-active', function () {
			toggleActive($(this).data('id'), $(this).is(':checked'));
		});

		$(document).on('click', '.js-delete-dataset', function () {
			deleteDataset($(this).data('id'), $(this).data('name'));
		});

		$('#btnSearchDatasets').on('click', filterDatasetTable);

		$('#datasetSearchInput').on('keyup', function (e) {
			if (e.key === 'Enter' || !$(this).val().trim()) {
				filterDatasetTable();
			}
		});
	}

	function openEditorWindow(url) {
		const editorWindow = window.open(url, '_blank');
		if (editorWindow) editorWindow.focus();
		else window.location.assign(url);
	}

	function toggleActive(id, isActive) {
		$.post(cfg.urls.setActive, { id: id, isActive: isActive }, function (res) {
			if (!res || !res.success) {
				alert(res?.message || 'Failed to update status.');
				reloadDatasetList();
			}
		});
	}

	function deleteDataset(id, name) {
		if (!confirm(`Delete dataset "${name}"? This cannot be undone.`)) return;

		$.post(cfg.urls.deleteUrl, { id: id }, function (res) {
			if (!res || !res.success) {
				alert(res?.message || 'Failed to delete dataset.');
				return;
			}
			reloadDatasetList();
		});
	}

	function reloadDatasetList() {
		$.ajax({
			url: window.location.pathname,
			headers: { 'X-Requested-With': 'XMLHttpRequest' },
			success: function (html) {
				$('#datasetListContainer').html(html);
				filterDatasetTable();
			}
		});
	}

	function filterDatasetTable() {
		const term = ($('#datasetSearchInput').val() || '').trim().toLowerCase();
		$('#datasetListContainer tbody tr').each(function () {
			const text = $(this).text().toLowerCase();
			$(this).toggle(!term || text.indexOf(term) !== -1);
		});
	}
})(jQuery);
