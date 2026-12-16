/* Workflow action panel (Views/Shared/_WorkflowPanel.cshtml); needs workflow-actions.js.
   The body is rendered on the server (_pvWorkflowPanel via WorkflowTasks/Panel); this script loads it and handles
   behaviour only: action buttons (remarks dialog or "open page"), the history toggle, reloading after an action, and
   the step's own form (workflow-stage-form.js) when the step has one.
   Records that are not workflow-managed get an empty body, so the legacy buttons stay. */
(function (window, $) {
    'use strict';

    const WA = window.WorkflowActions;
    const HISTORY_KEY = 'wfPanelHistoryOpen';

    $(function () {
        const $panel = $('#wfPanel');
        if (!$panel.length || !$panel.data('subject-id')) {
            return;
        }

        const subjectId = String($panel.data('subject-id'));

        function historyOpen() {
            try { return window.localStorage.getItem(HISTORY_KEY) === '1'; } catch (e) { return false; }
        }

        function setHistory(open) {
            $panel.find('.wf-panel-history').toggleClass('d-none', !open);
            $panel.find('.wf-panel-history-toggle').toggleClass('active', open).attr('aria-expanded', String(open))
                .attr('title', open ? 'Hide history' : 'Show history');
            try { window.localStorage.setItem(HISTORY_KEY, open ? '1' : '0'); } catch (e) { /* storage unavailable */ }
        }

        function load() {
            $.get($panel.data('panel-url')).done(function (html) {
                if (!$.trim(html)) {
                    $panel.addClass('d-none').empty();
                    return;
                }
                // Workflow-managed: the engine decides the actions, so hide the legacy buttons
                const legacy = $panel.data('legacy-selector');
                if (legacy) {
                    $(legacy).addClass('d-none');
                }
                // Dialogs of the previous body (fee assessment) live on <body>, so Bootstrap can stack them over the page
                $('body > .wf-panel-modal').remove();
                $panel.html(html).removeClass('d-none');
                $panel.find('.wf-panel-modal').appendTo(document.body);
                setHistory(historyOpen());
                mountStageForm();
                mountReports();
                registerActionForms();
                openRequestedAction();
                openRequestedReceipt();
            }).fail(function () {
                $panel.addClass('d-none').empty();
            });
        }

        /**
         * A step with its own form (e.g. inspection report): a row in the panel's forms area opens it in a dialog, whose
         * footer repeats the task's buttons.
         */
        function mountStageForm() {
            const $source = $panel.find('.wf-stage-form-source');
            if (!$source.length || !window.WorkflowStageForm) {
                return;
            }
            let $forms = $panel.find('.wf-task-forms');
            if (!$forms.length) {
                $forms = $('<div class="wf-task-forms"></div>').insertAfter($panel.find('.card-body > .d-flex').first());
            }
            WorkflowStageForm.mount($source.data('stage-form'), $forms, $panel.find('.wf-panel-action[data-task-id]'));
        }

        /** Forms of single actions (e.g. rejection reasons), shown in the action's dialog when its button is clicked. */
        function registerActionForms() {
            if (window.WorkflowStageForm) {
                const $source = $panel.find('.wf-action-forms-source');
                WorkflowStageForm.registerActionForms($source.length ? $source.data('action-forms') : []);
            }
        }

        /** Arrived from the applications list for an action with its own form (#wfAction=key): open its dialog. */
        function openRequestedAction() {
            const match = /^#wfAction=(.+)$/.exec(window.location.hash || '');
            if (!match) {
                return;
            }
            const key = decodeURIComponent(match[1]);
            history.replaceState(null, '', window.location.pathname + window.location.search);
            $('#wfPanel .wf-panel-action').filter(function () {
                const action = $(this).data('action');
                return !!action && action.key === key;
            }).first().trigger('click');
        }

        /** Saved report forms, read-only below the application (above the step's form to fill, if any). */
        function mountReports() {
            const $source = $panel.find('.wf-reports-source');
            if (!window.WorkflowStageForm) {
                return;
            }
            const after = $panel.data('stage-form-after');
            const $after = after && $(after).length ? $(after).last() : $panel;
            WorkflowStageForm.mountReports($source.length ? $source.data('reports') : [], $after);
        }

        $(document).on('click', '#wfPanel .wf-stage-form-view', function () {
            if (window.WorkflowStageForm) {
                WorkflowStageForm.view($(this).data('stage-form'));
            }
        });

        /* Document checks: a status (and remarks) saved per document; the panel reloads, so buttons that need every
           document verified unlock. A problem status waits for its remarks when the step asks for them. */
        function saveDocumentCheck($row) {
            const $box = $row.closest('.wf-doc-checks');
            const $status = $row.find('.wf-doc-status');
            const $remarks = $row.find('.wf-doc-remarks');
            const ok = String($status.find('option:selected').data('ok')) === 'true';
            if ($status.val() && !ok && String($box.data('remarks-required')) === 'true' && !$.trim($remarks.val())) {
                $remarks.addClass('is-invalid').trigger('focus');
                return;
            }
            $remarks.removeClass('is-invalid');
            $row.find('select, input').prop('disabled', true);
            $.ajax({
                url: '/WorkflowTasks/CheckDocument',
                type: 'POST',
                contentType: 'application/json',
                data: JSON.stringify({ subjectId: $box.data('subject-id'), field: $row.data('field'), status: $status.val() || null, remarks: $.trim($remarks.val()) || null }),
                headers: { RequestVerificationToken: $('input[name="__RequestVerificationToken"]').first().val() }
            }).done(function (res) {
                if (res && res.success) {
                    load();
                } else {
                    toastr.error((res && res.message) || 'The check could not be saved.');
                    $row.find('select, input').prop('disabled', false);
                }
            }).fail(function () {
                toastr.error('The check could not be saved.');
                $row.find('select, input').prop('disabled', false);
            });
        }
        $panel.on('change', '.wf-doc-status', function () { saveDocumentCheck($(this).closest('.wf-doc-check')); });
        $panel.on('change', '.wf-doc-remarks', function () {
            const $row = $(this).closest('.wf-doc-check');
            if ($row.find('.wf-doc-status').val()) {
                saveDocumentCheck($row);
            }
        });

        // A transfer waiting for approval: the approver approves (it is carried out) or rejects it, with remarks
        $panel.on('click', '.wf-transfer-decide', function () {
            const approve = String($(this).data('approve')) === 'true';
            const requestId = $(this).data('id');
            AppDialog.prompt({
                title: approve ? 'Approve the transfer' : 'Reject the transfer',
                message: approve ? 'The transfer is carried out once approved.' : 'The application stays where it is.',
                label: approve ? 'Remarks (optional)' : 'Why is it rejected?',
                required: !approve,
                requiredMessage: 'Give the reason.',
                confirmText: approve ? 'Approve' : 'Reject',
                variant: approve ? 'primary' : 'danger'
            }).then(function (remarks) {
                if (remarks === null) {
                    return;
                }
                decideTransfer(requestId, approve, remarks);
            });
        });

        function decideTransfer(requestId, approve, remarks) {
            const $buttons = $panel.find('.wf-transfer-decide').prop('disabled', true);
            $.ajax({
                url: '/WorkflowTasks/DecideTransfer',
                type: 'POST',
                contentType: 'application/json',
                data: JSON.stringify({ requestId: requestId, approve: approve, remarks: remarks || null }),
                headers: { RequestVerificationToken: $('input[name="__RequestVerificationToken"]').first().val() }
            }).done(function (res) {
                if (res && res.success) {
                    if (window.toastr) {
                        window.toastr.success(res.message || (approve ? 'Transfer approved.' : 'Transfer rejected.'));
                    }
                    setTimeout(function () { window.location.reload(); }, 700);
                } else {
                    toastr.error((res && res.message) || 'The transfer could not be decided.');
                    $buttons.prop('disabled', false);
                }
            }).fail(function () {
                toastr.error('The transfer could not be decided.');
                $buttons.prop('disabled', false);
            });
        }

        /* Bank receipt (BR) dialog: the receipt's details and the uploaded file (image or PDF) shown in it. A Wait for
           Event step's receipt verifier accepts or rejects it here (as at Bank Receipts); others only view it. */
        const IMAGE_FILE = /\.(png|jpe?g|gif|bmp|webp)$/i;

        function receiptFileUrl(receipt, inline) {
            return '/Files/Serve?path=' + encodeURIComponent(receipt.receiptPath) + (inline ? '&inline=true' : '');
        }

        function receiptPreview(receipt) {
            if (!receipt.receiptPath) {
                return $('<div class="text-muted small"></div>').text('No receipt file was uploaded.');
            }
            const name = receipt.receiptName || receipt.receiptPath;
            if (IMAGE_FILE.test(name) || IMAGE_FILE.test(receipt.receiptPath)) {
                return $('<img class="img-fluid border rounded d-block mx-auto" style="max-height:65vh" />')
                    .attr({ src: receiptFileUrl(receipt, true), alt: name });
            }
            if (/\.pdf$/i.test(name) || /\.pdf$/i.test(receipt.receiptPath)) {
                return $('<iframe class="w-100 border rounded" style="height:65vh"></iframe>')
                    .attr({ src: receiptFileUrl(receipt, true), title: name });
            }
            return $('<div class="small"></div>').append($('<a target="_blank" rel="noopener"></a>')
                .attr('href', receiptFileUrl(receipt, false)).text('Download ' + name));
        }

        function receiptRow(label, value) {
            return value ? $('<tr></tr>').append($('<th class="text-muted fw-normal pe-3"></th>').text(label), $('<td></td>').text(value)) : null;
        }

        function openReceipt(receipt, verify) {
            $('#wfReceiptModal').remove();
            const amount = '₹' + Number(receipt.amount || 0).toLocaleString('en-IN', { minimumFractionDigits: 2, maximumFractionDigits: 2 });
            const paidOn = receipt.paidOn ? new Date(receipt.paidOn).toLocaleDateString('en-IN', { day: '2-digit', month: 'short', year: 'numeric' }) : null;
            const $left = $('<div class="col-lg-4"></div>').append($('<table class="table table-sm small mb-0"></table>').append($('<tbody></tbody>').append(
                receiptRow('Fee', receipt.purpose),
                receiptRow('Amount', amount),
                receiptRow('Challan number', receipt.challanNumber),
                receiptRow('Bank receipt number', receipt.receiptNumber),
                receiptRow('Paid on', paidOn),
                receiptRow('Bank', receipt.bank),
                receiptRow('File', receipt.receiptName))));
            if (receipt.receiptPath) {
                $left.append($('<a class="small d-inline-block mt-2" target="_blank" rel="noopener"></a>')
                    .attr('href', receiptFileUrl(receipt, true)).html('<i class="fa fa-up-right-from-square me-1"></i>Open in a new tab'));
            }
            const $remarks = $('<textarea class="form-control form-control-sm" rows="3" maxlength="1000"></textarea>')
                .attr('placeholder', 'Remarks (needed to reject: the applicant is told why)');
            if (verify) {
                $left.append($('<div class="mt-3"></div>').append($('<label class="form-label small fw-semibold mb-1">Remarks</label>'), $remarks,
                    $('<div class="invalid-feedback">Say why the bank receipt is not accepted.</div>')));
            }

            const $footer = $('<div class="modal-footer"></div>');
            const $accept = $('<button type="button" class="btn btn-success"><i class="fa fa-check me-1"></i>Accept BR/Receipt</button>');
            const $reject = $('<button type="button" class="btn btn-outline-danger"><i class="fa fa-xmark me-1"></i>Reject BR/Receipt</button>');
            if (verify) {
                $footer.append($('<div class="small text-muted me-auto"></div>')
                    .text('Accepting pays the fee and the application moves on. Rejecting asks the applicant to upload a valid receipt.'), $reject, $accept);
            }
            $footer.append($('<button type="button" class="btn btn-light" data-bs-dismiss="modal">Close</button>'));

            const $modal = $('<div class="modal fade" id="wfReceiptModal" tabindex="-1" aria-hidden="true"></div>').append(
                $('<div class="modal-dialog modal-xl modal-dialog-scrollable"></div>').append($('<div class="modal-content"></div>').append(
                    $('<div class="modal-header"></div>').append(
                        $('<h5 class="modal-title"></h5>').append($('<i class="fa fa-file-invoice me-2"></i>'), document.createTextNode(verify ? 'Verify bank receipt' : 'Bank receipt')),
                        $('<button type="button" class="btn-close" data-bs-dismiss="modal" aria-label="Close"></button>')),
                    $('<div class="modal-body"></div>').append($('<div class="row g-3"></div>').append(
                        $left, $('<div class="col-lg-8"></div>').append(receiptPreview(receipt)))),
                    $footer)));
            $('body').append($modal);

            function decide(approve) {
                const remarks = $.trim($remarks.val());
                if (!approve && !remarks) {
                    $remarks.addClass('is-invalid').trigger('focus');
                    return;
                }
                $remarks.removeClass('is-invalid');
                const confirmed = !approve ? Promise.resolve(true) : AppDialog.confirm({
                    title: 'Accept bank receipt',
                    message: 'The fee is then paid and the application moves on.',
                    confirmText: 'Accept'
                });
                confirmed.then(function (ok) {
                    if (ok) {
                        send(approve, remarks);
                    }
                });
            }

            function send(approve, remarks) {
                const $buttons = $footer.find('button').prop('disabled', true);
                $.ajax({
                    url: '/Payments/VerifyReceipt?id=' + encodeURIComponent(receipt.transactionId),
                    type: 'POST',
                    contentType: 'application/json',
                    data: JSON.stringify({ approve: approve, remarks: remarks || null }),
                    headers: { RequestVerificationToken: $('input[name="__RequestVerificationToken"]').first().val() }
                }).done(function (res) {
                    if (res && res.success) {
                        if (window.toastr) {
                            window.toastr.success(res.message || (approve ? 'Bank receipt accepted.' : 'Bank receipt rejected.'));
                        }
                        setTimeout(function () { window.location.reload(); }, 700);
                    } else {
                        toastr.error((res && res.message) || 'The bank receipt could not be verified.');
                        $buttons.prop('disabled', false);
                    }
                }).fail(function () {
                    toastr.error('The bank receipt could not be verified.');
                    $buttons.prop('disabled', false);
                });
            }
            $accept.on('click', function () { decide(true); });
            $reject.on('click', function () { decide(false); });
            $modal.on('hidden.bs.modal', function () { $modal.remove(); });
            new bootstrap.Modal($modal[0]).show();
        }

        $panel.on('click', '.wf-receipt-open', function () {
            openReceipt($(this).data('receipt'), String($(this).data('verify')) === 'true');
        });

        /** Arrived from the applications list's "Verify BR" (#verifyReceipt): open the first receipt to verify. */
        function openRequestedReceipt() {
            if (window.location.hash !== '#verifyReceipt') {
                return;
            }
            history.replaceState(null, '', window.location.pathname + window.location.search);
            $panel.find('.wf-receipt-open[data-verify="true"]').first().trigger('click');
        }

        // ------------------------------------------------------------------ fee assessment of the step

        function feeNumber(value) {
            const n = parseFloat(value);
            return isNaN(n) ? 0 : n;
        }

        function feeTotal($box) {
            let total = 0;
            $box.find('.wf-fee-item').each(function () {
                if (!$(this).find('.wf-fee-exempt').prop('checked')) {
                    total += feeNumber($(this).find('.wf-fee-amount').val());
                }
            });
            $box.find('.wf-fee-total').text(total.toLocaleString('en-IN', { minimumFractionDigits: 2, maximumFractionDigits: 2 }));
        }

        $(document).on('input change', '.wf-fee-assessment .wf-fee-amount, .wf-fee-assessment .wf-fee-exempt', function () {
            const $row = $(this).closest('.wf-fee-item');
            $row.find('.wf-fee-reason').toggleClass('d-none', !$row.find('.wf-fee-exempt').prop('checked'));
            feeTotal($(this).closest('.wf-fee-assessment'));
        });

        $(document).on('click', '.wf-fee-assessment .wf-fee-remove', function () {
            const $box = $(this).closest('.wf-fee-assessment');
            $(this).closest('.wf-fee-item').remove();
            feeTotal($box);
        });

        $(document).on('click', '.wf-fee-assessment .wf-fee-add', function () {
            const $box = $(this).closest('.wf-fee-assessment');
            const exemptColumn = $box.find('thead th').length > 3;
            const $row = $('<tr class="wf-fee-item" data-key=""></tr>')
                .append($('<td></td>').append('<input type="text" class="form-control form-control-sm wf-fee-label" maxlength="200" list="wfFeeSuggestions" placeholder="Charge, e.g. Penalty" />'))
                .append($('<td></td>').append('<input type="number" class="form-control form-control-sm text-end wf-fee-amount" min="0" step="0.01" value="0" />'));
            if (exemptColumn) {
                const canExempt = $box.data('can-exempt') === true || $box.data('can-exempt') === 'true';
                $row.append($('<td></td>')
                    .append($('<div class="form-check mb-1"></div>').append($('<input type="checkbox" class="form-check-input wf-fee-exempt" />').prop('disabled', !canExempt)))
                    .append('<input type="text" class="form-control form-control-sm wf-fee-reason d-none" maxlength="500" placeholder="Order / reason" />'));
            }
            $row.append($('<td class="text-end"></td>').append('<button type="button" class="btn btn-sm btn-link text-danger p-0 wf-fee-remove" title="Remove"><i class="fa fa-trash"></i></button>'));
            $box.find('.wf-fee-items tbody').append($row);
            $row.find('.wf-fee-label').trigger('focus');
        });

        function saveFee($box, recalculate) {
            const items = [];
            let problem = null;
            $box.find('.wf-fee-item').each(function () {
                const $row = $(this);
                const label = ($row.find('.wf-fee-label').val() || '').trim();
                const exempt = $row.find('.wf-fee-exempt').prop('checked') === true;
                const reason = ($row.find('.wf-fee-reason').val() || '').trim();
                if (!label) { problem = problem || 'Name every charge.'; }
                if (exempt && !reason) { problem = problem || 'Give the order or reason for exempting "' + label + '".'; }
                items.push({
                    key: $row.data('key') || null,
                    label: label,
                    amount: feeNumber($row.find('.wf-fee-amount').val()),
                    exempt: exempt,
                    exemptReason: exempt ? reason : null,
                    note: $row.find('.wf-fee-note').data('note') || null
                });
            });
            if (!recalculate && problem) {
                toastr.warning(problem);
                return;
            }
            const confirmed = !recalculate ? Promise.resolve(true) : AppDialog.confirm({
                title: 'Back to the fee lines',
                message: 'Take the fee back to what the fee lines work out? The assessments stay in the history.',
                confirmText: 'Recalculate'
            });
            confirmed.then(function (ok) {
                if (ok) {
                    sendFee($box, recalculate, items);
                }
            });
        }

        function sendFee($box, recalculate, items) {
            const $buttons = $box.find('.wf-fee-save, .wf-fee-recalculate').add($box.closest('.modal-content').find('.wf-fee-proxy')).prop('disabled', true);
            $.ajax({
                url: '/Payments/SaveAssessment',
                type: 'POST',
                contentType: 'application/json',
                data: JSON.stringify({
                    subjectId: $box.data('subject-id'),
                    purpose: $box.data('purpose'),
                    items: recalculate ? [] : items,
                    recalculate: recalculate,
                    remarks: ($box.find('.wf-fee-remarks').val() || '').trim() || null
                }),
                headers: { RequestVerificationToken: $('input[name="__RequestVerificationToken"]').first().val() }
            }).done(function (res) {
                if (res && res.success) {
                    if (window.toastr) {
                        window.toastr.success(res.message || 'Fee assessment saved.');
                    }
                    setTimeout(function () { window.location.reload(); }, 700);
                } else {
                    toastr.error((res && res.message) || 'The fee assessment could not be saved.');
                    $buttons.prop('disabled', false);
                }
            }).fail(function () {
                toastr.error('The fee assessment could not be saved.');
                $buttons.prop('disabled', false);
            });
        }

        $(document).on('click', '.wf-fee-assessment .wf-fee-save', function () { saveFee($(this).closest('.wf-fee-assessment'), false); });
        $(document).on('click', '.wf-fee-assessment .wf-fee-recalculate', function () { saveFee($(this).closest('.wf-fee-assessment'), true); });
        // The fee dialog's footer buttons press the assessment's own (Save, Back to the fee lines)
        $(document).on('click', '.wf-fee-proxy', function () {
            $(this).closest('.modal-content').find('.wf-fee-assessment ' + $(this).data('target')).first().trigger('click');
        });

        $panel.on('click', '.wf-panel-history-toggle', function () {
            setHistory($panel.find('.wf-panel-history').hasClass('d-none'));
        });

        $(document).on('click', '#wfPanel .wf-panel-action', function () {
            const $button = $(this);
            const action = $button.data('action');
            if (action.kind === 'openPage') {
                window.location.href = WA.pageUrl(action, { subjectId: subjectId, formId: $panel.data('form-id') });
                return;
            }
            WA.open({
                subjectId: subjectId,
                taskId: $button.data('task-id'),
                action: action,
                mode: $button.data('mode') || (['endAction', 'recall', 'reassign', 'takeBack'].indexOf(action.kind) >= 0 ? action.kind : 'action'),
                formId: $panel.data('form-id'),
                // The page's own status (header badge, legacy fields) changed too: reload it
                onDone: function () { setTimeout(function () { window.location.reload(); }, 700); }
            });
        });

        load();
    });
})(window, jQuery);
