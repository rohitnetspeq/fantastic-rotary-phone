/*
 * Licences page, Documents and Templates tabs: the documents each application type issues besides its licence (moment,
 * number, validity, template, condition, variants), the documents issued (search, revoke), and the templates designed
 * without code (editor with questions to insert, snippets and a preview). Also gives licences-admin.js the variants
 * editor and the template list (window.LicDocs).
 */
(function (window, $) {
    'use strict';

    const MONTHS = ['January', 'February', 'March', 'April', 'May', 'June', 'July', 'August', 'September', 'October', 'November', 'December'];
    const ISSUE = { 1: 'At final approval', 2: 'When generated', 3: 'When a fee is paid', 4: 'When the workflow finishes', 5: 'On a button', 6: 'With the licence' };
    const NUMBERING = { 1: 'Own', 2: 'The licence’s', 3: 'None' };
    const UNITS = { 1: 'day', 2: 'month', 3: 'year' };
    const PAGE_SIZE = 25;

    const SNIPPETS = [
        ['Applicant’s name', '{{ application.applicant_name }}'],
        ['Application number', '{{ application.number }}'],
        ['Licence / document number', '{{ document.number }}'],
        ['Title', '{{ document.name }}'],
        ['Issued on', '{{ document.issued_on | day }}'],
        ['Valid up to', '{% if document.valid_to %}{{ document.valid_to | day }}{% else %}Does not expire{% endif %}'],
        ['Financial year of issue', '{{ document.issued_on | fy }}'],
        ['QR code', '<img src="{{ qr_image }}" alt="QR code" style="width:100px;height:100px;" />'],
        ['Verification address', '{{ verify_url }}'],
        ['Photo (file question)', '<img src="{{ data.photo | image }}" alt="Photo" style="width:110px;height:130px;object-fit:cover;" />'],
        ['Choice text (dropdown, list)', '{{ data.question | label }}'],
        ['If an answer is …', '{% if data.question == "Value" %}\n  …\n{% else %}\n  …\n{% endif %}'],
        ['Table of rows (dynamic panel)', '<table>\n  <tr><th>#</th><th>Column</th></tr>\n  {% for row in data.rows %}\n  <tr><td>{{ forloop.index }}</td><td>{{ row.column }}</td></tr>\n  {% endfor %}\n</table>'],
        ['Total of a column', '{% assign total = data.rows | sum: "amount" %}{{ total | money }}'],
        ['Amount in words', '{{ total | rupees_in_words }}'],
        ['Officer report answer', '{{ reports.report_name.question }}'],
        ['Approved by (last action)', '{{ last_approval.by }}, {{ last_approval.on | day }}'],
        ['Final approver’s signature', '{% if final_approval.signature %}<img src="{{ final_approval.signature }}" alt="Signature" style="height:60px;max-width:200px;" />{% endif %}'],
        ['Final approver’s stamp', '{% if final_approval.stamp %}<img src="{{ final_approval.stamp }}" alt="Stamp" style="height:110px;max-width:160px;" />{% endif %}'],
        ['Signature block (stamp, signature, name)', '<table style="width:100%">\n  <tr>\n    <td style="width:60%;height:120px;vertical-align:bottom">{% if final_approval.stamp %}<img src="{{ final_approval.stamp }}" alt="Stamp" style="height:110px;max-width:160px;" />{% endif %}</td>\n'
            + '    <td style="text-align:center;vertical-align:bottom">{% if final_approval.signature %}<img src="{{ final_approval.signature }}" alt="Signature" style="height:60px;max-width:200px;" /><br />{% endif %}\n'
            + '      <strong>{{ final_approval.by }}</strong><br />{{ final_approval.on | day }}</td>\n  </tr>\n</table>'],
        ['Fees paid', '{% for fee in fees %}{{ fee.purpose }}: {{ fee.amount | money }} ({{ fee.reference }}){% endfor %}'],
        ['Today', '{{ today | day }}']
    ];

    const LicDocs = window.LicDocs = { templates: [] };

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
                url: '/Admin/Licences/' + action + (query ? '?' + $.param(query) : ''),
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

    function date(value) {
        return value ? new Date(value).toLocaleDateString('en-IN', { day: '2-digit', month: 'short', year: 'numeric' }) : '';
    }

    function numberOrNull(selector) {
        const value = $(selector).val();
        return value === '' ? null : parseInt(value, 10);
    }

    function list(text) {
        return String(text || '').split(',').map(function (v) { return v.trim(); }).filter(function (v) { return v; });
    }

    // ---------------------------------------------------------------- templates (shared)

    LicDocs.loadTemplates = function () {
        return call('GET', 'Templates').then(function (res) {
            LicDocs.templates = res.data || [];
            LicDocs.fillTemplateSelects();
            return LicDocs.templates;
        });
    };

    function templateOptions($select, selected) {
        $select.empty().append('<option value="">None</option>');
        LicDocs.templates.forEach(function (t) {
            if (t.isActive || t.code === selected) {
                $select.append($('<option></option>').val(t.code).text(t.name + ' (' + t.code + ')' + (t.isActive ? '' : ' – inactive')));
            }
        });
        $select.val(selected || '');
    }

    LicDocs.fillTemplateSelects = function () {
        $('.lic-template-select').each(function () {
            templateOptions($(this), $(this).val());
        });
    };

    LicDocs.setTemplate = function (selector, code) {
        templateOptions($(selector), code);
    };

    /**
     * Variants by answer: one row each — when [question] [is / is not] [values], print [title] with [template].
     * The first whose condition holds wins.
     */
    LicDocs.variantsEditor = function ($container, variants) {
        $container.empty();
        const $rows = $('<div class="d-flex flex-column gap-2"></div>').appendTo($container);
        function addRow(v) {
            v = v || {};
            const $row = $('<div class="border rounded p-2 lic-variant"></div>');
            const $line1 = $('<div class="input-group input-group-sm mb-1"></div>')
                .append('<span class="input-group-text">When</span>')
                .append($('<input class="form-control font-monospace lic-v-field" maxlength="200" placeholder="data.certificateType" aria-label="Question" />').val(v.field || ''))
                .append($('<select class="form-select lic-v-not" style="max-width:7rem" aria-label="Is or is not"><option value="false">is</option><option value="true">is not</option></select>').val(v.not ? 'true' : 'false'))
                .append($('<input class="form-control lic-v-values" maxlength="500" placeholder="NEC (comma-separated)" aria-label="Values" />').val((v.values || []).join(', ')))
                .append($('<button type="button" class="btn btn-outline-danger" aria-label="Remove variant"><i class="fa fa-trash"></i></button>')
                    .on('click', function () { $row.remove(); }));
            const $template = $('<select class="form-select lic-v-template" aria-label="Template"></select>');
            templateOptions($template, v.templateCode);
            $template.find('option[value=""]').text('Same template');
            const $line2 = $('<div class="input-group input-group-sm"></div>')
                .append('<span class="input-group-text">Print as</span>')
                .append($('<input class="form-control lic-v-name" maxlength="200" placeholder="Title, e.g. Non-Encumbrance Certificate" aria-label="Title" />').val(v.name || ''))
                .append($template)
                .append($('<input class="form-control font-monospace lic-v-view" maxlength="300" placeholder="or a view (developers)" aria-label="View" />').val(v.documentView || ''));
            $row.append($line1, $line2);
            $rows.append($row);
        }
        (variants || []).forEach(addRow);
        $('<button type="button" class="btn btn-sm btn-outline-secondary mt-2"><i class="fa fa-plus me-1"></i>Add variant</button>')
            .on('click', function () { addRow(null); })
            .appendTo($container);
    };

    /** Periods by answer: when [question] [is / is not] [values], valid for [n] [days / months / years]. */
    LicDocs.validityRulesEditor = function ($container, rules) {
        $container.empty();
        const $rows = $('<div class="d-flex flex-column gap-1"></div>').appendTo($container);
        function addRow(r) {
            r = r || {};
            const $unit = $('<select class="form-select lic-r-unit" style="max-width:7rem" aria-label="Unit"><option value="1">days</option><option value="2">months</option><option value="3">years</option></select>')
                .val(String(r.durationUnit || 1));
            const $row = $('<div class="input-group input-group-sm lic-rule"></div>')
                .append('<span class="input-group-text">When</span>')
                .append($('<input class="form-control font-monospace lic-r-field" maxlength="200" placeholder="data.category" aria-label="Question" />').val(r.field || ''))
                .append($('<select class="form-select lic-r-not" style="max-width:6rem" aria-label="Is or is not"><option value="false">is</option><option value="true">is not</option></select>').val(r.not ? 'true' : 'false'))
                .append($('<input class="form-control lic-r-values" maxlength="500" placeholder="Drone, Event" aria-label="Values" />').val((r.values || []).join(', ')))
                .append('<span class="input-group-text">valid for</span>')
                .append($('<input class="form-control lic-r-length" type="number" min="1" max="1000" style="max-width:5rem" aria-label="Length" />').val(r.durationValue || ''))
                .append($unit)
                .append($('<button type="button" class="btn btn-outline-danger" aria-label="Remove"><i class="fa fa-trash"></i></button>').on('click', function () { $row.remove(); }));
            $rows.append($row);
        }
        (rules || []).forEach(addRow);
        $('<button type="button" class="btn btn-sm btn-outline-secondary mt-1"><i class="fa fa-plus me-1"></i>Add period by answer</button>')
            .on('click', function () { addRow(null); })
            .appendTo($container);
    };

    LicDocs.readValidityRules = function ($container) {
        return $container.find('.lic-rule').map(function () {
            const $r = $(this);
            return {
                field: $r.find('.lic-r-field').val().trim(),
                not: $r.find('.lic-r-not').val() === 'true',
                values: list($r.find('.lic-r-values').val()),
                durationValue: parseInt($r.find('.lic-r-length').val(), 10) || 0,
                durationUnit: parseInt($r.find('.lic-r-unit').val(), 10)
            };
        }).get().filter(function (r) { return r.field; });
    };

    /** The answer-based validity fields of the licence rules ('lic') or document ('doc') dialog. */
    LicDocs.setAnswerValidity = function (prefix, r) {
        $('#' + prefix + 'ValidFrom').val(r.validFromField || '');
        $('#' + prefix + 'ValidTo').val(r.validToField || '');
        $('#' + prefix + 'DurationField').val(r.durationField || '');
        $('#' + prefix + 'MaxDays').val(r.maxValidDays == null ? '' : r.maxValidDays);
        LicDocs.validityRulesEditor($('#' + prefix + 'ValidityRules'), r.validityRules);
    };

    LicDocs.readAnswerValidity = function (prefix) {
        const max = $('#' + prefix + 'MaxDays').val();
        return {
            validFromField: $('#' + prefix + 'ValidFrom').val().trim() || null,
            validToField: $('#' + prefix + 'ValidTo').val().trim() || null,
            durationField: $('#' + prefix + 'DurationField').val().trim() || null,
            maxValidDays: max === '' ? null : parseInt(max, 10),
            validityRules: LicDocs.readValidityRules($('#' + prefix + 'ValidityRules'))
        };
    };

    /** Shows the answer-based fields for the validity kind chosen: kinds with a validity of their own, and "from the answers". */
    LicDocs.toggleAnswerValidity = function (prefix, kind) {
        $('.' + prefix + '-answers').toggleClass('d-none', !(kind === '1' || kind === '2' || kind === '4'));
        $('.' + prefix + '-answers-only').toggleClass('d-none', kind !== '4');
    };

    LicDocs.readVariants = function ($container) {
        return $container.find('.lic-variant').map(function () {
            const $r = $(this);
            return {
                field: $r.find('.lic-v-field').val().trim(),
                not: $r.find('.lic-v-not').val() === 'true',
                values: list($r.find('.lic-v-values').val()),
                name: $r.find('.lic-v-name').val().trim() || null,
                templateCode: $r.find('.lic-v-template').val() || null,
                documentView: $r.find('.lic-v-view').val().trim() || null
            };
        }).get().filter(function (v) { return v.field; });
    };

    $(function () {
        if (!$('#licDocs').length) {
            return;
        }

        const docModal = new bootstrap.Modal(document.getElementById('docTypeModal'));
        const tplModal = new bootstrap.Modal(document.getElementById('tplModal'));
        let services = [];
        let types = [];
        let regPage = 1;

        MONTHS.forEach(function (m, i) { $('#docEndMonth').append($('<option></option>').val(i + 1).text(m)); });

        function serviceName(code) {
            const service = services.filter(function (s) { return s.code === code; })[0];
            return service ? service.name : code;
        }

        function load() {
            Promise.all([call('GET', 'Services'), LicDocs.loadTemplates()]).then(function (results) {
                services = results[0].data || [];
                const $filter = $('#docTypeService').empty().append('<option value="">All application types</option>');
                const $field = $('#tplFieldService').empty().append('<option value="">Choose an application type</option>');
                services.forEach(function (s) {
                    $filter.append($('<option></option>').val(s.code).text(s.name));
                    $field.append($('<option></option>').val(s.formId || '').text(s.name));
                });
                renderTemplates();
                loadTypes();
                loadRegister();
            }).catch(function (m) { toast('error', m); });
        }

        // ------------------------------------------------------------ document types

        function validityText(t) {
            switch (t.validityKind) {
                case 3: return 'As the licence';
                case 1: return t.durationValue + ' ' + UNITS[t.durationUnit] + (t.durationValue === 1 ? '' : 's');
                case 2: return 'To ' + t.fixedEndDay + ' ' + MONTHS[(t.fixedEndMonth || 1) - 1];
                case 4: return 'From the answers';
                default: return 'For ever';
            }
        }

        function loadTypes() {
            call('GET', 'DocumentTypes', null, { serviceCode: $('#docTypeService').val() || '' }).then(function (res) {
                types = res.data || [];
                const $body = $('#docTypeTable tbody').empty();
                if (!types.length) {
                    $body.append('<tr><td colspan="7" class="text-muted small">No documents yet. A service that issues only its licence needs none.</td></tr>');
                }
                types.forEach(function (t) {
                    const when = ISSUE[t.issueOn] + (t.issueOn === 3 ? ' (' + t.issueFeePurpose + ')' : t.issueOn === 5 ? ' (' + t.issueActionKey + ')' : '')
                        + (t.condition && t.condition.field ? ', if ' + t.condition.field : '');
                    $body.append($('<tr></tr>')
                        .append($('<td></td>').append($('<div class="fw-semibold"></div>').text(t.name))
                            .append($('<div class="small text-muted"></div>').text(serviceName(t.serviceCode) + ' · ' + t.key)))
                        .append($('<td class="small"></td>').text(when))
                        .append($('<td class="small font-monospace"></td>').text(t.numbering === 1 ? t.numberPattern : NUMBERING[t.numbering]))
                        .append($('<td class="small"></td>').text(validityText(t)))
                        .append($('<td class="small"></td>').text((t.templateCode || t.documentView || 'Standard') + (t.variants.length ? ' + ' + t.variants.length + ' variant(s)' : '')))
                        .append($('<td></td>').append(t.isActive ? '<span class="badge bg-success">Active</span>' : '<span class="badge bg-secondary">Off</span>'))
                        .append($('<td class="text-end"></td>').append($('<button type="button" class="btn btn-sm btn-outline-primary">Edit</button>')
                            .on('click', function () { openType(t); }))));
                });
            }).catch(function (m) { toast('error', m); });
        }

        function toggleType() {
            const issueOn = $('#docIssueOn').val();
            $('.doc-issue-fee').toggleClass('d-none', issueOn !== '3');
            $('.doc-issue-action').toggleClass('d-none', issueOn !== '5');
            $('.doc-pattern').toggleClass('d-none', $('#docNumbering').val() !== '1');
            const kind = $('#docValidity').val();
            $('.doc-duration').toggleClass('d-none', kind !== '1' && kind !== '4');
            LicDocs.toggleAnswerValidity('doc', kind);
            $('.doc-fixed').toggleClass('d-none', kind !== '2');
            $('.doc-with-licence').toggleClass('d-none', !($('#docNumbering').val() === '2' || kind === '3'));
        }

        function openType(t) {
            t = t || {};
            const $service = $('#docService').empty().append('<option value="">Select application type</option>');
            services.forEach(function (s) { $service.append($('<option></option>').val(s.code).text(s.name + ' (' + s.code + ')')); });
            $service.val(t.serviceCode || $('#docTypeService').val() || '').prop('disabled', !!t.id);
            $('#docKey').val(t.key || '').prop('disabled', !!t.id);
            $('#docName').val(t.name || '');
            $('#docOrder').val(t.sortOrder || 0);
            $('#docIssueOn').val(String(t.issueOn || 6));
            $('#docIssueFee').val(t.issueFeePurpose || '');
            $('#docIssueAction').val(t.issueActionKey || '');
            $('#docCondField').val(t.condition ? t.condition.field : '');
            $('#docCondNot').val(t.condition && t.condition.not ? 'true' : 'false');
            $('#docCondValues').val(t.condition ? (t.condition.values || []).join(', ') : '');
            $('#docNumbering').val(String(t.numbering || 1));
            $('#docPattern').val(t.numberPattern || '');
            $('#docValidity').val(String(t.validityKind == null ? 3 : t.validityKind));
            $('#docDurationValue').val(t.durationValue || 1);
            $('#docDurationUnit').val(String(t.durationUnit || 3));
            $('#docEndDay').val(t.fixedEndDay || 31);
            $('#docEndMonth').val(String(t.fixedEndMonth || 3));
            LicDocs.setAnswerValidity('doc', t);
            LicDocs.setTemplate('#docTemplate', t.templateCode);
            $('#docView').val(t.documentView || '');
            LicDocs.variantsEditor($('#docVariants'), t.variants);
            $('#docSize').val(t.pageSize || '');
            $('#docLandscape').val(t.landscape ? 'true' : 'false');
            $('#docLabel').val(t.downloadLabel || '');
            $('#docApplicant').prop('checked', t.applicantCanDownload !== false);
            $('#docActive').prop('checked', t.isActive !== false);
            $('#docTypeError').addClass('d-none');
            $('#docTypeModal').data('id', t.id || null);
            toggleType();
            docModal.show();
        }

        $('#docIssueOn, #docNumbering, #docValidity').on('change', toggleType);
        $('#docTypeService').on('change', loadTypes);
        $('#btnDocTypeAdd').on('click', function () { openType(null); });

        $('#docTypeForm').on('submit', function (e) {
            e.preventDefault();
            const kind = parseInt($('#docValidity').val(), 10);
            const issueOn = parseInt($('#docIssueOn').val(), 10);
            const field = $('#docCondField').val().trim();
            call('POST', 'SaveDocumentType', $.extend(LicDocs.readAnswerValidity('doc'), {
                id: $('#docTypeModal').data('id'),
                serviceCode: $('#docService').val(),
                key: $('#docKey').val().trim(),
                name: $('#docName').val().trim(),
                sortOrder: numberOrNull('#docOrder') || 0,
                issueOn: issueOn,
                issueFeePurpose: issueOn === 3 ? $('#docIssueFee').val().trim() || null : null,
                issueActionKey: issueOn === 5 ? $('#docIssueAction').val().trim() || null : null,
                condition: field ? { field: field, not: $('#docCondNot').val() === 'true', values: list($('#docCondValues').val()) } : null,
                numbering: parseInt($('#docNumbering').val(), 10),
                numberPattern: $('#docPattern').val().trim() || null,
                validityKind: kind,
                durationValue: kind === 1 || kind === 4 ? numberOrNull('#docDurationValue') : null,
                durationUnit: kind === 1 || kind === 4 ? parseInt($('#docDurationUnit').val(), 10) : null,
                fixedEndMonth: kind === 2 ? parseInt($('#docEndMonth').val(), 10) : null,
                fixedEndDay: kind === 2 ? numberOrNull('#docEndDay') : null,
                templateCode: $('#docTemplate').val() || null,
                documentView: $('#docView').val().trim() || null,
                variants: LicDocs.readVariants($('#docVariants')),
                pageSize: $('#docSize').val() || null,
                landscape: $('#docLandscape').val() === 'true',
                downloadLabel: $('#docLabel').val().trim() || null,
                applicantCanDownload: $('#docApplicant').is(':checked'),
                isActive: $('#docActive').is(':checked')
            })).then(function () {
                docModal.hide();
                toast('success', 'Document saved.');
                loadTypes();
            }).catch(function (m) {
                $('#docTypeError').removeClass('d-none').text(m);
            });
        });

        // ------------------------------------------------------------ issued documents

        function loadRegister() {
            call('POST', 'Documents', { search: $('#docRegSearch').val().trim() || null, page: regPage, pageSize: PAGE_SIZE }).then(function (res) {
                const data = res.data || { items: [], total: 0 };
                const $body = $('#docRegTable tbody').empty();
                if (!data.items.length) {
                    $body.append('<tr><td colspan="6" class="text-muted small">No documents issued.</td></tr>');
                }
                data.items.forEach(function (d) {
                    const state = d.status === 3 ? ['Revoked', 'bg-danger'] : d.isValid ? ['Valid', 'bg-success'] : ['Not valid', 'bg-secondary'];
                    const $actions = $('<td class="text-end text-nowrap"></td>')
                        .append($('<a class="btn btn-sm btn-outline-secondary me-1" target="_blank" rel="noopener">PDF</a>').attr('href', '/Certificates/DownloadDocument/' + d.id));
                    if (d.status === 1) {
                        $actions.append($('<button type="button" class="btn btn-sm btn-outline-danger">Revoke</button>').on('click', function () { revoke(d); }));
                    }
                    $body.append($('<tr></tr>')
                        .append($('<td></td>').append($('<div class="fw-semibold"></div>').text(d.title)).append($('<div class="small font-monospace text-muted"></div>').text(d.number || '(no number)')))
                        .append($('<td class="small"></td>').text(d.subjectNumber || ''))
                        .append($('<td class="small"></td>').text(date(d.issuedOn)))
                        .append($('<td class="small"></td>').text(date(d.validFrom) + ' – ' + (d.validTo ? date(d.validTo) : 'no end')))
                        .append($('<td></td>').append($('<span class="badge"></span>').addClass(state[1]).text(state[0])))
                        .append($actions));
                });
                $('#docRegCount').text(data.total + ' document(s)');
                $('#docRegPrev').prop('disabled', regPage <= 1);
                $('#docRegNext').prop('disabled', regPage * PAGE_SIZE >= data.total);
            }).catch(function (m) { toast('error', m); });
        }

        function revoke(d) {
            AppDialog.prompt({
                title: 'Revoke ' + d.title + (d.number ? ' ' + d.number : ''),
                message: 'The document is no longer valid once revoked.',
                label: 'Why is it revoked?',
                required: true,
                requiredMessage: 'Give the reason for revoking.',
                confirmText: 'Revoke',
                variant: 'danger'
            }).then(function (reason) {
                if (!reason) {
                    return;
                }
                call('POST', 'RevokeDocument', { reason: reason }, { id: d.id })
                    .then(function () { toast('success', 'Revoked.'); loadRegister(); })
                    .catch(function (m) { toast('error', m); });
            });
        }

        $('#docRegRun').on('click', function () { regPage = 1; loadRegister(); });
        $('#docRegSearch').on('keydown', function (e) { if (e.key === 'Enter') { e.preventDefault(); regPage = 1; loadRegister(); } });
        $('#docRegPrev').on('click', function () { regPage = Math.max(1, regPage - 1); loadRegister(); });
        $('#docRegNext').on('click', function () { regPage++; loadRegister(); });

        // ------------------------------------------------------------ templates

        function renderTemplates() {
            const $body = $('#tplTable tbody').empty();
            if (!LicDocs.templates.length) {
                $body.append('<tr><td colspan="6" class="text-muted small">No templates yet.</td></tr>');
            }
            LicDocs.templates.forEach(function (t) {
                $body.append($('<tr></tr>')
                    .append($('<td class="fw-semibold"></td>').text(t.name))
                    .append($('<td class="small font-monospace"></td>').text(t.code))
                    .append($('<td class="small"></td>').text((t.pageSize || 'A4') + (t.landscape ? ' landscape' : '')))
                    .append($('<td class="small"></td>').text(date(t.lastModifiedOn)))
                    .append($('<td></td>').append(t.isActive ? '<span class="badge bg-success">Active</span>' : '<span class="badge bg-secondary">Off</span>'))
                    .append($('<td class="text-end"></td>').append($('<button type="button" class="btn btn-sm btn-outline-primary">Edit</button>')
                        .on('click', function () { openTemplate(t); }))));
            });
        }

        SNIPPETS.forEach(function (s, i) {
            if (i === 0) {
                $('#tplSnippet').append('<option value="">Choose…</option>');
            }
            $('#tplSnippet').append($('<option></option>').val(i).text(s[0]));
        });

        function insert(text) {
            const area = document.getElementById('tplBody');
            const start = area.selectionStart || 0;
            const end = area.selectionEnd || 0;
            area.value = area.value.slice(0, start) + text + area.value.slice(end);
            area.focus();
            area.selectionStart = area.selectionEnd = start + text.length;
        }

        $('#tplSnippet').on('change', function () {
            const index = $(this).val();
            if (index !== '') {
                insert(SNIPPETS[parseInt(index, 10)][1]);
            }
            $(this).val('');
        });

        $('#tplFieldService').on('change', function () {
            const formId = $(this).val();
            const $fields = $('#tplFields').empty();
            if (!formId) {
                return;
            }
            call('GET', 'FormFields', null, { formId: formId }).then(function (res) {
                (res.data || []).forEach(function (f) {
                    const isFile = f.type === 'file' || f.type === 'signaturepad';
                    const isRows = f.type === 'paneldynamic' || f.type === 'matrixdynamic';
                    // Choices print their text as the form showed it (the value stays for conditions)
                    const isChoice = ['dropdown', 'radiogroup', 'checkbox', 'tagbox', 'imagepicker', 'ranking', 'rating', 'boolean'].indexOf(f.type) >= 0;
                    const code = isFile ? '<img src="{{ data.' + f.name + ' | image }}" alt="' + (f.title || f.name).replace(/"/g, '') + '" style="width:110px;" />'
                        : isRows ? '{% for row in data.' + f.name + ' %}{{ forloop.index }}. {% endfor %}'
                        : '{{ data.' + f.name + (f.inputType === 'date' ? ' | day' : isChoice ? ' | label' : '') + ' }}';
                    $fields.append($('<button type="button" class="btn btn-sm btn-light border"></button>').text(f.title || f.name).attr('title', code)
                        .on('click', function () { insert(code); }));
                });
            }).catch(function (m) { toast('error', m); });
        });

        function openTemplate(t) {
            t = t || {};
            $('#tplCode').val(t.code || '').prop('disabled', !!t.id);
            $('#tplName').val(t.name || '');
            $('#tplSize').val(t.pageSize || 'A4');
            $('#tplLandscape').val(t.landscape ? 'true' : 'false');
            $('#tplActive').prop('checked', t.isActive !== false);
            $('#tplBody').val(t.body || '<table style="width:100%">\n  <tr>\n    <td><h2>{{ document.name }}</h2><div>No. {{ document.number }}</div></td>\n'
                + '    <td style="width:120px;text-align:center"><img src="{{ qr_image }}" alt="QR code" style="width:100px;height:100px;" /><div>Scan to verify</div></td>\n  </tr>\n</table>\n'
                + '<p>This is to certify that <strong>{{ application.applicant_name }}</strong> …</p>\n');
            $('#tplCss').val(t.css || '');
            $('#tplError, #tplPreviewError').addClass('d-none');
            $('#tplFrame').attr('srcdoc', '');
            $('#tplModal').data('id', t.id || null);
            tplModal.show();
        }

        $('#btnTplAdd').on('click', function () { openTemplate(null); });

        $('#tplPreview').on('click', function () {
            $('#tplPreviewError').addClass('d-none');
            call('POST', 'PreviewTemplate', {
                body: $('#tplBody').val(),
                css: $('#tplCss').val() || null,
                applicationNumber: $('#tplApp').val().trim() || null,
                title: $('#tplName').val().trim() || null
            }).then(function (res) {
                const page = '<!DOCTYPE html><html><head><meta charset="utf-8" /><style>body{font-family:"Segoe UI",Arial,sans-serif;font-size:13px;color:#1f2937;margin:24px;}'
                    + 'table{border-collapse:collapse;}th,td{vertical-align:top;}' + (res.data.css || '') + '</style></head><body>' + res.data.html + '</body></html>';
                $('#tplFrame').attr('srcdoc', page);
            }).catch(function (m) {
                $('#tplPreviewError').removeClass('d-none').text(m);
            });
        });

        $('#tplForm').on('submit', function (e) {
            e.preventDefault();
            call('POST', 'SaveTemplate', {
                id: $('#tplModal').data('id'),
                code: $('#tplCode').val().trim(),
                name: $('#tplName').val().trim(),
                body: $('#tplBody').val(),
                css: $('#tplCss').val() || null,
                pageSize: $('#tplSize').val(),
                landscape: $('#tplLandscape').val() === 'true',
                isActive: $('#tplActive').is(':checked')
            }).then(function () {
                tplModal.hide();
                toast('success', 'Template saved.');
                return LicDocs.loadTemplates().then(renderTemplates);
            }).catch(function (m) {
                $('#tplError').removeClass('d-none').text(m);
            });
        });

        load();
    });
})(window, jQuery);
