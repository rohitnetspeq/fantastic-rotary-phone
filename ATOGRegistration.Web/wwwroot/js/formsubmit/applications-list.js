/* Applications list. The table and pager are rendered on the server (_pvApplicationList via Applications/List);
   paging uses the shared grid pager (custom-ajax.js). This script loads the list and handles the workflow buttons:
   the remarks dialog (workflow-actions.js), or navigation for "open page" actions, and the Renew button of a
   licence (Applications/Renew: a prefilled renewal application, then its form). */
(function (window, $) {
    'use strict';

    function notify(type, message) {
        if (window.toastr) {
            window.toastr[type](message);
        } else {
            window.alert(message);
        }
    }

    $(function () {
        const $container = $('#applicationsContainer');
        if (!$container.length) {
            return;
        }

        const $loader = $('#applicationsListLoader');

        const listUrl = new URL(
            $container.attr('data-list-url'),
            window.location.href
        );

        const pendingRequests = new Set();

        function isListRequest(settings) {
            const requestUrl = new URL(
                settings.url,
                window.location.href
            );

            return requestUrl.origin === listUrl.origin &&
                requestUrl.pathname.toLowerCase() ===
                listUrl.pathname.toLowerCase();
        }

        $(document).on('ajaxSend.applicationList',
            function (event, xhr, settings) {

                if (!isListRequest(settings)) {
                    return;
                }

                pendingRequests.add(xhr);

                $loader.removeClass('d-none');
                $container.addClass('d-none');
                $container.attr('aria-busy', 'true');
            }
        );

        $(document).on('ajaxComplete.applicationList',
            function (event, xhr) {

                if (!pendingRequests.delete(xhr)) {
                    return;
                }

                if (pendingRequests.size === 0) {
                    $loader.addClass('d-none');
                    $container.removeClass('d-none');
                    $container.attr('aria-busy', 'false');
                }
            }
        );

        /** Loads the list; after an action, reloads the page of the list the user was on. */
        function load(url) {
            $.get(url || $container.data('list-url')).done(function (html) {
                $container.html(html);
            }).fail(function () {
                $container.html('<div class="text-center text-danger py-4"><i class="fas fa-exclamation-triangle me-2"></i>Error loading applications</div>');
            });
        }

        function reloadCurrentPage() {
            load($('#applicationsGrid').data('current-url'));
        }

        $container.on('click', '.btn-wf-action', function (e) {
            e.preventDefault();
            const $item = $(this);
            const action = $item.data('action');
            const subjectId = String($item.data('subject-id'));
            const formId = String($item.data('form-id'));

            // "Open page" actions hand over to the host page (e.g. Convert Form B to Form A)
            if (action.kind === 'openPage') {
                window.location.href = WorkflowActions.pageUrl(action, { subjectId: subjectId, formId: formId });
                return;
            }
            // The step's form (e.g. inspection report) must be filled on the application page first
            if (action.stageFormMode === 'required' && !action.formId && $item.data('view-url')) {
                window.location.href = $item.data('view-url') + '#wfStageForm';
                return;
            }
            // An action with its own form (e.g. rejection reasons) opens on the application page, where the form is
            if (action.formId && action.stageFormMode && action.stageFormMode !== 'hidden' && $item.data('view-url')) {
                window.location.href = $item.data('view-url') + '#wfAction=' + encodeURIComponent(action.key);
                return;
            }
            WorkflowActions.open({
                subjectId: subjectId,
                taskId: $item.data('task-id'),
                action: action,
                mode: $item.data('mode') || (['endAction', 'recall', 'reassign', 'takeBack'].indexOf(action.kind) >= 0 ? action.kind : 'action'),
                formId: formId,
                onDone: reloadCurrentPage
            });
        });

        $container.on('click', '.btn-renew-licence', function (e) {
            e.preventDefault();
            const $button = $(this);
            const lateDays = Number($button.data('late-days')) || 0;
            if ($button.data('continue')) {
                renew($button);
                return;
            }
            AppDialog.confirm({
                title: 'Renew ' + $button.data('licence-number'),
                message: 'A new application is created with the details of this one; check them and submit it.'
                    + (lateDays > 0 ? '\n\nThe licence expired ' + lateDays + ' day(s) ago: a late fee may apply.' : ''),
                confirmText: 'Start renewal'
            }).then(function (ok) {
                if (ok) {
                    renew($button);
                }
            });
        });

        function renew($button) {
            $button.prop('disabled', true);
            $.ajax({
                url: '/Applications/Renew',
                type: 'POST',
                data: { licenceId: $button.data('licence-id') },
                headers: { RequestVerificationToken: $('input[name="__RequestVerificationToken"]').first().val() }
            }).done(function (result) {
                if (result && result.success && result.url) {
                    window.location.href = result.url;
                    return;
                }
                notify('error', (result && result.message) || 'The renewal could not be started.');
                $button.prop('disabled', false);
            }).fail(function () {
                notify('error', 'The renewal could not be started.');
                $button.prop('disabled', false);
            });
        }

        // Request change of a licence: a change request prefilled from it (only some details may change)
        $container.on('click', '.btn-amend-licence', function (e) {
            e.preventDefault();
            const $button = $(this);
            AppDialog.confirm({
                title: 'Request change of ' + $button.data('licence-number'),
                message: 'A change request is created with the details of this licence; change what you may change and submit it. '
                    + 'The licence keeps its number and validity.',
                confirmText: 'Request change'
            }).then(function (ok) {
                if (ok) {
                    amend($button);
                }
            });
        });

        function amend($button) {
            $button.prop('disabled', true);
            $.ajax({
                url: '/Applications/Amend',
                type: 'POST',
                data: { licenceId: $button.data('licence-id') },
                headers: { RequestVerificationToken: $('input[name="__RequestVerificationToken"]').first().val() }
            }).done(function (result) {
                if (result && result.success && result.url) {
                    window.location.href = result.url;
                    return;
                }
                notify('error', (result && result.message) || 'The change could not be started.');
                $button.prop('disabled', false);
            }).fail(function () {
                notify('error', 'The change could not be started.');
                $button.prop('disabled', false);
            });
        }

        // Request extension of a licence: an extension request prefilled from it (say until when)
        $container.on('click', '.btn-extend-licence', function (e) {
            e.preventDefault();
            const $button = $(this);
            AppDialog.confirm({
                title: 'Request extension of ' + $button.data('licence-number'),
                message: 'Valid up to ' + $button.data('valid-to') + '.\n\n'
                    + 'An extension request is created with the details of this licence; say until when and submit it. '
                    + 'Approved, the licence keeps its number and is valid until the new date.',
                confirmText: 'Request extension'
            }).then(function (ok) {
                if (ok) {
                    extend($button);
                }
            });
        });

        function extend($button) {
            $button.prop('disabled', true);
            $.ajax({
                url: '/Applications/Extend',
                type: 'POST',
                data: { licenceId: $button.data('licence-id') },
                headers: { RequestVerificationToken: $('input[name="__RequestVerificationToken"]').first().val() }
            }).done(function (result) {
                if (result && result.success && result.url) {
                    window.location.href = result.url;
                    return;
                }
                notify('error', (result && result.message) || 'The extension could not be started.');
                $button.prop('disabled', false);
            }).fail(function () {
                notify('error', 'The extension could not be started.');
                $button.prop('disabled', false);
            });
        }

        load();
    });
})(window, jQuery);
