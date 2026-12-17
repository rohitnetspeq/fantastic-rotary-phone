/* Fee stages on the applicant's form (Admin → Payments → Fee stages). When the current stage collects a fee that is
   not paid yet, the form's Submit is taken over:
     - pay, then submit: the answers are saved, the applicant pays and comes back to this form to submit;
     - pay & submit:     the answers are saved, the applicant pays, and the payment submits the application.
   The server refuses to submit while the fee is unpaid, so this only guides the applicant.
   When the stage also accepts offline payment, "Pay at the bank (challan)" saves the answers, generates the challan to
   pay at the bank, then takes the bank receipt for an officer to verify (payment-offline.js); the applicant may then
   submit, or with pay & submit the receipt submits the application (a stage without a gateway account is paid offline
   only).

   PaymentGate.attach(survey, {
       formId: '…',                                  // the form (its service when nothing is saved yet)
       applicationId: function () { return …; },     // the saved application, if any
       stage: '…',                                   // optional: a page's own stage key
       save: function (data, how) { return promise; }, // saves the answers WITHOUT submitting; resolves the application id.
                                                     // how.awaitingPayment: the finished form goes to pay (Payment pending)
       returnUrl: function (applicationId) { … }     // the form again (pay, then submit)
   }); */
(function (window, $) {
    'use strict';

    function notify(type, message) {
        if (window.toastr) {
            window.toastr[type](message);
        } else {
            window.alert(message);
        }
    }

    function money(amount) {
        return '₹' + Number(amount || 0).toLocaleString('en-IN', { minimumFractionDigits: 2, maximumFractionDigits: 2 });
    }

    function load(options) {
        return $.ajax({
            url: '/Payments/Gate',
            data: { formId: options.formId || '', applicationId: options.applicationId() || '', stage: options.stage || '' },
            cache: false
        }).then(function (res) {
            const data = res && res.success ? res.data : null;
            return data && (data.active || cscShown(data)) ? data : null;
        }, function () {
            return null; // no box when it cannot be loaded; submitting still checks the fee
        });
    }

    /** The VLE service fee box is shown (to a VLE, while due or once paid). */
    function cscShown(gate) {
        return !!(gate && gate.csc && (gate.csc.required || gate.csc.paid));
    }

    /** The VLE must still pay the VLE service fee before anything else. */
    function cscDue(gate) {
        return !!(gate && gate.csc && gate.csc.required && !gate.csc.paid);
    }

    function renderCsc(csc, $before) {
        const $box = $('<div class="card border-0 shadow-sm mb-3 pay-gate pay-gate-csc"></div>');
        const $body = $('<div class="card-body p-3 d-flex flex-wrap align-items-center gap-3"></div>').appendTo($box);
        $body.append('<span class="pay-panel-icon"><i class="fa fa-wallet"></i></span>');
        const $text = $('<div class="me-auto"></div>').appendTo($body);
        $text.append($('<div class="small text-muted"></div>').text(csc.label + ' (CSC ID ' + (csc.cscId || '') + ')'));
        const $amount = $('<div class="fw-semibold"></div>').text(money(csc.amount)).appendTo($text);
        if (csc.paid) {
            $amount.append(' <span class="badge bg-success ms-1">Paid</span>');
        } else {
            $text.append($('<div class="small text-muted"></div>').text(
                'Paid once from your CSC wallet before any other fee. Press "Save & pay VLE fee": your details are saved, and after paying you come back here.'));
            if (csc.pendingPaymentId) {
                $text.append($('<div class="small text-warning"></div>').text('An earlier wallet payment is waiting for the answer from CSC. Check it before paying again.'));
            }
        }
        $before.before($box);
        return $box;
    }

    function render(gate, $before) {
        const $box = $('<div class="card border-0 shadow-sm mb-3 pay-gate"></div>');
        const $body = $('<div class="card-body p-3 d-flex flex-wrap align-items-center gap-3"></div>').appendTo($box);
        $body.append('<span class="pay-panel-icon"><i class="fa fa-indian-rupee-sign"></i></span>');

        const $text = $('<div class="me-auto"></div>').appendTo($body);
        $text.append($('<div class="small text-muted"></div>').text(gate.label));
        const $amount = $('<div class="fw-semibold"></div>').appendTo($text);

        if (gate.offlineAwaiting) {
            $amount.text(gate.total != null ? money(gate.total) : '').append(' <span class="badge bg-warning text-dark ms-1">Receipt sent for verification</span>');
            $text.append($('<div class="small text-muted"></div>').text('Bank receipt ' + (gate.offlineReceiptNumber || '') + ' will be verified by an officer. You can submit now.'));
        } else if (gate.paid) {
            $amount.text(money(gate.total)).append(' <span class="badge bg-success ms-1">Paid</span>');
            $text.append($('<div class="small text-muted"></div>').text('Order ' + (gate.paidOrderId || '') + '. You can submit now.'));
            if (gate.paidTransactionId) {
                $body.append($('<a class="btn btn-sm btn-outline-secondary"><i class="fa fa-receipt me-1"></i>Receipt</a>')
                    .attr('href', '/Payments/Result/' + encodeURIComponent(gate.paidTransactionId)));
            }
        } else {
            $amount.text(gate.total != null ? money(gate.total) : 'Worked out from your answers when you continue');
            const how = !gate.online
                ? 'Generate the challan, pay it at the bank, then upload the bank receipt. An officer verifies it; '
                    + (gate.autoSubmit ? 'uploading it submits the application.' : 'you can submit once it is uploaded.')
                : gate.autoSubmit
                    ? 'Press "Pay & submit": your details are saved, you pay the fee, and the application is submitted as soon as the payment succeeds.'
                    : 'Pay the fee before submitting. Press "Save & pay fee": your details are saved, and after paying you come back here to submit.';
            $text.append($('<div class="small text-muted"></div>').text(how));
            if (gate.offlineRejectedReason) {
                $text.append($('<div class="small text-danger"></div>').text('Your last bank receipt was not accepted: ' + gate.offlineRejectedReason));
            }
            if (gate.awaitingConfirmation) {
                $text.append($('<div class="small text-warning"></div>').text('An earlier payment is awaiting confirmation from the bank. Do not pay again until it is confirmed.'));
            } else if (gate.reason) {
                $text.append($('<div class="small text-danger"></div>').text(gate.reason));
            }
        }

        $before.before($box);
        return $body;
    }

    // ------------------------------------------------------------------ offline payment (challan, bank receipt)

    /** Challan and bank receipt (payment-offline.js); the answers are saved first, then the saved application opens. */
    function payOffline(survey, gate, options) {
        PaymentOffline.open({
            subjectId: function () { return options.applicationId() || options.save(survey.data, { awaitingPayment: true }); },
            purpose: gate.purpose,
            serviceCode: gate.serviceCode,
            stageKey: gate.stageKey,
            label: gate.label,
            rejectedReason: gate.offlineRejectedReason,
            done: function (applicationId, message, submitted) {
                notify('success', message);
                // Pay & submit: the receipt submitted the application (as an online payment does). Otherwise continue
                // on the saved application: it now shows the receipt and lets the applicant submit
                window.location.href = submitted ? '/' : options.returnUrl(applicationId);
            }
        });
    }

    function payUrl(gate, applicationId, returnTo) {
        return '/Payments/Pay?' + $.param({
            applicationId: applicationId,
            purpose: gate.purpose,
            serviceCode: gate.serviceCode,
            stage: gate.stageKey,
            returnTo: returnTo
        });
    }

    function attach(survey, options) {
        if (!survey || !options || typeof options.save !== 'function') {
            return;
        }

        let gate = null;
        let busy = false;

        load(options).then(function (loaded) {
            gate = loaded;
            if (!gate) {
                return;
            }
            const $form = $('#surveyContainer').closest('.card');
            if (cscShown(gate)) {
                renderCsc(gate.csc, $form);
                if (cscDue(gate)) {
                    survey.completeText = 'Save & pay VLE fee';
                }
            }
            if (!gate.active) {
                return;
            }
            const $body = render(gate, $form);
            if (gate.paid || gate.offlineAwaiting) {
                return;
            }
            // Paying is the last step: the fee box shows where the form is submitted (the preview, or the last page
            // of a form without one), not on every page
            const $box = $body.closest('.pay-gate');
            function showAtEnd() {
                const atEnd = survey.state === 'preview' || (!survey.showPreviewBeforeComplete && survey.isLastPage);
                $box.toggle(atEnd);
            }
            showAtEnd();
            survey.onAfterRenderPage.add(showAtEnd);
            survey.onCurrentPageChanged.add(showAtEnd);
            if (gate.allowOffline && gate.canPayOffline) {
                $body.append($('<button type="button" class="btn btn-sm btn-outline-secondary"></button>')
                    .append('<i class="fa fa-file-invoice me-1"></i>', gate.online ? 'Pay at the bank (challan)' : 'Challan & bank receipt')
                    .on('click', function () { payOffline(survey, gate, options); }));
            }
            if (!cscDue(gate)) {
                survey.completeText = !gate.online ? 'Save & pay at the bank' : gate.autoSubmit ? 'Pay & submit' : 'Save & pay fee';
            }
        });

        // Runs after the form is validated; cancelling keeps the applicant on the form
        survey.onCompleting.add(function (sender, completing) {
            // A VLE pays the VLE service fee first: save, pay from the CSC wallet, come back here
            if (cscDue(gate)) {
                completing.allow = false;
                if (busy) {
                    return;
                }
                busy = true;
                Promise.resolve(options.save(sender.data, { awaitingPayment: true })).then(function (applicationId) {
                    if (!applicationId) {
                        throw new Error('Your details could not be saved.');
                    }
                    window.location.href = '/Csc/Pay?' + $.param({ applicationId: applicationId, returnTo: options.returnUrl(applicationId) });
                }).catch(function (err) {
                    busy = false;
                    notify('error', (err && err.message) || 'Your details could not be saved.');
                });
                return;
            }
            if (!gate || !gate.active || gate.paid || gate.offlineAwaiting) {
                return;
            }
            // Offline only (no gateway account): the receipt is uploaded first
            if (!gate.online) {
                completing.allow = false;
                if (gate.allowOffline && gate.canPayOffline) {
                    payOffline(sender, gate, options);
                } else {
                    notify('warning', gate.reason || 'This fee cannot be paid now.');
                }
                return;
            }
            completing.allow = false;
            if (busy) {
                return;
            }
            if (gate.awaitingConfirmation) {
                notify('warning', 'Your earlier payment is awaiting confirmation from the bank. Please check again later.');
                return;
            }

            busy = true;
            Promise.resolve(options.save(sender.data, { awaitingPayment: true })).then(function (applicationId) {
                if (!applicationId) {
                    throw new Error('Your details could not be saved.');
                }
                const back = gate.autoSubmit ? '/' : options.returnUrl(applicationId);
                window.location.href = payUrl(gate, applicationId, back);
            }).catch(function (err) {
                busy = false;
                notify('error', (err && err.message) || 'Your details could not be saved.');
            });
        });
    }

    window.PaymentGate = { attach: attach };
})(window, jQuery);
