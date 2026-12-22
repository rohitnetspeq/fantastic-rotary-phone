/* Report forms page: mark which forms officers fill at a workflow step and whether the applicant may see them, and how
   each form prints (Print / Download PDF of a saved report or a submitted application). Every change saves straight
   away. An application form used by an application type cannot become a report form. Print / PDF: the layout (standard,
   a template designed here, or a view of the site) and an optional officers' own version. */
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

        function printSummary(print) {
            const layout = { template: ' · template', view: ' · site view' }[print.layout] || '';
            return (print.enabled === false ? 'Off' : (print.pageSize || 'A4') + (print.landscape ? ' landscape' : '') + layout)
                + (print.officer ? ' + officers\' version' : '');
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
                    .append($('<i class="fa fa-print me-1"></i>'), document.createTextNode(printSummary(print)))
                    .attr('title', 'How it prints and downloads as PDF')
                    .on('click', function () { editPrint(form, $state, $tr); }));

            return $tr.append($name, $('<td></td>').append($kind), $view, $print, $('<td class="text-end"></td>').append($state))
                .attr('data-search', form.name.toLowerCase()).attr('data-kind', form.isOfficerReport ? 'report' : 'applicant');
        }

        const PrintDefaults = { enabled: true, pageSize: 'A4', landscape: false, showApplicationDetails: true, showSavedBy: true,
            showPageTitles: true, showUnanswered: false, signatureLines: [], layout: 'standard' };

        const StarterTemplate = [
            '<table class="head"><tr>',
            '  <td style="width:70px">{% if site.logo %}<img src="{{ site.logo }}" style="max-height:60px" />{% endif %}</td>',
            '  <td><b>{{ site.name }}</b><br />{{ site.department }}</td>',
            '  <td style="text-align:right">No. {{ application.number }}<br />{{ printedOn | day }}</td>',
            '</tr></table>',
            '<h2>{{ title }}</h2>',
            '{% if intro %}<p>{{ intro | newline_to_br }}</p>{% endif %}',
            '{% for page in pages %}',
            '  {% if page.title %}<h3>{{ page.title }}</h3>{% endif %}',
            '  <table class="answers">',
            '  {% for item in page.items %}{% if item.kind == "answer" %}',
            '    <tr><th>{{ item.label }}</th><td>{% if item.image %}<img src="{{ item.image }}" style="max-height:60px" />{% else %}{{ item.text }}{% endif %}</td></tr>',
            '  {% endif %}{% endfor %}',
            '  </table>',
            '{% endfor %}',
            '{% if audience == "officer" %}<p><i>Office copy</i></p>{% endif %}',
            '<table class="sign"><tr>{% for caption in signatures %}<td>{{ caption }}</td>{% endfor %}</tr></table>'
        ].join('\n');

        const StarterCss = [
            'h2 { text-align: center; font-size: 18px; }',
            'h3 { font-size: 14px; border-bottom: 1px solid #999; }',
            'table { width: 100%; border-collapse: collapse; }',
            '.head td { vertical-align: middle; padding-bottom: 8px; border-bottom: 2px solid #333; }',
            '.answers th, .answers td { border: 1px solid #bbb; padding: 4px 6px; text-align: left; vertical-align: top; }',
            '.answers th { width: 38%; background: #f5f5f5; }',
            '.sign td { padding-top: 60px; text-align: center; }'
        ].join('\n');

        const TemplateNames = 'title, audience (applicant | officer), printedOn, intro, footer, savedBy, savedOn, signatures · '
            + 'site.name, site.shortName, site.department, site.logo · application.number, .service, .applicant, .status, .district, .block, .gpu, .submittedOn, .savedWith · details[label, value] · '
            + 'answers.<question name> (as printed; a grid is { columns, rows }, a repeated panel a list) · labels.<question name> · '
            + 'pages[title, items[name, label, kind, text, image, files, children, columns, rows, entries]] · data.<question name> (stored value). '
            + 'Tags and filters as in licence templates: {% if %}, {% for %}, | day, | date: "dd MMM yyyy", | default: "-", | newline_to_br, | image…';

        /**
         * One version's fields (applicant / everyone, or the officers' own): what prints, the page, and the layout
         * (standard, a template, or a view of the site). read() gives the version's settings.
         */
        function printFields(form, p, uid) {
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

            const $layout = $('<select class="form-select form-select-sm"></select>').attr('id', uid + 'layout')
                .append($('<option value="standard">Standard: the questions and answers as set below</option>'),
                    $('<option value="template">Template: own design (HTML with names and filters)</option>'),
                    $('<option value="view">Site view: a page built by the developers</option>'))
                .val(p.layout || 'standard');
            const $html = $('<textarea class="form-control form-control-sm font-monospace" rows="14" spellcheck="false"></textarea>').attr('id', uid + 'html').val(p.templateHtml || '');
            const $css = $('<textarea class="form-control form-control-sm font-monospace" rows="5" spellcheck="false"></textarea>').attr('id', uid + 'css').val(p.templateCss || '');
            const $starter = $('<button type="button" class="btn btn-sm btn-outline-secondary mb-2"></button>').text('Start from an example')
                .on('click', function () {
                    if ($.trim($html.val()) && !window.confirm('Replace the template with the example?')) { return; }
                    $html.val(StarterTemplate);
                    if (!$.trim($css.val())) { $css.val(StarterCss); }
                });
            const $template = $('<div class="border rounded p-2 mb-2"></div>').append($starter,
                field('Template', $html, 'Names: ' + TemplateNames),
                field('Styles (optional)', $css, 'Use tables rather than flex/grid: the PDF maker uses an old browser engine.'));
            const $viewName = $('<input type="text" class="form-control form-control-sm" maxlength="100" />').attr({ id: uid + 'view', placeholder: 'e.g. InspectionReport' }).val(p.viewName || '');
            const $view = $('<div class="border rounded p-2 mb-2"></div>').append(
                field('View name', $viewName, 'Views/PrintedForms/<name>.cshtml of the site, given the printed form (answers, details, settings). If it is missing, the standard layout prints.'));
            const $standardOnly = $('<div></div>');

            function showLayout() {
                const layout = $layout.val();
                $template.toggle(layout === 'template');
                $view.toggle(layout === 'view');
                $standardOnly.toggleClass('opacity-50', layout !== 'standard');
            }
            $layout.on('change', showLayout);

            const $el = $('<div></div>').append(
                check('enabled', 'Offer Print and Download PDF', form.isOfficerReport
                    ? 'On each saved report (history and processing details), for those who may see it.'
                    : 'On the application page, for those who may open the application.'),
                $('<hr class="my-2" />'),
                field('Layout', $layout),
                $template, $view,
                field('Heading', $title, 'Empty: the ' + (form.isOfficerReport ? 'report' : 'form') + '\'s name.'),
                $('<div class="row g-2"></div>').append($('<div class="col-6"></div>').append(field('Page size', $size)), $('<div class="col-6"></div>').append(field('Orientation', $orientation))),
                field('Text above the answers (optional)', $intro),
                $standardOnly.append(
                    $('<div class="form-text mb-1"></div>').text('These shape the standard layout (a template gets the details and answers anyway):'),
                    check('showApplicationDetails', 'Application details at the top', 'Application number, service, applicant, dates.'),
                    form.isOfficerReport ? check('showSavedBy', 'Who saved the report and when') : null,
                    check('showPageTitles', 'Page names as section headings', 'For forms with several pages.'),
                    check('showUnanswered', 'Print unanswered questions too', 'With a blank line, e.g. to fill in by hand; otherwise they are left out.')),
                field('Signature boxes (one caption per line, at most 6)', $signatures, 'Printed side by side at the end, for signing by hand before uploading.'),
                field('Footer on every page (optional)', $footer, 'Page numbers are added on the right.'));
            showLayout();

            return {
                $el: $el,
                read: function () {
                    const next = {
                        title: $.trim($title.val()) || null,
                        pageSize: $size.val(),
                        landscape: $orientation.val() === 'landscape',
                        introText: $.trim($intro.val()) || null,
                        footerText: $.trim($footer.val()) || null,
                        signatureLines: $signatures.val().split(/\r?\n/).map(function (s) { return $.trim(s); }).filter(function (s) { return !!s; }).slice(0, 6),
                        layout: $layout.val(),
                        templateHtml: $.trim($html.val()) ? $html.val() : null,
                        templateCss: $.trim($css.val()) ? $css.val() : null,
                        viewName: $.trim($viewName.val()) || null
                    };
                    $el.find('input[type=checkbox]').each(function () { next[$(this).data('key')] = this.checked; });
                    return $.extend({}, p, next, { officer: null });
                }
            };
        }

        /**
         * The print settings dialog (FormPrintSettingsDto); saved with the form's other settings. Applicant / everyone,
         * and optionally the officers' own version (e.g. an office copy). Stays open when the save is refused (e.g. a
         * template that does not parse), so nothing typed is lost.
         */
        function editPrint(form, $state, $tr) {
            const p = $.extend({}, PrintDefaults, form.print || {});
            const uid = 'wfRfPrint' + form.id.replace(/[^A-Za-z0-9]/g, '');
            const main = printFields(form, p, uid + 'a');
            const officer = printFields(form, $.extend({}, p, { officer: null }, p.officer || {}), uid + 'o');

            const $own = $('<input type="checkbox" class="form-check-input" />').attr('id', uid + 'own').prop('checked', !!p.officer);
            const $officerPane = $('<div class="tab-pane"></div>').attr('id', uid + 'paneO').append(
                $('<div class="form-check mb-2"></div>').append($own,
                    $('<label class="form-check-label fw-semibold"></label>').attr('for', uid + 'own').text('Officers get their own version'),
                    $('<div class="form-text mt-0"></div>').text('Otherwise officers print the same as the applicant. E.g. an office copy with another design or internal details.')),
                officer.$el);
            function showOwn() { officer.$el.toggle($own.is(':checked')); }
            $own.on('change', showOwn);
            showOwn();

            const $tabs = $('<ul class="nav nav-tabs mb-3" role="tablist"></ul>').append(
                $('<li class="nav-item" role="presentation"></li>').append($('<button type="button" class="nav-link active" data-bs-toggle="tab" role="tab"></button>')
                    .attr('data-bs-target', '#' + uid + 'paneA').text('Applicant / everyone')),
                $('<li class="nav-item" role="presentation"></li>').append($('<button type="button" class="nav-link" data-bs-toggle="tab" role="tab"></button>')
                    .attr('data-bs-target', '#' + uid + 'paneO').text('Officers')));
            const $error = $('<div class="alert alert-danger py-2 small d-none"></div>');
            const $body = $('<div class="modal-body"></div>').append($error, $tabs, $('<div class="tab-content"></div>').append(
                $('<div class="tab-pane show active"></div>').attr('id', uid + 'paneA').append(main.$el), $officerPane));

            const $saveButton = $('<button type="button" class="btn btn-sm btn-primary">Save</button>');
            $saveButton.on('click', function () {
                const print = main.read();
                print.officer = $own.is(':checked') ? officer.read() : null;
                $error.addClass('d-none');
                $saveButton.prop('disabled', true);
                Api.saveReportForm({ formId: form.id, isOfficerReport: form.isOfficerReport, roles: [], applicantCanView: !!form.applicantCanView, print: print }).then(function () {
                    form.print = print;
                    modal.hide();
                    toast('success', 'Print settings saved.');
                    $tr.replaceWith(row(form));
                }).catch(function (message) {
                    $error.text(message).removeClass('d-none');
                    $body.scrollTop(0);
                }).finally(function () { $saveButton.prop('disabled', false); });
            });

            const $modal = $('<div class="modal fade" tabindex="-1" aria-hidden="true"></div>').append(
                $('<div class="modal-dialog modal-dialog-scrollable modal-lg"></div>').append($('<div class="modal-content"></div>').append(
                    $('<div class="modal-header"></div>').append($('<h5 class="modal-title"></h5>').text('Print / PDF — ' + form.name),
                        $('<button type="button" class="btn-close" data-bs-dismiss="modal" aria-label="Close"></button>')),
                    $body,
                    $('<div class="modal-footer"></div>').append(
                        $('<button type="button" class="btn btn-sm btn-outline-secondary" data-bs-dismiss="modal">Cancel</button>'),
                        $saveButton))));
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
