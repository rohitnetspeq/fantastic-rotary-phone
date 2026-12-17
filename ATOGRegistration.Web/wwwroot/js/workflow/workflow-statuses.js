/* Statuses page: built-in, shared and per-service statuses (list, filter, delete); add/edit through the
   server-rendered status form (workflow-forms.js). */
(function (window, $) {
    'use strict';

    const Api = window.WorkflowApi;

    $(function () {
        const $page = $('#wfStatusesPage');
        if (!$page.length) {
            return;
        }

        const modal = new bootstrap.Modal(document.getElementById('wfStatusModal'));
        let statuses = [];

        function toast(type, message) {
            if (window.toastr) {
                window.toastr[type](message);
            } else {
                window.alert(message);
            }
        }

        function badge(name, color) {
            return $('<span class="app-status"></span>').addClass('app-status-' + (color || 'secondary')).text(name);
        }

        // ------------------------------------------------------------------ list

        function render() {
            const filter = $('#wfStatusServiceFilter').val();
            const rows = statuses.filter(function (s) {
                if (!filter) { return true; }
                if (filter === 'shared') { return !s.serviceId; }
                return !s.serviceId || s.serviceId === filter;
            });

            const $body = $('#wfStatusRows').empty();
            if (!rows.length) {
                $body.append('<tr><td colspan="6" class="text-center text-muted py-4">No statuses.</td></tr>');
                return;
            }

            rows.forEach(function (s) {
                const $actions = $('<td class="text-end text-nowrap"></td>');
                $actions.append($('<button type="button" class="btn btn-sm btn-light wf-status-edit" title="Edit"><i class="fa fa-pen"></i></button>').data('id', s.id));
                if (!s.isSystem) {
                    $actions.append(' ', $('<button type="button" class="btn btn-sm btn-light text-danger wf-status-delete" title="Delete"><i class="fa fa-trash"></i></button>').data('id', s.id));
                }

                $body.append($('<tr></tr>').append(
                    $('<td></td>').append(badge(s.name, s.color), s.isSystem ? $('<span class="badge bg-light text-muted ms-2">built-in</span>') : null),
                    $('<td></td>').text(s.categoryName),
                    $('<td></td>').text(s.serviceName || 'All application types'),
                    $('<td class="text-end"></td>').text(s.sortOrder),
                    $('<td></td>').html(s.isActive ? '<i class="fa fa-check text-success"></i>' : '<span class="text-muted">No</span>'),
                    $actions));
            });
        }

        function load() {
            return Api.statusList().then(function (res) {
                statuses = res.data || [];
                render();
            }).catch(function (message) {
                $('#wfStatusRows').html($('<tr><td colspan="6" class="text-danger py-4"></td></tr>').find('td').text(message).end());
            });
        }

        function loadServices() {
            return Api.services().then(function (res) {
                (res.data || []).forEach(function (service) {
                    $('#wfStatusServiceFilter').append($('<option></option>').val(service.id).text(service.name));
                });
            });
        }

        $('#wfStatusServiceFilter').on('change', render);

        // ------------------------------------------------------------------ add / edit

        function open(id) {
            // A new status starts in the application type picked in the filter
            const filter = $('#wfStatusServiceFilter').val();
            const query = id ? '?id=' + id : (filter && filter !== 'shared' ? '?serviceId=' + encodeURIComponent(filter) : '');
            WorkflowForms.open(modal, $('#wfStatusFormContainer'), '/Admin/Workflows/StatusForm' + query, {
                prepare: function ($form) {
                    const $name = $form.find('.wf-status-name');
                    const $preview = $form.find('.wf-status-preview');
                    $form.find('.wf-status-color').on('change', function () {
                        $preview.attr('class', 'app-status app-status-' + $(this).val() + ' wf-status-preview');
                    });
                    $name.on('input', function () { $preview.text($name.val() || 'Preview'); });
                },
                saved: load
            });
        }

        $('#btnNewStatus').on('click', function () { open(null); });
        $('#wfStatusRows').on('click', '.wf-status-edit', function () { open($(this).data('id')); });

        // ------------------------------------------------------------------ delete

        $('#wfStatusRows').on('click', '.wf-status-delete', function () {
            const id = $(this).data('id');
            const status = statuses.filter(function (s) { return s.id === id; })[0];
            AppDialog.confirm({ title: 'Delete status "' + status.name + '"', message: 'The status is deleted.', confirmText: 'Delete', variant: 'danger' }).then(function (ok) {
                if (!ok) {
                    return;
                }
                Api.deleteStatus(id).then(function (res) {
                    toast('success', res.message || 'Status deleted.');
                    load();
                }).catch(function (message) { toast('error', message); });
            });
        });

        loadServices().finally(load);
    });
})(window, jQuery);
