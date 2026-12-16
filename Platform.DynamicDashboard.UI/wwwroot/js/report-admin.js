(function ($, window) {
	'use strict';

	if (!$('#reportAdmin').length) return;

	window.reloadReportAdminList = function () {
		window.location.reload();
	};

	$(document).on('click', 'a.js-open-report-editor', function (event) {
		if ((event.which && event.which !== 1) || event.ctrlKey || event.metaKey || event.shiftKey || event.altKey) return;
		event.preventDefault();
		const editorWindow = window.open(this.href, '_blank');
		if (editorWindow) editorWindow.focus();
		else window.location.assign(this.href);
	});

	$(document).on('click', '.js-toggle-report-access-rules', function () {
		const $button = $(this);
		const targetId = String($button.data('target') || '');
		const $extraRules = targetId ? $(document.getElementById(targetId)) : $();
		if (!$extraRules.length) return;

		const expanded = $button.attr('aria-expanded') === 'true';
		$extraRules.toggleClass('d-none', expanded);
		$button.attr('aria-expanded', String(!expanded));
		$button.text(expanded ? `Show ${$button.data('extra-count')} more` : 'Show less');
	});
})(jQuery, window);
