/* Workflows list page: workflows + application types lists (AJAX partial), new version, delete, and the
   server-rendered dialogs (new workflow, application type with district rows) via workflow-forms.js.
   Application types are utblWfServices / "services" in the API. */
(function (window, $) {
    'use strict';

    const Api = window.WorkflowApi;

    $(function () {
        const $page = $('#wfListPage');
        if (!$page.length) {
            return;
        }

        const designerUrl = $page.data('designer-url');
        const createModal = new bootstrap.Modal(document.getElementById('wfCreateModal'));
        const serviceModal = new bootstrap.Modal(document.getElementById('wfServiceModal'));
        const base = '/Admin/Workflows/';

        function toast(type, message) {
            if (window.toastr) {
                window.toastr[type](message);
            } else {
                window.alert(message);
            }
        }

        function loadList() {
            $('#wfListContainer').load($page.data('list-url'), function (_, status) {
                if (status === 'error') {
                    $('#wfListContainer').html('<div class="alert alert-danger">The workflows could not be loaded.</div>');
                }
            });
        }

        // ------------------------------------------------------------------ new workflow

        $('#btnNewWorkflow').on('click', function () {
            WorkflowForms.open(createModal, $('#wfCreateFormContainer'), base + 'CreateForm', {
                prepare: function ($form) {
                    // The code follows the name until it is typed in
                    const $code = $form.find('[name="Code"]');
                    $code.on('input', function () { $code.data('edited', true); });
                    $form.find('[name="Name"]').on('input', function () {
                        if (!$code.data('edited')) {
                            const name = $(this).val();
                            $code.val(name.toUpperCase().replace(/[^A-Z0-9]+/g, '_').replace(/^_+|_+$/g, '').slice(0, 46) + (name ? '_WF' : ''));
                        }
                    });
                },
                saved: function (result) {
                    window.location.href = designerUrl + '?id=' + result.data.id;
                }
            });
        });

        // ------------------------------------------------------------------ new version of a published workflow

        $('#wfListContainer').on('click', '.wf-new-version', function () {
            Api.newVersion($(this).data('code')).then(function (res) {
                window.location.href = designerUrl + '?id=' + res.data.id;
            }).catch(function (message) { toast('error', message); });
        });

        // ------------------------------------------------------------------ delete a workflow no application has used

        $('#wfListContainer').on('click', '.wf-delete-workflow', function () {
            const $btn = $(this);
            AppDialog.confirm({
                title: 'Delete workflow "' + $btn.data('name') + '"',
                message: 'The workflow and all its versions are deleted. This cannot be undone.',
                confirmText: 'Delete',
                variant: 'danger'
            }).then(function (ok) {
                if (!ok) {
                    return;
                }
                Api.deleteWorkflow($btn.data('code')).then(function (res) {
                    toast('success', res.message || 'Workflow deleted.');
                    loadList();
                }).catch(function (message) { toast('error', message); });
            });
        });

        // ------------------------------------------------------------------ application types

        function openService(id) {
            WorkflowForms.open(serviceModal, $('#wfServiceFormContainer'), base + 'ServiceForm' + (id ? '?id=' + encodeURIComponent(id) : ''), {
                saved: loadList
            });
        }

        $('#btnNewService').on('click', function () { openService(null); });
        $('#wfListContainer').on('click', '.wf-edit-service', function () { openService($(this).data('service').id); });

        loadList();
    });
})(window, jQuery);
