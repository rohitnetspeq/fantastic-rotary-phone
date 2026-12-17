/* Documents tab of the Masters page: the documents each application type asks for. DocumentRules.init() runs each
   time the tab's partial is loaded. */
(function (window, $) {
    'use strict';

    const BASE = '/Admin/Masters/';

    function toast(type, message) {
        if (window.toastr) {
            window.toastr[type](message);
        } else {
            window.alert(message);
        }
    }

    function call(type, action, body, query) {
        return new Promise(function (resolve, reject) {
            $.ajax({
                url: BASE + action + (query ? '?' + $.param(query) : ''),
                type: type,
                contentType: 'application/json',
                dataType: 'json',
                cache: false,
                data: type === 'POST' ? JSON.stringify(body || {}) : undefined,
                headers: type === 'POST' ? { RequestVerificationToken: $('input[name="__RequestVerificationToken"]').first().val() } : {}
            }).done(function (res) {
                if (res && res.success) {
                    resolve(res);
                } else {
                    reject((res && res.message) || 'The request failed.');
                }
            }).fail(function (xhr) {
                reject((xhr.responseJSON && xhr.responseJSON.message) || 'The request failed (' + xhr.status + ').');
            });
        });
    }

    function init() {
        const $page = $('#drPage');
        if (!$page.length || $page.data('ready')) {
            return;
        }
        $page.data('ready', true);
        const modal = new bootstrap.Modal(document.getElementById('drModal'));
        const preview = new bootstrap.Modal(document.getElementById('drPreviewModal'));
        let rules = [];
        let editing = null;

        function service() {
            return $('#drService').val();
        }

        function load() {
            const code = service();
            $('#drAdd, #drPreview').prop('disabled', !code);
            const $body = $('#drRules tbody').empty();
            if (!code) {
                $body.append('<tr><td colspan="5" class="text-center text-muted py-4">Choose an application type.</td></tr>');
                return;
            }
            call('GET', 'DocumentRulesJson', null, { serviceCode: code }).then(function (res) {
                rules = res.data || [];
                if (!rules.length) {
                    $body.append('<tr><td colspan="5" class="text-center text-muted py-4">No documents yet.</td></tr>');
                }
                rules.forEach(function (r) {
                    const what = r.kind === 'items'
                        ? 'Documents of the chosen ' + r.itemsQuestion + ' (' + r.itemsList + ')'
                        : r.documentName + ' · ' + r.documentCode;
                    $body.append($('<tr></tr>').toggleClass('text-muted', !r.isActive).append(
                        $('<td></td>').text(what),
                        $('<td></td>').text(r.kind === 'items' ? 'As each item says' : r.required ? 'Yes' : 'No'),
                        $('<td class="small font-monospace"></td>').text(r.condition || 'Always'),
                        $('<td></td>').text(r.isActive ? 'Yes' : 'No'),
                        $('<td class="text-end text-nowrap"></td>').append(
                            $('<button type="button" class="btn btn-sm btn-light me-1"><i class="fa fa-pen"></i></button>').attr('title', 'Edit').on('click', function () { open(r); }),
                            $('<button type="button" class="btn btn-sm btn-light text-danger"><i class="fa fa-trash"></i></button>').attr('title', 'Delete').on('click', function () { remove(r); }))));
                });
            }).catch(function (m) { toast('error', m); });
        }

        function toggleKind() {
            const items = $('#drKind').val() === 'items';
            $('.dr-document').toggleClass('d-none', items);
            $('.dr-items').toggleClass('d-none', !items);
        }

        function open(r) {
            editing = r || null;
            $('#drKind').val(r ? r.kind : 'document');
            $('#drCode').val(r ? r.documentCode || '' : '');
            $('#drName').val(r ? r.documentName || '' : '');
            $('#drQuestion').val(r ? r.itemsQuestion || '' : '');
            $('#drList').val(r ? r.itemsList || '' : '');
            $('#drAttribute').val(r ? r.itemsAttribute || '' : '');
            $('#drDescription').val(r ? r.description || '' : '');
            $('#drTemplatePath').val(r ? r.templatePath || '' : '');
            $('#drTemplateName').val(r ? r.templateName || '' : '');
            $('#drCondition').val(r ? r.condition || '' : '');
            $('#drRequired').prop('checked', !r || r.required);
            $('#drOrder').val(r ? r.sortOrder : rules.length * 10);
            $('#drActive').prop('checked', !r || r.isActive);
            $('#drError').addClass('d-none');
            toggleKind();
            modal.show();
        }

        function remove(r) {
            AppDialog.confirm({ title: 'Delete rule', message: 'Forms stop asking for its documents.', confirmText: 'Delete', variant: 'danger' }).then(function (ok) {
                if (!ok) {
                    return;
                }
                call('POST', 'DeleteDocumentRule', {}, { id: r.id }).then(function () {
                    toast('success', 'Rule deleted.');
                    load();
                }).catch(function (m) { toast('error', m); });
            });
        }

        $('#drKind').on('change', toggleKind);

        // The prescribed format: stored like form uploads (Files/Upload), its path kept on the rule
        $('#drTemplateFile').on('change', function () {
            const file = this.files && this.files[0];
            if (!file) {
                return;
            }
            const data = new FormData();
            data.append('file', file);
            data.append('__RequestVerificationToken', $('input[name="__RequestVerificationToken"]').first().val() || '');
            $.ajax({ url: '/Files/Upload', type: 'POST', data: data, processData: false, contentType: false, dataType: 'json' })
                .done(function (res) {
                    if (res && res.success && res.filePath) {
                        $('#drTemplatePath').val(res.filePath);
                        if (!$('#drTemplateName').val().trim()) {
                            $('#drTemplateName').val('Download ' + file.name.replace(/\.[^.]+$/, ''));
                        }
                        toast('success', 'Format uploaded. Save the rule to keep it.');
                    } else {
                        toast('error', (res && res.message) || 'The file could not be uploaded.');
                    }
                })
                .fail(function (xhr) { toast('error', (xhr.responseJSON && xhr.responseJSON.message) || 'The file could not be uploaded.'); })
                .always(function () { $('#drTemplateFile').val(''); });
        });
        $('#drService').on('change', load);
        $('#drAdd').on('click', function () { open(null); });
        $('#drPreview').on('click', function () {
            call('GET', 'DocumentPreviewJson', null, { serviceCode: service() }).then(function (res) {
                $('#drPreviewQuestions').text(res.data.questionsJson);
                $('#drPreviewValues').text(res.data.calculatedValuesJson);
                preview.show();
            }).catch(function (m) { toast('error', m); });
        });

        $('#drForm').on('submit', function (e) {
            e.preventDefault();
            call('POST', 'SaveDocumentRule', {
                id: editing ? editing.id : null,
                serviceCode: service(),
                kind: $('#drKind').val(),
                documentCode: $('#drCode').val().trim() || null,
                documentName: $('#drName').val().trim() || null,
                itemsQuestion: $('#drQuestion').val().trim() || null,
                itemsList: $('#drList').val().trim() || null,
                itemsAttribute: $('#drAttribute').val().trim() || null,
                description: $('#drDescription').val().trim() || null,
                templatePath: $('#drTemplatePath').val().trim() || null,
                templateName: $('#drTemplateName').val().trim() || null,
                condition: $('#drCondition').val().trim() || null,
                required: $('#drRequired').is(':checked'),
                sortOrder: parseInt($('#drOrder').val(), 10) || 0,
                isActive: $('#drActive').is(':checked')
            }).then(function () {
                modal.hide();
                toast('success', 'Rule saved.');
                load();
            }).catch(function (m) {
                $('#drError').removeClass('d-none').text(m);
            });
        });

        call('GET', 'DocumentServicesJson').then(function (res) {
            const $select = $('#drService').empty().append('<option value="">Application type</option>');
            (res.data || []).forEach(function (s) { $select.append($('<option></option>').val(s.code).text(s.name + ' (' + s.code + ')')); });
        }).catch(function (m) { toast('error', m); });
    }

    window.DocumentRules = { init: init };
})(window, jQuery);
