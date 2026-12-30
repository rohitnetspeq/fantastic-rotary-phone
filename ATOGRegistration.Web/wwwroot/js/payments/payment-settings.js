/* Payment settings page: gateway accounts per service, fee lines (with a try-out), fee stages, transaction register.
   The account and fee dialogs are server-rendered partial forms (unobtrusive validation, ModelState on save);
   lists and actions go through the Web relay (/Admin/PaymentSettings/*) to /api/payments/admin/*. */
(function (window, $) {
    'use strict';

    const GATEWAYS = { 1: 'Easebuzz', 2: 'Razorpay', 3: 'BillDesk', 4: 'State Bank of Sikkim', 10: 'Bank API (configured)', 20: 'Own code' };

    /* A starting point for a configured bank API (Gateway 10); see ApiGatewayDefinition in ATOGRegistration.Payment. */
    const API_EXAMPLE = {
        checkout: {
            mode: 'post',
            url: 'https://pay.examplebank.in/gateway/initiate',
            fields: { merchantId: '{merchantKey}', orderNo: '{orderId}', amount: '{amount}', returnUrl: '{returnUrl}', checksum: '{signature}' }
        },
        signature: { algorithm: 'sha256', template: '{merchantKey}|{orderId}|{amount}|{secret}', encoding: 'hex' },
        'return': { orderIdField: 'orderNo' },
        status: {
            url: 'https://pay.examplebank.in/gateway/status',
            method: 'POST',
            format: 'form',
            fields: { merchantId: '{merchantKey}', orderNo: '{orderId}', checksum: '{signature}' },
            response: {
                format: 'json', status: 'data.status', amount: 'data.amount', orderId: 'data.orderNo',
                paymentId: 'data.transactionId', bankReference: 'data.bankRefNo', message: 'data.statusMessage'
            }
        },
        values: { success: ['SUCCESS'], failed: ['FAILED'], cancelled: ['CANCELLED'], pending: ['PENDING'] },
        polling: { afterMinutes: 2, everyMinutes: 5 }
    };
    const STATUSES = {
        0: ['Not started', 'bg-light text-dark'], 1: ['Awaiting confirmation', 'bg-warning text-dark'], 2: ['Paid', 'bg-success'],
        3: ['Failed', 'bg-danger'], 4: ['Cancelled', 'bg-secondary'], 5: ['Receipt to verify', 'bg-warning text-dark'], 6: ['Receipt rejected', 'bg-danger']
    };
    const MODES = { 1: 'Pay, then submit', 2: 'Pay & submit' };

    $(function () {
        const $page = $('#payAdminPage');
        if (!$page.length) {
            return;
        }
        const base = $page.data('base');
        const merchantModal = new bootstrap.Modal(document.getElementById('payMerchantModal'));
        const feeModal = new bootstrap.Modal(document.getElementById('payFeeModal'));
        const stageModal = new bootstrap.Modal(document.getElementById('payStageModal'));
        const state = { services: [], districts: [], merchants: [], fees: [], txPage: 1, txTotal: 0 };

        // ------------------------------------------------------------------ plumbing

        function toast(type, message) {
            if (window.toastr) {
                window.toastr[type](message);
            } else {
                window.alert(message);
            }
        }

        function unwrap(request) {
            return new Promise(function (resolve, reject) {
                request.done(function (res) {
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

        function get(action, params) {
            return unwrap($.ajax({ url: base + action, data: params || {}, cache: false }));
        }

        function post(action, body, query) {
            return unwrap($.ajax({
                url: base + action + (query ? '?' + $.param(query) : ''),
                method: 'POST',
                contentType: 'application/json',
                data: JSON.stringify(body || {}),
                headers: { RequestVerificationToken: $('input[name="__RequestVerificationToken"]').first().val() }
            }));
        }

        function money(amount) {
            return '₹' + Number(amount || 0).toLocaleString('en-IN', { minimumFractionDigits: 2, maximumFractionDigits: 2 });
        }

        function when(value) {
            if (!value) {
                return '—';
            }
            const date = new Date(/Z|[+-]\d\d:?\d\d$/.test(value) ? value : value + 'Z');
            return date.toLocaleString('en-IN', { day: '2-digit', month: 'short', year: 'numeric', hour: '2-digit', minute: '2-digit' });
        }

        function serviceName(code) {
            const s = state.services.find(function (x) { return x.code === code; });
            return s ? s.name : code;
        }

        function districtName(id) {
            if (!id) {
                return 'All districts';
            }
            const d = state.districts.find(function (x) { return String(x.value) === String(id); });
            return d ? d.text : 'District ' + id;
        }

        function num(value) {
            return value === '' || value === null || value === undefined ? null : Number(value);
        }

        // ------------------------------------------------------------------ lookups

        /** Workflow application types plus codes that only have a gateway account (pages using the payment box). */
        function serviceOptions() {
            const options = state.services.map(function (s) { return { code: s.code, text: s.name + ' (' + s.code + ')' }; });
            state.merchants.forEach(function (m) {
                (m.serviceCodes || [m.serviceCode]).forEach(function (code) {
                    if (!options.some(function (o) { return o.code === code; })) {
                        options.push({ code: code, text: m.displayName + ' (' + code + ')' });
                    }
                });
            });
            return options;
        }

        function fillServiceSelects() {
            const selected = { fee: $('#payFeeService').val(), tx: $('#payTxService').val() };
            $('#payFeeService').empty();
            $('#payTxService').find('option:not(:first)').remove();
            $('#payColService').find('option:not(:first)').remove();
            serviceOptions().forEach(function (o) {
                $('#payFeeService, #payTxService, #payColService').append($('<option></option>').val(o.code).text(o.text));
            });
            if (selected.fee) {
                $('#payFeeService').val(selected.fee);
            }
            $('#payTxService').val(selected.tx || '');
        }

        function loadLookups() {
            const services = get('Services').then(function (res) { state.services = res.data || []; }).catch(function () { state.services = []; });
            const districts = get('Districts').then(function (res) { state.districts = res.data || []; }).catch(function () { state.districts = []; });
            return Promise.all([services, districts]).then(function () {
                $('.pay-district-select').empty().append('<option value="">All districts</option>');
                state.districts.forEach(function (d) {
                    $('.pay-district-select').append($('<option></option>').val(d.value).text(d.text));
                });
            });
        }

        // ------------------------------------------------------------------ gateway accounts

        function loadMerchants() {
            return get('Merchants').then(function (res) {
                state.merchants = res.data || [];
                fillServiceSelects();
                showFeeAccount($('#payFeeService').val());
                const $body = $('#payMerchantTable tbody').empty();
                if (!state.merchants.length) {
                    $body.append('<tr><td colspan="7" class="text-center text-muted py-4">No gateway accounts yet.</td></tr>');
                }
                state.merchants.forEach(function (m) {
                    const $services = $('<div class="small"></div>');
                    (m.serviceCodes || []).forEach(function (code) {
                        $services.append($('<span class="badge bg-light text-dark border me-1 mb-1"></span>').text(serviceName(code)).attr('title', code));
                    });
                    if (!(m.serviceCodes || []).length) {
                        $services.append($('<span class="text-danger"></span>').text('Collects for no application type'));
                    }
                    $body.append($('<tr></tr>')
                        .append($('<td></td>').append($('<div class="fw-medium"></div>').text(m.displayName)).append($services))
                        .append($('<td></td>').text(GATEWAYS[m.gateway] || m.gateway))
                        .append($('<td></td>').append($('<span class="badge"></span>').addClass(m.environment === 1 ? 'bg-success' : 'bg-warning text-dark').text(m.environment === 1 ? 'Live' : 'Test')))
                        .append($('<td></td>').append($('<code></code>').text(m.merchantKey)))
                        .append($('<td class="small"></td>').append($('<code class="pay-webhook"></code>').text(m.webhookUrl || ('<API base>/' + m.webhookPath)))
                            .attr('title', m.webhookUrl
                                ? 'Give this address to the gateway as the webhook / notification URL.'
                                : 'Give this address (on the API host) to the gateway as the webhook / notification URL. Set the public API address on the account (Gateway URLs) or in Payment:PublicApiUrl to see it in full.'))
                        .append($('<td></td>').text(m.isActive ? 'Active' : 'Inactive'))
                        .append($('<td class="text-end text-nowrap"></td>')
                            .append($('<button type="button" class="btn btn-sm btn-outline-primary me-1 pay-edit-merchant"><i class="fa fa-pen"></i></button>').data('id', m.id))
                            .append($('<button type="button" class="btn btn-sm btn-outline-danger pay-delete-merchant"><i class="fa fa-trash"></i></button>').data('id', m.id))));
                });
            }).catch(function (m) { toast('error', m); });
        }

        // ------------------------------------------------------------------ dialogs (server-rendered forms)

        /**
         * Loads a partial form into a dialog and wires unobtrusive validation. Saving posts the form; the server
         * answers { success, message } or the form again with its errors.
         */
        function openDialog(modal, $container, url, prepare, onSaved) {
            function show(html) {
                $container.html(html);
                const $form = $container.find('form');
                $.validator.unobtrusive.parse($form);
                prepare($form);
                $form.on('submit', function (e) {
                    e.preventDefault();
                    if (!$form.valid()) {
                        return;
                    }
                    // beforeSave may answer at once or with a promise (a confirmation dialog)
                    const beforeSave = $form.data('beforeSave');
                    Promise.resolve(beforeSave ? beforeSave() : true).then(function (go) {
                        if (!go) {
                            return;
                        }
                        const $button = $form.find('[type="submit"]').prop('disabled', true);
                        $.post($form.attr('action'), $form.serialize()).done(function (result) {
                            if (result && result.success === true) {
                                modal.hide();
                                toast('success', result.message || 'Saved.');
                                onSaved();
                            } else if (result && result.success === false) {
                                toast('error', result.message);
                            } else {
                                show(result);
                            }
                        }).fail(function () {
                            toast('error', 'The form could not be saved.');
                        }).always(function () { $button.prop('disabled', false); });
                    });
                });
            }

            $.get(url).done(function (response) {
                if (response && response.success === false) {
                    toast('error', response.message);
                    return;
                }
                show(response);
                modal.show();
            }).fail(function () { toast('error', 'The form could not be loaded.'); });
        }

        /** The application type checklist of the account dialog: filter by name, code or form. */
        function applyServiceFilter($form) {
            $form.find('.pay-service-filter').on('input', function () {
                const term = $(this).val().trim().toLowerCase();
                $form.find('.pay-service-choice').each(function () {
                    $(this).toggleClass('d-none', term !== '' && String($(this).data('search')).indexOf(term) < 0);
                });
            });
        }

        /**
         * Shows the fields and labels of the chosen gateway (.pay-gw-N, data-gw-label-N); the gateway URL inputs show the
         * gateway's standard URL for the chosen mode as their placeholder (data-defaults: [{ gateway, environment, … }]).
         */
        function applyGatewayFields($form) {
            const gateway = $form.find('.pay-gateway-select').val();
            $form.find('.pay-gw').addClass('d-none');
            $form.find('.pay-gw-' + gateway).removeClass('d-none');
            $form.find('[data-gw-label-' + gateway + ']').each(function () {
                $(this).text($(this).attr('data-gw-label-' + gateway));
            });

            const environment = $form.find('[name="Environment"]').val();
            const defaults = ($form.find('.pay-gateway-urls').data('defaults') || []).filter(function (d) {
                return String(d.gateway) === String(gateway) && String(d.environment) === String(environment);
            })[0] || {};
            $form.find('[data-default-url]').each(function () {
                const standard = defaults[$(this).data('default-url')];
                $(this).attr('placeholder', standard ? 'Standard: ' + standard : '');
            });
        }

        function openMerchant(id) {
            openDialog(merchantModal, $('#payMerchantFormContainer'), base + 'MerchantForm' + (id ? '?id=' + id : ''), function ($form) {
                applyGatewayFields($form);
                applyServiceFilter($form);
                $form.find('.pay-api-example').on('click', function () {
                    const $config = $form.find('[name="ApiConfig"]');
                    const confirmed = !$config.val().trim() ? Promise.resolve(true)
                        : AppDialog.confirm({ title: 'Replace API configuration', message: 'Replace the API configuration with the example?', confirmText: 'Replace' });
                    confirmed.then(function (ok) {
                        if (ok) {
                            $config.val(JSON.stringify(API_EXAMPLE, null, 2));
                        }
                    });
                });
                $form.find('.pay-gateway-select, [name="Environment"]').on('change', function () { applyGatewayFields($form); });
                $form.data('beforeSave', function () {
                    return $form.find('[name="Environment"]').val() !== '1'
                        || AppDialog.confirm({ title: 'Live environment', message: $form.data('live-confirm'), confirmText: 'Save', variant: 'danger' });
                });
            }, loadMerchants);
        }

        $('#payNewMerchant').on('click', function () { openMerchant(null); });
        $('#payMerchantTable').on('click', '.pay-edit-merchant', function () { openMerchant($(this).data('id')); });
        $('#payMerchantTable').on('click', '.pay-delete-merchant', function () {
            const id = $(this).data('id');
            AppDialog.confirm({ title: 'Delete gateway account', message: 'Delete this gateway account?', confirmText: 'Delete', variant: 'danger' }).then(function (ok) {
                if (!ok) {
                    return;
                }
                post('DeleteMerchant', {}, { id: id })
                    .then(function (res) { toast('success', res.message || 'Deleted.'); loadMerchants(); })
                    .catch(function (m) { toast('error', m); });
            });
        });

        // ------------------------------------------------------------------ fees

        /** Under the Fees tab's type: the gateway account its fees are paid into, or a warning when there is none. */
        function showFeeAccount(service) {
            const account = state.merchants.filter(function (m) { return (m.serviceCodes || []).indexOf(service) >= 0; })[0];
            const $note = $('#payFeeAccount').empty().removeClass('text-danger text-muted');
            if (!service) {
                return;
            }
            if (account) {
                $note.addClass('text-muted').text('Paid into: ' + account.displayName + ' (' + (GATEWAYS[account.gateway] || '') + ', '
                    + (account.environment === 1 ? 'Live' : 'Test') + (account.isActive ? '' : ', inactive') + ')');
            } else {
                $note.addClass('text-danger').text('No gateway account collects for this application type: tick it on an account under Gateway accounts, or these fees cannot be paid online.');
            }
        }

        function loadFees() {
            const service = $('#payFeeService').val();
            showFeeAccount(service);
            if (!service) {
                $('#payFeeTable tbody').html('<tr><td colspan="7" class="text-center text-muted py-4">Add an application type first.</td></tr>');
                return Promise.resolve();
            }
            return get('Fees', { serviceCode: service }).then(function (res) {
                state.fees = res.data || [];
                const $body = $('#payFeeTable tbody').empty();
                if (!state.fees.length) {
                    $body.append('<tr><td colspan="7" class="text-center text-muted py-4">No fee lines for this application type.</td></tr>');
                }
                state.fees.forEach(function (f) {
                    const bounds = FeeLineDialog.bounds(f);
                    $body.append($('<tr></tr>').toggleClass('text-muted', !f.isActive)
                        .append($('<td></td>').append($('<code></code>').text(f.purpose)))
                        .append($('<td></td>').text(districtName(f.districtID)))
                        .append($('<td></td>').text(f.label))
                        .append($('<td></td>').append(FeeLineDialog.describe(f)))
                        .append($('<td class="small"></td>').text(bounds || '—'))
                        .append($('<td></td>').text(f.isActive ? 'Yes' : 'No'))
                        .append($('<td class="text-end text-nowrap"></td>')
                            .append($('<button type="button" class="btn btn-sm btn-outline-primary me-1 pay-edit-fee"><i class="fa fa-pen"></i></button>').data('id', f.id))
                            .append($('<button type="button" class="btn btn-sm btn-outline-danger pay-delete-fee"><i class="fa fa-trash"></i></button>').data('id', f.id))));
                });
            }).catch(function (m) { toast('error', m); });
        }

        function openFee(id) {
            const service = $('#payFeeService').val();
            if (!service) {
                toast('error', 'Add a gateway account or application type first.');
                return;
            }
            FeeLineDialog.open({ modal: feeModal, $container: $('#payFeeFormContainer'), serviceCode: service, id: id, onSaved: loadFees });
        }

        // ------------------------------------------------------------------ payer details

        /** The selected type's form questions in the three payer dropdowns, with the saved choices. */
        function loadPayerFields() {
            const service = $('#payFeeService').val();
            const $selects = $('.pay-payer-field');
            $selects.empty().append($('<option></option>').val('').text('Not in the form: profile / default'));
            $('#payPayerNote').text('');
            if (!service) {
                return Promise.resolve();
            }
            const fields = $.ajax({ url: base + 'FormFields', data: { serviceCode: service }, cache: false });
            return Promise.all([get('PayerFields', { serviceCode: service }), Promise.resolve(fields)]).then(function (res) {
                const saved = res[0].data || {};
                const questions = res[1] && res[1].success && Array.isArray(res[1].data) ? res[1].data : [];
                $selects.each(function () {
                    const $select = $(this);
                    const key = $select.data('key');
                    // Likely questions first: an email / phone input type, or a name that says so
                    const hint = key === 'payerEmailField' ? /mail/i : key === 'payerPhoneField' ? /mobile|phone|contact|tel/i : /name/i;
                    const rank = function (q) {
                        const type = String(q.inputType || '').toLowerCase();
                        return (key === 'payerEmailField' && type === 'email') || (key === 'payerPhoneField' && type === 'tel')
                            || hint.test(q.name) || hint.test(q.title || '') ? 0 : 1;
                    };
                    questions.filter(function (q) { return !q.columns || !q.columns.length; })
                        .slice().sort(function (a, b) { return rank(a) - rank(b); })
                        .forEach(function (q) {
                            $select.append($('<option></option>').val('data.' + q.name).text((q.title || q.name) + (q.title && q.title !== q.name ? ' (' + q.name + ')' : '')));
                        });
                    const current = saved[key] || '';
                    if (current && !$select.find('option').filter(function () { return this.value === current; }).length) {
                        $select.append($('<option></option>').val(current).text(current));
                    }
                    $select.val(current);
                });
                if (!questions.length) {
                    $('#payPayerNote').text('No form is linked to this application type: the payer\'s profile and the account\'s defaults are used.');
                }
            }).catch(function (m) { toast('error', m); });
        }

        $('#payPayerSave').on('click', function () {
            const body = { serviceCode: $('#payFeeService').val() };
            $('.pay-payer-field').each(function () { body[$(this).data('key')] = $(this).val() || null; });
            post('SavePayerFields', body)
                .then(function (res) { toast('success', res.message || 'Saved.'); })
                .catch(function (m) { toast('error', m); });
        });

        // ------------------------------------------------------------------ fee stages

        function loadStages() {
            const service = $('#payFeeService').val();
            const $body = $('#payStageTable tbody').empty();
            if (!service) {
                return Promise.resolve();
            }
            return get('Stages', { serviceCode: service }).then(function (res) {
                const stages = res.data || [];
                if (!stages.length) {
                    $body.append('<tr><td colspan="6" class="text-center text-muted py-4">No fee stages: fees are paid where a page or a Wait for Event step asks for them.</td></tr>');
                }
                stages.forEach(function (s) {
                    const stage = s.stageKey === 'submit' ? 'When the application is submitted' : 'Step ' + s.stageKey;
                    $body.append($('<tr></tr>').toggleClass('text-muted', !s.isActive)
                        .append($('<td></td>').text(stage))
                        .append($('<td></td>').append($('<code></code>').text(s.purpose)))
                        .append($('<td></td>').text(MODES[s.mode] || s.mode)
                            .append($('<div class="small text-muted"></div>').text(s.allowOnline && s.allowOffline ? 'Online or at the bank'
                                : s.allowOffline ? 'At the bank only' : 'Online only')))
                        .append($('<td></td>').text(s.label || '—'))
                        .append($('<td></td>').text(s.isActive ? 'Yes' : 'No'))
                        .append($('<td class="text-end text-nowrap"></td>')
                            .append($('<button type="button" class="btn btn-sm btn-outline-primary me-1 pay-edit-stage"><i class="fa fa-pen"></i></button>').data('id', s.id))
                            .append($('<button type="button" class="btn btn-sm btn-outline-danger pay-delete-stage"><i class="fa fa-trash"></i></button>').data('id', s.id))));
                });
            }).catch(function (m) { toast('error', m); });
        }

        function openStage(id) {
            const service = $('#payFeeService').val();
            if (!service) {
                toast('error', 'Add a gateway account or application type first.');
                return;
            }
            const query = $.param(id ? { id: id, serviceCode: service } : { serviceCode: service });
            openDialog(stageModal, $('#payStageFormContainer'), base + 'StageForm?' + query, function () { }, loadStages);
        }

        $('#payNewStage').on('click', function () { openStage(null); });
        $('#payStageTable').on('click', '.pay-edit-stage', function () { openStage($(this).data('id')); });
        $('#payStageTable').on('click', '.pay-delete-stage', function () {
            const id = $(this).data('id');
            AppDialog.confirm({ title: 'Delete fee stage', message: 'Applicants will no longer be asked to pay at this stage.', confirmText: 'Delete', variant: 'danger' }).then(function (ok) {
                if (!ok) {
                    return;
                }
                post('DeleteStage', {}, { id: id })
                    .then(function (res) { toast('success', res.message || 'Deleted.'); loadStages(); })
                    .catch(function (m) { toast('error', m); });
            });
        });

        $('#payFeeService').on('change', function () { loadFees(); loadStages(); loadPayerFields(); });
        $('#payNewFee').on('click', function () { openFee(null); });
        $('#payFeeTable').on('click', '.pay-edit-fee', function () { openFee($(this).data('id')); });
        $('#payFeeTable').on('click', '.pay-delete-fee', function () {
            const id = $(this).data('id');
            AppDialog.confirm({ title: 'Delete fee line', message: 'Payments already made keep their amounts.', confirmText: 'Delete', variant: 'danger' }).then(function (ok) {
                if (!ok) {
                    return;
                }
                post('DeleteFee', {}, { id: id })
                    .then(function (res) { toast('success', res.message || 'Deleted.'); loadFees(); })
                    .catch(function (m) { toast('error', m); });
            });
        });

        $('#payPreviewRun').on('click', function () {
            const data = $('#payPreviewData').val().trim();
            if (data) {
                try {
                    JSON.parse(data);
                } catch (err) {
                    toast('error', 'The form data must be valid JSON.');
                    return;
                }
            }
            const daysLate = $('#payPreviewDaysLate').val().trim();
            post('PreviewFee', {
                serviceCode: $('#payFeeService').val(),
                purpose: $('#payPreviewPurpose').val().trim() || 'payment',
                districtID: num($('#payPreviewDistrict').val()),
                dataJson: data || null
            }, daysLate === '' ? null : { renewalDaysLate: Math.max(0, parseInt(daysLate, 10) || 0) }).then(function (res) {
                const q = res.data;
                const $out = $('#payPreviewResult').empty();
                q.lines.forEach(function (l) {
                    $out.append($('<div></div>').text(l.label + ': ' + money(l.amount) + (l.detail ? ' (' + l.detail + ')' : '')));
                });
                $out.append($('<div class="fw-semibold"></div>').text('Total: ' + money(q.total)));
                if (q.reason) {
                    $out.append($('<div class="text-danger"></div>').text(q.reason));
                }
            }).catch(function (m) { toast('error', m); });
        });

        // ------------------------------------------------------------------ transactions

        const PAGE_SIZE = 25;

        function loadTransactions() {
            const status = $('#payTxStatus').val();
            return post('Transactions', {
                serviceCode: $('#payTxService').val() || null,
                status: status === '' ? null : Number(status),
                search: $('#payTxSearch').val().trim() || null,
                page: state.txPage,
                pageSize: PAGE_SIZE
            }).then(function (res) {
                const page = res.data;
                state.txTotal = page.total;
                $('#payTxCount').text(page.total + ' payment(s)');
                $('#payTxPrev').prop('disabled', state.txPage <= 1);
                $('#payTxNext').prop('disabled', state.txPage * PAGE_SIZE >= page.total);

                const $body = $('#payTxTable tbody').empty();
                if (!page.items.length) {
                    $body.append('<tr><td colspan="9" class="text-center text-muted py-4">No payments found.</td></tr>');
                }
                page.items.forEach(function (t) {
                    const status = STATUSES[t.status] || [String(t.status), 'bg-light text-dark'];
                    const notified = t.status !== 2 ? '—'
                        : t.notifiedOn ? when(t.notifiedOn)
                        : $('<span class="text-danger"></span>').text('No: ' + (t.notifyError || 'pending'));
                    const $actions = $('<td class="text-end text-nowrap"></td>');
                    if (t.status === 0 || t.status === 1) {
                        $actions.append($('<button type="button" class="btn btn-sm btn-outline-primary pay-tx-refresh" title="Ask the gateway"><i class="fa fa-rotate"></i></button>').data('id', t.id));
                    }
                    if (t.status === 5) {
                        $actions.append($('<button type="button" class="btn btn-sm btn-outline-success pay-tx-accept" title="Accept the bank receipt: the fee is paid"><i class="fa fa-check"></i></button>').data('id', t.id),
                            $('<button type="button" class="btn btn-sm btn-outline-danger ms-1 pay-tx-reject" title="Reject the bank receipt"><i class="fa fa-xmark"></i></button>').data('id', t.id));
                    }
                    if (t.status === 2 && !t.notifiedOn) {
                        $actions.append($('<button type="button" class="btn btn-sm btn-outline-warning ms-1 pay-tx-notify" title="Update the application again"><i class="fa fa-paper-plane"></i></button>').data('id', t.id));
                    }
                    $body.append($('<tr></tr>')
                        .append($('<td class="text-nowrap small"></td>').text(when(t.createdOn)))
                        .append($('<td></td>').append($('<code></code>').text(t.orderId)).append(t.gatewayPaymentId ? $('<div class="small text-muted"></div>').text(t.gatewayPaymentId) : ''))
                        .append($('<td></td>').text(t.subjectNumber || t.subjectId).append($('<div class="small text-muted"></div>').text(serviceName(t.serviceCode) + ' · ' + t.purpose)))
                        .append($('<td></td>').text(t.payerName))
                        .append($('<td class="text-end text-nowrap"></td>').text(money(t.amount)))
                        .append(t.isOffline
                            ? $('<td></td>').text('Offline').append($('<div class="small text-muted"></div>')
                                .text((t.challanNumber ? 'Challan ' + t.challanNumber + ' · ' : '') + 'BR ' + (t.bankReference || '') + (t.offlinePaidOn ? ' · ' + new Date(t.offlinePaidOn).toLocaleDateString() : '') + (t.offlineBank ? ' · ' + t.offlineBank : '')))
                                .append(t.receiptPath ? $('<a class="small d-block" target="_blank" rel="noopener"></a>')
                                    .attr('href', '/Files/Serve?path=' + encodeURIComponent(t.receiptPath)).text(t.receiptName || 'Receipt') : '')
                            : $('<td></td>').text(t.gateway === 20 ? (t.externalProvider || GATEWAYS[20]) : (GATEWAYS[t.gateway] || t.gateway) + (t.environment === 1 ? '' : ' (test)')))
                        .append($('<td></td>').append($('<span class="badge"></span>').addClass(status[1]).text(status[0]))
                            .append(t.statusMessage ? $('<div class="small text-muted"></div>').text(t.statusMessage) : ''))
                        .append($('<td class="small"></td>').append(notified))
                        .append($actions));
                });
            }).catch(function (m) { toast('error', m); });
        }

        $('#payTransactionsTab').on('shown.bs.tab', function () { searchTransactions(); });

        // ---------------- collections by fee line
        let collections = null;
        function loadCollections() {
            return post('Collections', {
                serviceCode: $('#payColService').val() || null,
                from: $('#payColFrom').val() || null,
                to: $('#payColTo').val() || null
            }).then(function (res) {
                collections = res.data;
                $('#payColFrom').val(collections.from.substring(0, 10));
                $('#payColTo').val(collections.to.substring(0, 10));
                const $body = $('#payColTable tbody').empty();
                if (!collections.rows.length) {
                    $body.append('<tr><td colspan="8" class="text-center text-muted py-4">Nothing was collected in this period.</td></tr>');
                }
                collections.rows.forEach(function (r) {
                    $body.append($('<tr></tr>').append(
                        $('<td></td>').text(r.serviceCode), $('<td></td>').text(r.purpose), $('<td></td>').text(r.line),
                        $('<td class="text-end"></td>').text(r.payments), $('<td class="text-end"></td>').text(money(r.online)),
                        $('<td class="text-end"></td>').text(money(r.offline)), $('<td class="text-end"></td>').text(money(r.collected)),
                        $('<td class="text-end"></td>').text(r.waived ? money(r.waived) : '—')));
                });
                $('#payColTable tfoot').empty().append($('<tr></tr>').append(
                    $('<td colspan="3"></td>').text('Total (' + collections.payments + ' payments)'), $('<td></td>'), $('<td></td>'), $('<td></td>'),
                    $('<td class="text-end"></td>').text(money(collections.collected)), $('<td class="text-end"></td>').text(money(collections.waived))));
            }).catch(function (m) { toast('error', m); });
        }
        $('#payCollectionsTab').on('shown.bs.tab', function () { if (!collections) { loadCollections(); } });
        $('#payColRun').on('click', loadCollections);
        $('#payColCsv').on('click', function () {
            if (!collections) {
                return;
            }
            const cell = function (v) { const t = String(v == null ? '' : v); return /[",\n]/.test(t) ? '"' + t.replace(/"/g, '""') + '"' : t; };
            const lines = [['Service', 'Fee', 'Line', 'Payments', 'Online', 'At the bank', 'Collected', 'Waived'].join(',')];
            collections.rows.forEach(function (r) {
                lines.push([r.serviceCode, r.purpose, r.line, r.payments, r.online, r.offline, r.collected, r.waived].map(cell).join(','));
            });
            const blob = new Blob([lines.join('\r\n')], { type: 'text/csv' });
            const link = document.createElement('a');
            link.href = URL.createObjectURL(blob);
            link.download = 'collections-' + collections.from.substring(0, 10) + '-' + collections.to.substring(0, 10) + '.csv';
            link.click();
            URL.revokeObjectURL(link.href);
        });
        function searchTransactions() {
            state.txPage = 1;
            loadTransactions();
        }
        $('#payTxSearchRun').on('click', searchTransactions);
        $('#payTxService, #payTxStatus').on('change', searchTransactions);
        $('#payTxSearch').on('keydown', function (e) {
            if (e.key === 'Enter') {
                searchTransactions();
            }
        });
        $('#payTxPrev').on('click', function () { state.txPage = Math.max(1, state.txPage - 1); loadTransactions(); });
        $('#payTxNext').on('click', function () { state.txPage += 1; loadTransactions(); });
        $('#payTxTable').on('click', '.pay-tx-refresh', function () {
            post('RefreshTransaction', {}, { id: $(this).data('id') })
                .then(function () { toast('success', 'Status checked with the gateway.'); loadTransactions(); })
                .catch(function (m) { toast('error', m); });
        });
        $('#payTxTable').on('click', '.pay-tx-accept', function () {
            const id = $(this).data('id');
            AppDialog.confirm({ title: 'Accept bank receipt', message: 'Accept this bank receipt? The fee is then paid.', confirmText: 'Accept' }).then(function (ok) {
                if (!ok) {
                    return;
                }
                post('VerifyOffline', { approve: true }, { id: id })
                    .then(function () { toast('success', 'Bank receipt accepted: the fee is paid.'); loadTransactions(); })
                    .catch(function (m) { toast('error', m); });
            });
        });
        $('#payTxTable').on('click', '.pay-tx-reject', function () {
            const id = $(this).data('id');
            AppDialog.prompt({
                title: 'Reject bank receipt',
                message: 'The applicant sees the reason and can upload another receipt.',
                label: 'Why is it not accepted?',
                required: true,
                requiredMessage: 'Give the reason.',
                confirmText: 'Reject',
                variant: 'danger'
            }).then(function (remarks) {
                if (!remarks) {
                    return;
                }
                post('VerifyOffline', { approve: false, remarks: remarks }, { id: id })
                    .then(function () { toast('success', 'Bank receipt rejected.'); loadTransactions(); })
                    .catch(function (m) { toast('error', m); });
            });
        });
        $('#payTxTable').on('click', '.pay-tx-notify', function () {
            post('RetryNotify', {}, { id: $(this).data('id') })
                .then(function (res) { toast('success', res.message || 'Done.'); loadTransactions(); })
                .catch(function (m) { toast('error', m); });
        });

        // ------------------------------------------------------------------ load

        loadLookups()
            .then(loadMerchants)
            .then(loadFees)
            .then(loadPayerFields)
            .then(loadStages)
            .catch(function (m) { toast('error', m); });
    });
})(window, jQuery);
