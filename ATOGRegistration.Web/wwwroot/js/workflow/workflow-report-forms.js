/* Report forms page: mark which forms officers fill at a workflow step and whether the applicant may see them, and how
   each form prints (Print / Download PDF of a saved report or a submitted application). Every change saves straight
   away. An application form used by an application type cannot become a report form. */
(function (window, $) {
    'use strict';

    const Api = window.WorkflowApi;

    $(function () {
        if (!$('#wfReportFormsPage').length) {
            return;
        }

        let forms = [];

        function toast(type, message) {
            if (window.toastr) {
                window.toastr[type](message);
            } else {
                window.alert(message);
            }
        }

        function save(form, $state) {
            $state.removeClass('text-danger text-success').addClass('text-muted').html('<i class="fa fa-spinner fa-spin"></i>');
            return Api.saveReportForm({ formId: form.id, isOfficerReport: form.isOfficerReport, roles: [], applicantCanView: !!form.applicantCanView, print: form.print }).then(function () {
                $state.removeClass('text-muted').addClass('text-success').html('<i class="fa fa-check"></i>').attr('title', 'Saved');
                setTimeout(function () { $state.empty(); }, 1500);
            }).catch(function (message) {
                $state.removeClass('text-muted').addClass('text-danger').html('<i class="fa fa-triangle-exclamation"></i>').attr('title', message);
                toast('error', message);
                load(); // put the row back as it is stored
            });
        }

        function row(form) {
            const $state = $('<span class="wf-org-state small"></span>');
            const $tr = $('<tr></tr>');

            const $name = $('<td></td>').append($('<div class="fw-semibold"></div>').text(form.name))
                .append($('<div class="small text-muted"></div>').text('v' + form.version + ' · ' + form.status
                    + (form.usedByApplicationTypes.length ? ' · application form of ' + form.usedByApplicationTypes.join(', ') : '')));

            const id = 'wfRfKind' + form.id.replace(/[^A-Za-z0-9]/g, '');
            const $kind = $('<div class="btn-group btn-group-sm" role="group"></div>').attr('aria-label', 'Who fills ' + form.name);
            [{ value: false, text: 'Applicants', icon: 'fa-user' }, { value: true, text: 'Officers (report)', icon: 'fa-clipboard-check' }]
                .forEach(function (option, i) {
                    const inputId = id + i;
                    const locked = option.value && form.usedByApplicationTypes.length > 0;
                    $kind.append($('<input type="radio" class="btn-check" />').attr({ id: inputId, name: id })
                        .prop('checked', form.isOfficerReport === option.value).prop('disabled', locked)
                        .on('change', function () {
                            form.isOfficerReport = option.value;
                            if (!option.value) { form.applicantCanView = false; }
                            save(form, $state).then(function () { $tr.replaceWith(row(form)); });
                        }));
                    $kind.append($('<label class="btn btn-outline-primary"></label>').attr('for', inputId)
                        .attr('title', locked ? 'Used as an application form, so it cannot be a report' : '')
                        .append($('<i class="fa me-1"></i>').addClass(option.icon), document.createTextNode(option.text)));
                });

            const $view = $('<td></td>');
            if (form.isOfficerReport) {
                const viewId = id + 'view';
                $view.append($('<div class="form-check mb-0"></div>')
                    .append($('<input type="checkbox" class="form-check-input" />').attr('id', viewId).prop('checked', !!form.applicantCanView)
                        .on('change', function () { form.applicantCanView = this.checked; save(form, $state); }))
                    .append($('<label class="form-check-label small"></label>').attr('for', viewId)
                        .text('Can see saved reports (e.g. an objection they must answer)')));
            } else {
                $view.append($('<span class="small text-muted"></span>').text('— application form —'));
            }

            const print = form.print || {};
            const $print = $('<td></td>').append(
                $('<button type="button" class="btn btn-sm btn-outline-secondary"></button>')
                    .append($('<i class="fa fa-print me-1"></i>'), document.createTextNode(print.enabled === false ? 'Off' : (print.pageSize || 'A4') + (print.landscape ? ' landscape' : '')))
                    .attr('title', 'How it prints and downloads as PDF')
                    .on('click', function () { editPrint(form, $state, $tr); }));

            return $tr.append($name, $('<td></td>').append($kind), $view, $print, $('<td class="text-end"></td>').append($state))
                .attr('data-search', form.name.toLowerCase()).attr('data-kind', form.isOfficerReport ? 'report' : 'applicant');
        }

        /** The print settings dialog (FormPrintSettingsDto); saved with the form's other settings. */
        function editPrint(form, $state, $tr) {
            const p = $.extend({ enabled: true, pageSize: 'A4', landscape: false, showApplicationDetails: true, showSavedBy: true,
                showPageTitles: true, showUnanswered: false, signatureLines: [] }, form.print || {});
            const uid = 'wfRfPrint' + form.id.replace(/[^A-Za-z0-9]/g, '');

            function check(key, label, help) {
                const $input = $('<input type="checkbox" class="form-check-input" />').attr('id', uid + key).prop('checked', !!p[key]).data('key', key);
                return $('<div class="form-check mb-1"></div>').append($input,
                    $('<label class="form-check-label"></label>').attr('for', uid + key).text(label),
                    help ? $('<div class="form-text mt-0"></div>').text(help) : null);
            }
            function field(label, $input, help) {
                return $('<div class="mb-2"></div>').append($('<label class="form-label small fw-semibold mb-1"></label>').attr('for', $input.attr('id')).text(label),
                    $input, help ? $('<div class="form-text"></div>').text(help) : null);
            }

            const $title = $('<input type="text" class="form-control form-control-sm" maxlength="200" />').attr({ id: uid + 'title', placeholder: form.name }).val(p.title || '');
            const $size = $('<select class="form-select form-select-sm"></select>').attr('id', uid + 'size');
            ['A4', 'A3', 'A5', 'Legal', 'Letter'].forEach(function (s) { $size.append($('<option></option>').val(s).text(s)); });
            $size.val(p.pageSize || 'A4');
            const $orientation = $('<select class="form-select form-select-sm"></select>').attr('id', uid + 'orientation')
                .append($('<option value="portrait">Portrait</option>'), $('<option value="landscape">Landscape</option>'))
                .val(p.landscape ? 'landscape' : 'portrait');
            const $intro = $('<textarea class="form-control form-control-sm" rows="2" maxlength="2000"></textarea>').attr('id', uid + 'intro').val(p.introText || '');
            const $signatures = $('<textarea class="form-control form-control-sm" rows="3"></textarea>').attr({ id: uid + 'sign', placeholder: 'Signature of the inspecting officer\nName and designation\nDate and seal' })
                .val((p.signatureLines || []).join('\n'));
            const $footer = $('<input type="text" class="form-control form-control-sm" maxlength="500" />').attr({ id: uid + 'footer', placeholder: 'e.g. Sign this report and upload it on the application' }).val(p.footerText || '');

            const $body = $('<div class="modal-body"></div>').append(
                check('enabled', 'Offer Print and Download PDF', form.isOfficerReport
                    ? 'On each saved report (history and processing details), for those who may see it.'
                    : 'On the application page, for those who may open the application.'),
                $('<hr class="my-2" />'),
                field('Heading', $title, 'Empty: the ' + (form.isOfficerReport ? 'report' : 'form') + '\'s name.'),
                $('<div class="row g-2"></div>').append($('<div class="col-6"></div>').append(field('Page size', $size)), $('<div class="col-6"></div>').append(field('Orientation', $orientation))),
                field('Text above the answers (optional)', $intro),
                check('showApplicationDetails', 'Application details at the top', 'Application number, service, applicant, dates.'),
                form.isOfficerReport ? check('showSavedBy', 'Who saved the report and when') : null,
                check('showPageTitles', 'Page names as section headings', 'For forms with several pages.'),
                check('showUnanswered', 'Print unanswered questions too', 'With a blank line, e.g. to fill in by hand; otherwise they are left out.'),
                field('Signature boxes (one caption per line, at most 6)', $signatures, 'Printed side by side at the end, for signing by hand before uploading.'),
                field('Footer on every page (optional)', $footer, 'Page numbers are added on the right.'));

            const $modal = $('<div class="modal fade" tabindex="-1" aria-hidden="true"></div>').append(
                $('<div class="modal-dialog modal-dialog-scrollable"></div>').append($('<div class="modal-content"></div>').append(
                    $('<div class="modal-header"></div>').append($('<h5 class="modal-title"></h5>').text('Print / PDF — ' + form.name),
                        $('<button type="button" class="btn-close" data-bs-dismiss="modal" aria-label="Close"></button>')),
                    $body,
                    $('<div class="modal-footer"></div>').append(
                        $('<button type="button" class="btn btn-sm btn-outline-secondary" data-bs-dismiss="modal">Cancel</button>'),
                        $('<button type="button" class="btn btn-sm btn-primary">Save</button>').on('click', function () {
                            const next = {
                                title: $.trim($title.val()) || null,
                                pageSize: $size.val(),
                                landscape: $orientation.val() === 'landscape',
                                introText: $.trim($intro.val()) || null,
                                footerText: $.trim($footer.val()) || null,
                                signatureLines: $signatures.val().split(/\r?\n/).map(function (s) { return $.trim(s); }).filter(function (s) { return !!s; }).slice(0, 6)
                            };
                            $body.find('input[type=checkbox]').each(function () { next[$(this).data('key')] = this.checked; });
                            form.print = $.extend({}, p, next);
                            modal.hide();
                            save(form, $state).then(function () { $tr.replaceWith(row(form)); });
                        })))));
            $modal.on('hidden.bs.modal', function () { $modal.remove(); });
            $('body').append($modal);
            const modal = new window.bootstrap.Modal($modal[0]);
            modal.show();
        }

        function render() {
            const term = $.trim($('#wfRfSearch').val()).toLowerCase();
            const kind = $('#wfRfFilter').val();
            const $rows = $('#wfRfRows').empty();
            const shown = forms.filter(function (f) {
                return (!term || f.name.toLowerCase().indexOf(term) >= 0)
                    && (!kind || (kind === 'report') === f.isOfficerReport);
            });
            if (!shown.length) {
                $rows.append($('<tr><td colspan="5" class="wf-empty p-3"></td></tr>').find('td').text('No form matches.').end());
            }
            shown.forEach(function (f) { $rows.append(row(f)); });
        }

        function load() {
            return Api.reportForms().then(function (res) {
                forms = res.data || [];
                render();
            }).catch(function (message) { toast('error', message); });
        }

        $('#wfRfSearch').on('input', render);
        $('#wfRfFilter').on('change', render);
        load();
    });
})(window, jQuery);
