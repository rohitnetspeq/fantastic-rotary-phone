/* Report forms page: mark which forms officers fill at a workflow step and whether the applicant may see them. Every change
   saves straight away. An application form used by an application type cannot become a report form. */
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
            return Api.saveReportForm({ formId: form.id, isOfficerReport: form.isOfficerReport, roles: [], applicantCanView: !!form.applicantCanView }).then(function () {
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

            return $tr.append($name, $('<td></td>').append($kind), $view, $('<td class="text-end"></td>').append($state))
                .attr('data-search', form.name.toLowerCase()).attr('data-kind', form.isOfficerReport ? 'report' : 'applicant');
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
                $rows.append($('<tr><td colspan="4" class="wf-empty p-3"></td></tr>').find('td').text('No form matches.').end());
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
