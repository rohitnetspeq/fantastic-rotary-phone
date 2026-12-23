/* Report forms page: mark which forms officers fill at a workflow step and whether the applicant may see them, and how
   each form prints (Print / Download PDF of a saved report or a submitted application). Every change saves straight
   away. An application form used by an application type cannot become a report form. Print / PDF: the layout (standard,
   a template designed here, or a view of the site) and an optional officers' own version. The template editor inserts
   questions of this form, of the application forms and of the other report forms (forms.<form>), and snippets, and
   previews the template as typed with a sample application. */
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
            + 'pages[title, items[name, label, kind, text, image, files, children, columns, rows, entries]] · data.<question name> (stored value) · '
            + 'forms.<form name>.answers / .labels / .data / .title / .savedBy / .savedOn (the application\'s forms and the latest copy of each report form; '
            + 'empty when not filled) · applicationForm (the applicant\'s main form, the same way). '
            + 'Tags and filters as in licence templates: {% if %}, {% for %}, | day, | date: "dd MMM yyyy", | default: "-", | newline_to_br, | image…';

        /** Snippets: [label, code]; P is the chosen form's prefix ('' for this form, 'forms.<key>.' for another). */
        const Snippets = [
            ['Application number', '{{ application.number }}'],
            ['Service', '{{ application.service }}'],
            ['Applicant', '{{ application.applicant }}'],
            ['Submitted on', '{{ application.submittedOn }}'],
            ['Heading', '{{ title }}'],
            ['Printed on', '{{ printedOn | day }}'],
            ['Saved by / on (this report)', '{{ savedBy }}, {{ savedOn | day }}'],
            ['Site name and department', '{{ site.name }}<br />{{ site.department }}'],
            ['Site logo', '{% if site.logo %}<img src="{{ site.logo }}" style="max-height:60px" />{% endif %}'],
            ['Text above the answers', '{% if intro %}<p>{{ intro | newline_to_br }}</p>{% endif %}'],
            ['Only on the officers\' copy', '{% if audience == "officer" %}\n  …\n{% endif %}'],
            ['If an answer is …', '{% if answers.question == "Text" %}\n  …\n{% else %}\n  …\n{% endif %}'],
            ['Every question (as the standard layout)', '{% for page in pages %}\n  {% if page.title %}<h3>{{ page.title }}</h3>{% endif %}\n  <table class="answers">\n  {% for item in page.items %}{% if item.kind == "answer" %}\n    <tr><th>{{ item.label }}</th><td>{{ item.text }}</td></tr>\n  {% endif %}{% endfor %}\n  </table>\n{% endfor %}'],
            ['Signature boxes', '<table class="sign"><tr>{% for caption in signatures %}<td>{{ caption }}</td>{% endfor %}</tr></table>'],
            ['Application details table', '<table class="answers">{% for d in details %}<tr><th>{{ d.label }}</th><td>{{ d.value }}</td></tr>{% endfor %}</table>']
        ];

        /** A form's name as templates write it (as PrintedFormTemplateModel.Key): lower case, other characters as "_". */
        function formKey(name) {
            return String(name || '').trim().toLowerCase().replace(/[^\p{L}\p{N}]+/gu, '_').replace(/^_+|_+$/g, '');
        }

        const ChoiceTypes = ['dropdown', 'radiogroup', 'checkbox', 'tagbox', 'imagepicker', 'ranking', 'rating', 'boolean'];

        /** The code a question inserts: its printed answer (or title / stored value), rows as a table. */
        function fieldCode(f, prefix, what) {
            const path = prefix + (what === 'label' ? 'labels.' : what === 'data' ? 'data.' : 'answers.') + f.name;
            if (what !== 'answer') {
                return '{{ ' + path + ' }}';
            }
            if (f.type === 'signaturepad') {
                return '{% if ' + path + ' %}<img src="{{ ' + path + ' }}" alt="' + (f.title || f.name).replace(/"/g, '') + '" style="max-height:60px" />{% endif %}';
            }
            if (f.type === 'paneldynamic') {
                const cols = (f.columns || []).length ? f.columns : [{ name: 'question', title: 'Question' }];
                return '<table class="answers">\n  <tr><th>#</th>' + cols.map(function (c) { return '<th>' + (c.title || c.name) + '</th>'; }).join('') + '</tr>\n'
                    + '  {% for row in ' + path + ' %}\n  <tr><td>{{ forloop.index }}</td>' + cols.map(function (c) { return '<td>{{ row.' + c.name + ' }}</td>'; }).join('') + '</tr>\n  {% endfor %}\n</table>';
            }
            if (/^matrix/.test(f.type)) {
                return '<table class="answers">\n  <tr>{% for c in ' + path + '.columns %}<th>{{ c }}</th>{% endfor %}</tr>\n'
                    + '  {% for r in ' + path + '.rows %}<tr>{% for cell in r %}<td>{{ cell }}</td>{% endfor %}</tr>{% endfor %}\n</table>';
            }
            return '{{ ' + path + ' }}';
        }

        /** Inserts text at the cursor of a textarea. */
        function insertAt($area, text) {
            const area = $area[0];
            const start = area.selectionStart || 0;
            const end = area.selectionEnd || 0;
            area.value = area.value.slice(0, start) + text + area.value.slice(end);
            area.focus();
            area.selectionStart = area.selectionEnd = start + text.length;
        }

        /**
         * Inserting into the template: a question of this form, of an application form or of another report form (its
         * answer as printed, its title or its stored value), a form's saved by / on, and snippets.
         */
        function templateTools(form, $html) {
            const $source = $('<select class="form-select form-select-sm"></select>').attr('aria-label', 'Questions of');
            $source.append($('<option></option>').val(form.id).text('This form — ' + form.name));
            const applicantForms = forms.filter(function (f) { return f.id !== form.id && !f.isOfficerReport; });
            const reportForms = forms.filter(function (f) { return f.id !== form.id && f.isOfficerReport; });
            [['Application forms', applicantForms], ['Other report forms', reportForms]].forEach(function (group) {
                if (!group[1].length) { return; }
                const $group = $('<optgroup></optgroup>').attr('label', group[0]);
                group[1].forEach(function (f) {
                    $group.append($('<option></option>').val(f.id).text(f.name + (f.usedByApplicationTypes.length ? ' (' + f.usedByApplicationTypes.join(', ') + ')' : '')));
                });
                $source.append($group);
            });
            const $what = $('<select class="form-select form-select-sm"></select>').attr('aria-label', 'Insert')
                .append($('<option value="answer">Answer as printed</option>'), $('<option value="label">Question text</option>'), $('<option value="data">Stored value</option>'));
            const $snippet = $('<select class="form-select form-select-sm"></select>').attr('aria-label', 'Snippet').append('<option value="">Snippet…</option>');
            Snippets.forEach(function (sn, i) { $snippet.append($('<option></option>').val(i).text(sn[0])); });
            $snippet.on('change', function () {
                if ($snippet.val() !== '') { insertAt($html, Snippets[parseInt($snippet.val(), 10)][1]); }
                $snippet.val('');
            });
            const $fields = $('<div class="d-flex flex-wrap gap-1 mt-2" style="max-height:150px;overflow:auto"></div>');
            const $hint = $('<div class="form-text mt-1"></div>');

            function prefix() {
                const chosen = forms.find(function (f) { return f.id === $source.val(); });
                return !chosen || chosen.id === form.id ? '' : 'forms.' + formKey(chosen.name) + '.';
            }

            function loadFields() {
                const p = prefix();
                $fields.empty().append('<span class="small text-muted"><i class="fa fa-spinner fa-spin"></i></span>');
                $hint.text(p ? 'Empty when this application has no ' + (forms.find(function (f) { return f.id === $source.val(); }) || {}).name
                    + ' (wrap in {% if ' + p.slice(0, -1) + ' %} … {% endif %}). A report prints its latest saved copy.' : 'Click a question to insert it at the cursor.');
                Api.formFields($source.val()).then(function (res) {
                    $fields.empty();
                    if (p) {
                        [['Form title', '{{ ' + p + 'title }}'], ['Saved by', '{{ ' + p + 'savedBy }}'], ['Saved on', '{{ ' + p + 'savedOn | day }}'],
                            ['If filled …', '{% if ' + p.slice(0, -1) + ' %}\n  …\n{% endif %}']].forEach(function (x) {
                            $fields.append($('<button type="button" class="btn btn-sm btn-outline-secondary"></button>').text(x[0]).attr('title', x[1])
                                .on('click', function () { insertAt($html, x[1]); }));
                        });
                    }
                    (res.data || []).forEach(function (f) {
                        $fields.append($('<button type="button" class="btn btn-sm btn-light border"></button>').text(f.title || f.name)
                            .attr('title', f.name + (ChoiceTypes.indexOf(f.type) >= 0 ? ' (prints the choice text)' : ''))
                            .on('click', function () { insertAt($html, fieldCode(f, p, $what.val())); }));
                    });
                    if (!(res.data || []).length) {
                        $fields.append('<span class="small text-muted">This form has no questions.</span>');
                    }
                }).catch(function (message) { $fields.empty().append($('<span class="small text-danger"></span>').text(message)); });
            }
            $source.on('change', loadFields);
            loadFields();

            return $('<div class="border rounded p-2 mb-2 bg-light"></div>').append(
                $('<div class="small fw-semibold mb-1"></div>').text('Insert'),
                $('<div class="row g-1"></div>').append(
                    $('<div class="col-md-6"></div>').append($source),
                    $('<div class="col-md-3"></div>').append($what),
                    $('<div class="col-md-3"></div>').append($snippet)),
                $fields, $hint);
        }

        /** The template as typed, filled in with a sample application (or the questions unanswered) and shown as it prints. */
        function templatePreview(form, audience, read) {
            const $number = $('<input type="text" class="form-control form-control-sm" maxlength="100" placeholder="Application no. (optional)" />');
            const $button = $('<button type="button" class="btn btn-sm btn-outline-primary text-nowrap"></button>').append($('<i class="fa fa-eye me-1"></i>'), document.createTextNode('Preview'));
            const $error = $('<div class="alert alert-danger py-1 px-2 small mt-2 mb-0 d-none"></div>');
            const $frame = $('<iframe class="w-100 border rounded mt-2 d-none" style="height:520px;background:#fff" title="Preview"></iframe>');
            function run() {
                $error.addClass('d-none');
                $button.prop('disabled', true);
                $.ajax({
                    url: '/Admin/Workflows/PreviewPrint',
                    type: 'POST',
                    contentType: 'application/json',
                    dataType: 'html',
                    data: JSON.stringify({ formId: form.id, audience: audience, applicationNumber: $.trim($number.val()) || null, print: read() }),
                    headers: { RequestVerificationToken: $('input[name="__RequestVerificationToken"]').first().val() }
                }).done(function (html) {
                    $frame.removeClass('d-none').attr('srcdoc', html);
                }).fail(function (xhr) {
                    let message = xhr.responseText || ('The preview failed (' + xhr.status + ').');
                    try { message = JSON.parse(message).message || message; } catch (e) { /* plain text */ }
                    $error.text(message).removeClass('d-none');
                }).always(function () { $button.prop('disabled', false); });
            }
            $button.on('click', run);
            $number.on('keydown', function (e) { if (e.key === 'Enter') { e.preventDefault(); run(); } });
            return $('<div class="mb-2"></div>').append(
                $('<div class="input-group input-group-sm"></div>').append($number, $button),
                $('<div class="form-text"></div>').text('With an application number: its answers, its application forms and the latest copy of each report form. Without: the questions unanswered.'),
                $error, $frame);
        }

        /**
         * One version's fields (applicant / everyone, or the officers' own): what prints, the page, and the layout
         * (standard, a template, or a view of the site). read() gives the version's settings.
         */
        function printFields(form, p, uid, audience) {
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
                templateTools(form, $html),
                field('Template', $html, 'Names: ' + TemplateNames),
                field('Styles (optional)', $css, 'Use tables rather than flex/grid: the PDF maker uses an old browser engine.'),
                templatePreview(form, audience, function () { return result.read(); }));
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

            const result = {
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
            return result;
        }

        /**
         * The print settings dialog (FormPrintSettingsDto); saved with the form's other settings. Applicant / everyone,
         * and optionally the officers' own version (e.g. an office copy). Stays open when the save is refused (e.g. a
         * template that does not parse), so nothing typed is lost.
         */
        function editPrint(form, $state, $tr) {
            const p = $.extend({}, PrintDefaults, form.print || {});
            const uid = 'wfRfPrint' + form.id.replace(/[^A-Za-z0-9]/g, '');
            const main = printFields(form, p, uid + 'a', 'applicant');
            const officer = printFields(form, $.extend({}, p, { officer: null }, p.officer || {}), uid + 'o', 'officer');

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
                $('<div class="modal-dialog modal-dialog-scrollable modal-xl"></div>').append($('<div class="modal-content"></div>').append(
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
