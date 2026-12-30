/* Licences page: the licence / certificate rules per application type, and the register of licences issued. */
(function (window, $) {
    'use strict';

    const MONTHS = ['January', 'February', 'March', 'April', 'May', 'June', 'July', 'August', 'September', 'October', 'November', 'December'];
    const STATES = {
        1: ['Valid', 'bg-success'], 2: ['Renewal open', 'bg-info text-dark'], 3: ['In grace period', 'bg-warning text-dark'],
        4: ['Expired', 'bg-danger'], 5: ['Not renewable', 'bg-secondary']
    };
    const STATUS = { 1: 'Active', 2: 'Renewed', 3: 'Revoked', 4: 'Replaced' };
    const PAGE_SIZE = 25;

    $(function () {
        if (!$('#licPage').length) {
            return;
        }

        const modal = new bootstrap.Modal(document.getElementById('licRulesModal'));
        let services = [];
        let forms = [];
        let rules = [];
        let page = 1;

        function toast(type, message) {
            if (window.toastr) {
                window.toastr[type](message);
            } else {
                window.alert(message);
            }
        }

        function token() {
            return $('input[name="__RequestVerificationToken"]').first().val();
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
                    headers: type === 'POST' ? { RequestVerificationToken: token() } : {}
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

        function serviceName(code) {
            const service = services.filter(function (s) { return s.code === code; })[0];
            return service ? service.name : code;
        }

        function validityText(r) {
            if (r.validityKind === 1) {
                return r.durationValue + ' ' + ({ 1: 'day(s)', 2: 'month(s)', 3: 'year(s)' }[r.durationUnit] || '') + ' from issue';
            }
            if (r.validityKind === 2) {
                return 'to ' + r.fixedEndDay + ' ' + MONTHS[r.fixedEndMonth - 1] + ' every year';
            }
            if (r.validityKind === 4) {
                return 'from the answers' + (r.maxValidDays ? ', at most ' + r.maxValidDays + ' days' : '');
            }
            return 'no expiry';
        }

        function renewalText(r) {
            if (r.validityKind === 0) {
                return '—';
            }
            return (r.renewalOpensDaysBefore != null ? 'opens ' + r.renewalOpensDaysBefore + ' days before' : 'any time before expiry')
                + (r.graceDays ? ', grace ' + r.graceDays + ' days' : '')
                + (r.renewableAfterGrace ? ', late after that' : '')
                + ({ 2: '; renewal form', 3: '; fee only (' + (r.renewalFeePurpose || '') + ')' }[r.renewalMode] || '');
        }

        // ---------------------------------------------------------------- rules

        function loadRules() {
            return call('GET', 'Rules').then(function (res) {
                rules = res.data || [];
                const $body = $('#licRulesTable tbody').empty();
                if (!rules.length) {
                    $body.append('<tr><td colspan="7" class="text-center text-muted py-4">No application type issues licences yet.</td></tr>');
                }
                rules.forEach(function (r) {
                    $body.append($('<tr></tr>').append(
                        $('<td></td>').text(serviceName(r.serviceCode)).append($('<div class="small text-muted"></div>').text(r.serviceCode)),
                        $('<td></td>').text(r.name).append(r.isActive ? '' : ' <span class="badge bg-secondary">Inactive</span>'),
                        $('<td class="small"></td>').text({ 2: 'When generated', 3: 'When ' + (r.issueFeePurpose || 'the fee') + ' is paid', 4: 'When the workflow finishes', 5: 'On button ' + (r.issueActionKey || '') }[r.issueOn] || 'At final approval'),
                        $('<td class="small"></td>').text(validityText(r)),
                        $('<td class="small"></td>').text(renewalText(r)),
                        $('<td></td>').append($('<code></code>').text(r.numberPattern)),
                        $('<td class="text-end"></td>').append($('<button type="button" class="btn btn-sm btn-light" title="Edit" aria-label="Edit"><i class="fa fa-pen"></i></button>')
                            .on('click', function () { open(r); }))));
                });
            }).catch(function (m) { toast('error', m); });
        }

        function toggleFields() {
            const kind = $('#licValidity').val();
            $('.lic-duration').toggleClass('d-none', kind !== '1' && kind !== '4');
            if (window.LicDocs) {
                window.LicDocs.toggleAnswerValidity('lic', kind);
            }
            $('.lic-extend').toggleClass('d-none', kind === '0' || !$('#licExtend').is(':checked'));
            $('.lic-fixed').toggleClass('d-none', kind !== '2');
            $('.lic-renewal').toggleClass('d-none', kind === '0');
            const mode = $('#licMode').val();
            $('.lic-mode-form').toggleClass('d-none', kind === '0' || mode !== '2');
            $('.lic-mode-fee').toggleClass('d-none', kind === '0' || mode !== '3');
            $('.lic-mode-same').toggleClass('d-none', kind === '0' || mode === '3');
            $('.lic-issue-fee').toggleClass('d-none', $('#licIssueOn').val() !== '3');
            $('.lic-issue-action').toggleClass('d-none', $('#licIssueOn').val() !== '5');
            $('.lic-amend').toggleClass('d-none', !$('#licAmend').is(':checked'));
            const earlier = $('#licExisting').val().trim() !== '';
            $('.lic-earlier').toggleClass('d-none', !earlier);
            const reformats = $('#licRenewalNumbering').val() === '3' && kind !== '0'
                || earlier && ($('#licMigratedNumbering').val() === '3' || $('#licEarlierNumbering').val() === '3');
            $('.lic-reformat').toggleClass('d-none', !reformats);
        }

        /** Rows of carried values: name, where each version takes it from, label. */
        function carriedRow(v) {
            v = v || {};
            const $row = $('<div class="d-flex gap-1 mb-1 lic-carried-row"></div>');
            $row.append(
                $('<input class="form-control form-control-sm font-monospace lic-carried-key" maxlength="50" placeholder="renewalAmount" />').val(v.key || ''),
                $('<input class="form-control form-control-sm font-monospace lic-carried-from" maxlength="200" placeholder="data.renewalAmount or reports.assessment.amount" />').val(v.from || ''),
                $('<input class="form-control form-control-sm lic-carried-label" maxlength="100" placeholder="Label (e.g. Renewal amount)" />').val(v.label || ''),
                $('<button type="button" class="btn btn-sm btn-outline-danger" title="Remove" aria-label="Remove"><i class="fa fa-times"></i></button>')
                    .on('click', function () { $row.remove(); }));
            return $row;
        }

        /** Rows of types of change: the type question's answer, a label, the questions it opens. */
        function amendTypeRow(t) {
            t = t || {};
            const $row = $('<div class="d-flex gap-1 mb-1 lic-amend-type"></div>');
            $row.append(
                $('<input class="form-control form-control-sm font-monospace lic-amend-value" maxlength="100" placeholder="name" style="max-width:8rem" />').val(t.value || ''),
                $('<input class="form-control form-control-sm lic-amend-label" maxlength="100" placeholder="Change of name" style="max-width:10rem" />').val(t.label || ''),
                $('<input class="form-control form-control-sm font-monospace lic-amend-fields" maxlength="2000" placeholder="tradeName, ownerName" />').val(t.fields || ''),
                $('<button type="button" class="btn btn-sm btn-outline-danger" title="Remove" aria-label="Remove"><i class="fa fa-times"></i></button>')
                    .on('click', function () { $row.remove(); }));
            return $row;
        }

        /** Extension rules: when [question] [is / is not] [values], at most [n] days ([or question]), [n] times. */
        function extendRuleRow(r) {
            r = r || {};
            const $row = $('<div class="input-group input-group-sm mb-1 lic-extend-rule"></div>');
            $row.append(
                '<span class="input-group-text">When</span>',
                $('<input class="form-control font-monospace lic-x-field" maxlength="200" placeholder="data.licenceType" aria-label="Question" />').val(r.field || ''),
                $('<select class="form-select lic-x-not" style="max-width:6rem" aria-label="Is or is not"><option value="false">is</option><option value="true">is not</option></select>').val(r.not ? 'true' : 'false'),
                $('<input class="form-control lic-x-values" maxlength="500" placeholder="Temporary, Seasonal" aria-label="Values" />').val((r.values || []).join(', ')),
                '<span class="input-group-text">at most</span>',
                $('<input class="form-control lic-x-days" type="number" min="1" max="36600" style="max-width:6rem" placeholder="days" aria-label="Longest extension (days)" />').val(r.maxDays == null ? '' : r.maxDays),
                $('<input class="form-control font-monospace lic-x-maxfield" maxlength="100" style="max-width:9rem" placeholder="or question" aria-label="Longest extension from an answer" />').val(r.maxField || ''),
                $('<input class="form-control lic-x-count" type="number" min="1" max="100" style="max-width:5rem" placeholder="times" aria-label="At most … extensions" />').val(r.maxCount == null ? '' : r.maxCount),
                $('<button type="button" class="btn btn-outline-danger" title="Remove" aria-label="Remove"><i class="fa fa-trash"></i></button>')
                    .on('click', function () { $row.remove(); }));
            return $row;
        }

        function extendRulesEditor(rules) {
            const $container = $('#licExtendRules').empty();
            const $rows = $('<div></div>').appendTo($container);
            (rules || []).forEach(function (r) { $rows.append(extendRuleRow(r)); });
            $('<button type="button" class="btn btn-sm btn-outline-secondary"><i class="fa fa-plus me-1"></i>Add rule</button>')
                .on('click', function () { $rows.append(extendRuleRow()); })
                .appendTo($container);
        }

        function readExtendRules() {
            function int(v) { return v === '' ? null : parseInt(v, 10); }
            return $('#licExtendRules .lic-extend-rule').map(function () {
                const $r = $(this);
                return {
                    field: $r.find('.lic-x-field').val().trim(),
                    not: $r.find('.lic-x-not').val() === 'true',
                    values: $r.find('.lic-x-values').val().split(',').map(function (v) { return v.trim(); }).filter(Boolean),
                    maxDays: int($r.find('.lic-x-days').val()),
                    maxField: $r.find('.lic-x-maxfield').val().trim() || null,
                    maxCount: int($r.find('.lic-x-count').val())
                };
            }).get().filter(function (r) { return r.field; });
        }

        function readAmendTypes() {
            return $('#licAmendTypes .lic-amend-type').map(function () {
                const $r = $(this);
                return { value: $r.find('.lic-amend-value').val().trim(), label: $r.find('.lic-amend-label').val().trim() || null, fields: $r.find('.lic-amend-fields').val().trim() };
            }).get().filter(function (t) { return t.value || t.fields; });
        }

        function readCarried() {
            return $('#licCarried .lic-carried-row').map(function () {
                const $r = $(this);
                return { key: $r.find('.lic-carried-key').val().trim(), from: $r.find('.lic-carried-from').val().trim() || null, label: $r.find('.lic-carried-label').val().trim() || null };
            }).get().filter(function (v) { return v.key || v.from; });
        }

        function open(r) {
            r = r || {};
            const $service = $('#licService').empty().append('<option value="">Select application type</option>');
            services.forEach(function (s) {
                const used = rules.some(function (x) { return x.serviceCode === s.code && x.serviceCode !== r.serviceCode; });
                if (!used) {
                    $service.append($('<option></option>').val(s.code).text(s.name + ' (' + s.code + ')'));
                }
            });
            $service.val(r.serviceCode || '').prop('disabled', !!r.id);
            $('#licName').val(r.name || '');
            $('#licIssueOn').val(String(r.issueOn || 1));
            $('#licPattern').val(r.numberPattern || '{service}/{fy}/{seq:5}');
            $('#licValidity').val(String(r.validityKind || 0));
            $('#licDurationValue').val(r.durationValue || 1);
            $('#licDurationUnit').val(String(r.durationUnit || 3));
            $('#licEndDay').val(r.fixedEndDay || 31);
            $('#licEndMonth').val(String(r.fixedEndMonth || 3));
            $('#licShortPeriod').val(r.shortPeriodDays == null ? '' : r.shortPeriodDays);
            $('#licOpens').val(r.renewalOpensDaysBefore == null ? '' : r.renewalOpensDaysBefore);
            $('#licGrace').val(r.graceDays || 0);
            $('#licOpensMonths').val(r.renewalOpensMonthsBefore == null ? '' : r.renewalOpensMonthsBefore);
            $('#licOpensDay').val(r.renewalOpensOnDay == null ? '' : r.renewalOpensOnDay);
            $('#licGraceMonths').val(r.graceMonths == null ? '' : r.graceMonths);
            $('#licGraceDay').val(r.graceEndsOnDay == null ? '' : r.graceEndsOnDay);
            $('#licStart').val(String(r.renewalStart || 1));
            $('#licAfterGrace').prop('checked', !!r.renewableAfterGrace);
            $('#licReminders').val(r.reminderDays || '');
            $('#licMode').val(String(r.renewalMode || 1));
            const $form = $('#licRenewalForm').empty().append('<option value="">Select the renewal form</option>');
            forms.forEach(function (f) { $form.append($('<option></option>').val(f.id).text(f.name)); });
            $form.val(r.renewalFormId || '');
            $('#licFeePurpose').val(r.renewalFeePurpose || 'renewal');
            $('#licActive').prop('checked', r.isActive !== false);
            $('#licIssueFee').val(r.issueFeePurpose || '');
            $('#licRenewalNumbering').val(String(r.renewalNumbering || 1));
            $('#licEarlierNumbering').val(String(r.earlierNumbering || 2));
            $('#licMigratedNumbering').val(String(r.migratedNumbering || 2));
            $('#licEarlierMustMatch').prop('checked', !!r.earlierMustMatchRecords);
            $('#licReformat').val(r.reformatPattern || '');
            $('#licOldSerial').val(r.oldSerialPattern || '');
            const $carried = $('#licCarried').empty();
            (r.carriedValues || []).forEach(function (v) { $carried.append(carriedRow(v)); });
            $('#licRenewalFields').val(r.renewalEditableFields || '');
            $('#licAmend').prop('checked', !!r.amendmentsAllowed);
            $('#licAmendDue').prop('checked', !!r.amendmentWhileRenewalDue);
            $('#licAmendFields').val(r.amendmentFields || '');
            $('#licAmendTypeField').val(r.amendmentTypeField || '');
            const $types = $('#licAmendTypes').empty();
            (r.amendmentTypes || []).forEach(function (t) { $types.append(amendTypeRow(t)); });
            $('#licExisting').val(r.existingNumberField || '');
            $('#licDocView').val(r.documentView || '');
            $('#licDocSize').val(r.documentPageSize || 'A4');
            $('#licDocLandscape').val(r.documentLandscape ? 'true' : 'false');
            $('#licDocLabel').val(r.documentLabel || '');
            $('#licApplicantDownload').prop('checked', r.applicantCanDownload !== false);
            $('#licIssueAction').val(r.issueActionKey || '');
            $('#licExtend').prop('checked', !!r.extensionsAllowed);
            $('#licExtendFields').val(r.extensionFields || '');
            $('#licExtendTo').val(r.extensionToField || '');
            $('#licExtendDays').val(r.extensionDaysField || '');
            $('#licExtendMax').val(r.extensionMaxDays == null ? '' : r.extensionMaxDays);
            $('#licExtendMaxField').val(r.extensionMaxField || '');
            $('#licExtendCount').val(r.extensionMaxCount == null ? '' : r.extensionMaxCount);
            extendRulesEditor(r.extensionRules);
            if (window.LicDocs) {
                window.LicDocs.setAnswerValidity('lic', r);
            }
            // Designed templates and variants by answer (licences-documents.js)
            if (window.LicDocs) {
                window.LicDocs.setTemplate('#licDocTemplate', r.templateCode);
                window.LicDocs.variantsEditor($('#licVariants'), r.variants);
            }
            $('#licRulesError').addClass('d-none');
            $('#licRulesModal').data('id', r.id || null);
            toggleFields();
            modal.show();
        }

        function number(selector) {
            const value = $(selector).val();
            return value === '' ? null : parseInt(value, 10);
        }

        MONTHS.forEach(function (m, i) { $('#licEndMonth').append($('<option></option>').val(i + 1).text(m)); });
        $('#licValidity, #licMode, #licIssueOn, #licAmend, #licExtend, #licRenewalNumbering, #licEarlierNumbering, #licMigratedNumbering').on('change', toggleFields);
        $('#licExisting').on('input', toggleFields);
        $('#licCarriedAdd').on('click', function () { $('#licCarried').append(carriedRow()); });
        $('#licAmendTypeAdd').on('click', function () { $('#licAmendTypes').append(amendTypeRow()); });
        $('#btnLicAdd').on('click', function () { open(null); });

        $('#licRulesForm').on('submit', function (e) {
            e.preventDefault();
            const kind = parseInt($('#licValidity').val(), 10);
            const extend = $('#licExtend').is(':checked') && kind !== 0;
            call('POST', 'SaveRules', $.extend(window.LicDocs ? window.LicDocs.readAnswerValidity('lic') : {}, {
                id: $('#licRulesModal').data('id'),
                extensionsAllowed: extend,
                extensionFields: extend ? $('#licExtendFields').val().trim() || null : null,
                extensionToField: extend ? $('#licExtendTo').val().trim() || null : null,
                extensionDaysField: extend ? $('#licExtendDays').val().trim() || null : null,
                extensionMaxDays: extend ? number('#licExtendMax') : null,
                extensionMaxField: extend ? $('#licExtendMaxField').val().trim() || null : null,
                extensionMaxCount: extend ? number('#licExtendCount') : null,
                extensionRules: extend ? readExtendRules() : [],
                serviceCode: $('#licService').val(),
                name: $('#licName').val().trim(),
                issueOn: parseInt($('#licIssueOn').val(), 10),
                numberPattern: $('#licPattern').val().trim(),
                validityKind: kind,
                durationValue: kind === 1 || kind === 4 ? number('#licDurationValue') : null,
                durationUnit: kind === 1 || kind === 4 ? parseInt($('#licDurationUnit').val(), 10) : null,
                fixedEndMonth: kind === 2 ? parseInt($('#licEndMonth').val(), 10) : null,
                fixedEndDay: kind === 2 ? number('#licEndDay') : null,
                shortPeriodDays: kind === 2 ? number('#licShortPeriod') : null,
                renewalOpensDaysBefore: number('#licOpens'),
                graceDays: number('#licGrace') || 0,
                renewalOpensMonthsBefore: number('#licOpensMonths'),
                renewalOpensOnDay: number('#licOpensDay'),
                graceMonths: number('#licGraceMonths'),
                graceEndsOnDay: number('#licGraceDay'),
                renewableAfterGrace: $('#licAfterGrace').is(':checked'),
                renewalStart: parseInt($('#licStart').val(), 10),
                reminderDays: $('#licReminders').val().trim() || null,
                renewalMode: parseInt($('#licMode').val(), 10),
                renewalFormId: $('#licRenewalForm').val() || null,
                renewalFeePurpose: $('#licFeePurpose').val().trim() || null,
                issueFeePurpose: $('#licIssueOn').val() === '3' ? $('#licIssueFee').val().trim() || null : null,
                renewalNumbering: parseInt($('#licRenewalNumbering').val(), 10),
                earlierNumbering: parseInt($('#licEarlierNumbering').val(), 10),
                migratedNumbering: parseInt($('#licMigratedNumbering').val(), 10),
                earlierMustMatchRecords: $('#licEarlierMustMatch').is(':checked') && $('#licExisting').val().trim() !== '',
                reformatPattern: $('#licReformat').val().trim() || null,
                oldSerialPattern: $('#licOldSerial').val().trim() || null,
                carriedValues: readCarried(),
                renewalEditableFields: $('#licRenewalFields').val().trim() || null,
                amendmentsAllowed: $('#licAmend').is(':checked'),
                amendmentWhileRenewalDue: $('#licAmendDue').is(':checked'),
                amendmentFields: $('#licAmendFields').val().trim() || null,
                amendmentTypeField: $('#licAmendTypeField').val().trim() || null,
                amendmentTypes: readAmendTypes(),
                existingNumberField: $('#licExisting').val().trim() || null,
                documentView: $('#licDocView').val().trim() || null,
                documentPageSize: $('#licDocSize').val(),
                documentLandscape: $('#licDocLandscape').val() === 'true',
                documentLabel: $('#licDocLabel').val().trim() || null,
                applicantCanDownload: $('#licApplicantDownload').is(':checked'),
                issueActionKey: $('#licIssueOn').val() === '5' ? $('#licIssueAction').val().trim() || null : null,
                templateCode: $('#licDocTemplate').val() || null,
                variants: window.LicDocs ? window.LicDocs.readVariants($('#licVariants')) : [],
                isActive: $('#licActive').is(':checked')
            })).then(function () {
                modal.hide();
                toast('success', 'Licence rules saved.');
                loadRules();
            }).catch(function (m) {
                $('#licRulesError').removeClass('d-none').text(m);
            });
        });

        // ---------------------------------------------------------------- renewal fees

        const feeModal = new bootstrap.Modal(document.getElementById('licFeeModal'));

        /** Fee lines live in ATOGRegistration.Payment: Payments' relay (/Admin/PaymentSettings/*) is used. */
        function payCall(type, action, body, query) {
            return new Promise(function (resolve, reject) {
                $.ajax({
                    url: '/Admin/PaymentSettings/' + action + (query ? '?' + $.param(query) : ''),
                    type: type,
                    contentType: 'application/json',
                    dataType: 'json',
                    cache: false,
                    data: type === 'POST' ? JSON.stringify(body || {}) : undefined,
                    headers: type === 'POST' ? { RequestVerificationToken: token() } : {}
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

        function currentFeeRule() {
            const code = $('#licFeeService').val();
            return rules.filter(function (r) { return r.serviceCode === code; })[0] || null;
        }

        /** Application types whose licences expire (renewable); a fee-only renewal suggests its purpose. */
        function fillFeeServices() {
            const $select = $('#licFeeService');
            const selected = $select.val();
            $select.empty();
            const renewable = rules.filter(function (r) { return r.validityKind !== 0; });
            if (!renewable.length) {
                $select.append('<option value="">No application type with renewable licences</option>');
            }
            renewable.forEach(function (r) {
                $select.append($('<option></option>').val(r.serviceCode).text(serviceName(r.serviceCode) + ' (' + r.serviceCode + ')'));
            });
            if (selected && renewable.some(function (r) { return r.serviceCode === selected; })) {
                $select.val(selected);
            }
            const rule = currentFeeRule();
            $('#licFeeTryPurpose').val(rule && rule.renewalMode === 3 && rule.renewalFeePurpose ? rule.renewalFeePurpose : 'payment');
        }

        function loadFees() {
            const service = $('#licFeeService').val();
            const $body = $('#licFeeTable tbody').empty();
            $('#licFeeOthers').text('');
            if (!service) {
                $body.append('<tr><td colspan="6" class="text-center text-muted py-4">Add licence rules with a validity first.</td></tr>');
                return Promise.resolve();
            }
            return payCall('GET', 'Fees', null, { serviceCode: service }).then(function (res) {
                const lines = res.data || [];
                const renewal = lines.filter(function (f) { return f.appliesTo === 2; });
                const shared = lines.filter(function (f) { return f.appliesTo === 0 && f.isActive; });
                if (!renewal.length) {
                    $body.append('<tr><td colspan="6" class="text-center text-muted py-4">No renewal-only fee lines.</td></tr>');
                }
                renewal.forEach(function (f) {
                    const bounds = FeeLineDialog.bounds(f);
                    $body.append($('<tr></tr>').toggleClass('text-muted', !f.isActive).append(
                        $('<td></td>').append($('<code></code>').text(f.purpose)),
                        $('<td></td>').text(f.label),
                        $('<td></td>').append(FeeLineDialog.describe(f)),
                        $('<td class="small"></td>').text(bounds || '—'),
                        $('<td></td>').text(f.isActive ? 'Yes' : 'No'),
                        $('<td class="text-end text-nowrap"></td>').append(
                            $('<button type="button" class="btn btn-sm btn-outline-primary me-1" title="Edit" aria-label="Edit"><i class="fa fa-pen"></i></button>')
                                .on('click', function () { openFee(f.id); }),
                            $('<button type="button" class="btn btn-sm btn-outline-danger" title="Delete" aria-label="Delete"><i class="fa fa-trash"></i></button>')
                                .on('click', function () { deleteFee(f.id); }))));
                });
                if (shared.length) {
                    $('#licFeeOthers').text(shared.length + ' fee line(s) for all applications (' + shared.map(function (f) { return f.label; }).join(', ')
                        + ') are charged on renewals too; they are set under Payments → Fees.');
                }
            }).catch(function (m) { toast('error', m); });
        }

        function openFee(id) {
            const service = $('#licFeeService').val();
            if (!service) {
                toast('error', 'Add licence rules with a validity first.');
                return;
            }
            FeeLineDialog.open({
                modal: feeModal, $container: $('#licFeeFormContainer'), serviceCode: service, id: id,
                appliesTo: 2, purpose: $('#licFeeTryPurpose').val().trim() || 'payment', onSaved: loadFees
            });
        }

        function deleteFee(id) {
            AppDialog.confirm({
                title: 'Delete renewal fee line',
                message: 'Payments already made keep their amounts.',
                confirmText: 'Delete',
                variant: 'danger'
            }).then(function (ok) {
                if (!ok) {
                    return;
                }
                payCall('POST', 'DeleteFee', {}, { id: id })
                    .then(function (res) { toast('success', res.message || 'Deleted.'); loadFees(); })
                    .catch(function (m) { toast('error', m); });
            });
        }

        $('#licFeesTab').on('shown.bs.tab', function () { fillFeeServices(); loadFees(); });
        $('#licFeeService').on('change', function () { fillFeeServices(); loadFees(); });
        $('#btnLicFeeAdd').on('click', function () { openFee(null); });
        $('#licFeeTryRun').on('click', function () {
            const data = $('#licFeeTryData').val().trim();
            if (data) {
                try {
                    JSON.parse(data);
                } catch (err) {
                    toast('error', 'The form data must be valid JSON.');
                    return;
                }
            }
            payCall('POST', 'PreviewFee', {
                serviceCode: $('#licFeeService').val(),
                purpose: $('#licFeeTryPurpose').val().trim() || 'payment',
                dataJson: data || null
            }, { renewalDaysLate: Math.max(0, parseInt($('#licFeeTryDays').val(), 10) || 0) }).then(function (res) {
                const q = res.data;
                const $out = $('#licFeeTryResult').empty();
                q.lines.forEach(function (l) {
                    $out.append($('<div></div>').text(l.label + ': ' + FeeLineDialog.money(l.amount) + (l.detail ? ' (' + l.detail + ')' : '')));
                });
                $out.append($('<div class="fw-semibold"></div>').text('Total: ' + FeeLineDialog.money(q.total)));
                if (q.reason) {
                    $out.append($('<div class="text-danger"></div>').text(q.reason));
                }
            }).catch(function (m) { toast('error', m); });
        });

        // ---------------------------------------------------------------- register

        function loadRegister() {
            const state = $('#licRegState').val();
            return call('POST', 'Register', {
                serviceCode: $('#licRegService').val() || null,
                renewalState: state === '' ? null : parseInt(state, 10),
                search: $('#licRegSearch').val().trim() || null,
                page: page,
                pageSize: PAGE_SIZE
            }).then(function (res) {
                const data = res.data;
                $('#licRegCount').text(data.total + ' licence(s)');
                $('#licRegPrev').prop('disabled', page <= 1);
                $('#licRegNext').prop('disabled', page * PAGE_SIZE >= data.total);
                const $body = $('#licRegTable tbody').empty();
                if (!data.items.length) {
                    $body.append('<tr><td colspan="6" class="text-center text-muted py-4">No licences found.</td></tr>');
                }
                data.items.forEach(function (l) {
                    const state = l.status === 1 ? (STATES[l.renewal.state] || ['', '']) : [STATUS[l.status], 'bg-secondary'];
                    const $actions = $('<td class="text-end text-nowrap"></td>');
                    $actions.append($('<button type="button" class="btn btn-sm btn-outline-secondary me-1" title="History" aria-label="History"><i class="fa fa-clock-rotate-left"></i></button>')
                        .on('click', function () { history(l); }));
                    if (l.status === 1) {
                        $actions.append($('<button type="button" class="btn btn-sm btn-outline-danger" title="Revoke" aria-label="Revoke"><i class="fa fa-ban"></i></button>')
                            .on('click', function () { revoke(l); }));
                    }
                    $body.append($('<tr></tr>').append(
                        $('<td></td>').append($('<code></code>').text(l.licenceNumber), l.version > 1 ? $('<span class="small text-muted ms-1"></span>').text('v' + l.version) : '',
                            l.isImported ? $('<span class="badge bg-info text-dark ms-1">Imported</span>') : '',
                            $('<div class="small text-muted"></div>').text(l.name),
                            l.earlierNumber ? $('<div class="small text-muted"></div>').text('Earlier: ' + l.earlierNumber) : ''),
                        $('<td></td>').text(l.isImported ? (l.holderName || 'Old records') : l.subjectNumber || l.subjectId),
                        $('<td class="small"></td>').text(date(l.issuedOn)),
                        $('<td class="small"></td>').text(date(l.validFrom) + (l.validTo ? ' – ' + date(l.validTo) : ' onwards')),
                        $('<td></td>').append($('<span class="badge"></span>').addClass(state[1]).text(state[0]),
                            l.renewal.isLate && l.status === 1 ? $('<div class="small text-muted"></div>').text(l.renewal.daysLate + ' days late') : '',
                            l.renewalSubjectId ? $('<div class="small text-muted"></div>').text('Renewal in progress') : '',
                            l.revokedReason ? $('<div class="small text-muted"></div>').text(l.revokedReason) : ''),
                        $actions));
                });
            }).catch(function (m) { toast('error', m); });
        }

        /** Every version of the licence (oldest first): numbers, validity and the carried values with their revisions. */
        function history(l) {
            const $body = $('#licHistoryBody').empty().append($('<div class="text-muted small"></div>').text('Loading…'));
            $('#licHistoryModalLabel').text('History of ' + l.licenceNumber);
            bootstrap.Modal.getOrCreateInstance(document.getElementById('licHistoryModal')).show();
            call('GET', 'History', null, { id: l.id }).then(function (res) {
                const rows = res.data || [];
                const keys = [];
                rows.forEach(function (r) { Object.keys(r.values || {}).forEach(function (k) { if (keys.indexOf(k) < 0) { keys.push(k); } }); });
                const $table = $('<table class="table table-sm align-middle mb-0 small"></table>');
                const $head = $('<tr></tr>').append('<th>Version</th><th>Number</th><th>What</th><th>Valid</th><th>Status</th>');
                keys.forEach(function (k) { $head.append($('<th></th>').text(k)); });
                $table.append($('<thead class="table-light"></thead>').append($head));
                const $rows = $('<tbody></tbody>').appendTo($table);
                let last = {};
                rows.forEach(function (r) {
                    const $tr = $('<tr></tr>').append(
                        $('<td></td>').text(r.version),
                        $('<td></td>').append($('<code></code>').text(r.licenceNumber), r.earlierNumber ? $('<div class="text-muted"></div>').text('was ' + r.earlierNumber) : ''),
                        $('<td></td>').text(r.kind + (r.subjectNumber && !r.isImported ? ' (' + r.subjectNumber + ')' : '') + ', ' + date(r.issuedOn)),
                        $('<td></td>').text(date(r.validFrom) + (r.validTo ? ' – ' + date(r.validTo) : ' onwards')),
                        $('<td></td>').text(STATUS[r.status] || r.status));
                    keys.forEach(function (k) {
                        const value = r.values ? r.values[k] : undefined;
                        const text = value === undefined || value === null ? '' : typeof value === 'object' ? JSON.stringify(value) : String(value);
                        const changed = text !== '' && last[k] !== undefined && last[k] !== text;
                        $tr.append($('<td></td>').toggleClass('fw-semibold', changed).text(text));
                        last[k] = text;
                    });
                    $rows.append($tr);
                });
                $body.empty().append($('<div class="table-responsive"></div>').append($table));
                if (keys.length) {
                    $body.append($('<div class="form-text"></div>').text('Bold: a carried value revised in that version.'));
                }
            }).catch(function (m) { $body.empty().append($('<div class="alert alert-danger small"></div>').text(m)); });
        }

        function revoke(l) {
            AppDialog.prompt({
                title: 'Revoke licence ' + l.licenceNumber,
                message: 'The licence is no longer valid once revoked. The holder sees the reason.',
                label: 'Why is it revoked?',
                required: true,
                requiredMessage: 'Give the reason for revoking.',
                confirmText: 'Revoke',
                variant: 'danger'
            }).then(function (reason) {
                if (!reason) {
                    return;
                }
                call('POST', 'Revoke', { reason: reason }, { id: l.id })
                    .then(function () { toast('success', 'Licence revoked.'); loadRegister(); })
                    .catch(function (m) { toast('error', m); });
            });
        }

        function search() {
            page = 1;
            loadRegister();
        }

        $('#licRegisterTab').on('shown.bs.tab', search);
        $('#licRegRun').on('click', search);
        $('#licRegService, #licRegState').on('change', search);
        $('#licRegSearch').on('keydown', function (e) { if (e.key === 'Enter') { search(); } });
        $('#licRegPrev').on('click', function () { page = Math.max(1, page - 1); loadRegister(); });
        $('#licRegNext').on('click', function () { page += 1; loadRegister(); });

        // ---------------------------------------------------------------- start

        call('GET', 'Services').then(function (res) {
            services = (res.data || []).map(function (s) { return { code: s.code, name: s.name }; });
            const $filter = $('#licRegService').empty().append('<option value="">All application types</option>');
            services.forEach(function (s) { $filter.append($('<option></option>').val(s.code).text(s.name)); });
            return loadRules();
        }).catch(function (m) { toast('error', m); });

        // Renewal form choices; the rules still open without them
        call('GET', 'Forms').then(function (res) {
            forms = (res.data || []).map(function (f) { return { id: f.id, name: f.name }; });
        }).catch(function () { forms = []; });
    });
})(window, jQuery);
