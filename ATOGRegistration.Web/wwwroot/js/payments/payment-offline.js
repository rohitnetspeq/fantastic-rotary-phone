/* Paying a fee offline (fee stages that accept it), shared by the form's fee box (payment-gate.js) and the Pay page:
     1. generate the challan and print it (Payments/Challan opens in a new tab; the same challan is returned while it
        can still be paid and the fee has not changed);
     2. pay it at the bank;
     3. upload the bank receipt (BR): number, date, bank, the receipt file. An officer verifies it; a receipt that is not
        accepted comes back with the reason and a valid one is uploaded against the same challan.

   PaymentOffline.open({
       subjectId: function () { return promise; },  // the saved application (saves the form first when needed)
       purpose, serviceCode, stageKey,              // the fee
       label: 'Application fee',
       rejectedReason: '…',                         // optional: why the last receipt was not accepted
       done: function (applicationId, message, submitted) { … } // after the receipt is recorded (submitted: a "Pay & submit"
                                                     // stage submitted the application with it)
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

    function day(value) {
        return value ? new Date(value).toLocaleDateString('en-IN', { day: '2-digit', month: 'short', year: 'numeric' }) : '';
    }

    function token() {
        const input = document.querySelector('input[name="__RequestVerificationToken"]');
        return input ? input.value : '';
    }

    function post(url, body) {
        return $.ajax({
            url: url,
            type: 'POST',
            contentType: 'application/json',
            headers: { RequestVerificationToken: token() },
            data: JSON.stringify(body)
        }).then(function (res) {
            if (!res || !res.success) {
                throw new Error((res && res.message) || 'The request failed.');
            }
            return res;
        }, function (xhr) {
            throw new Error((xhr.responseJSON && xhr.responseJSON.message) || 'The request failed.');
        });
    }

    /** The dialog, created once. */
    function modal() {
        let $modal = $('#payOfflineModal');
        if ($modal.length) {
            return $modal;
        }
        $modal = $(
            '<div class="modal fade" id="payOfflineModal" tabindex="-1" aria-labelledby="payOfflineTitle" aria-hidden="true">' +
            '<div class="modal-dialog modal-dialog-centered"><form class="modal-content" novalidate>' +
            '<div class="modal-header"><h5 class="modal-title" id="payOfflineTitle">Pay at the bank</h5>' +
            '<button type="button" class="btn-close" data-bs-dismiss="modal" aria-label="Close"></button></div>' +
            '<div class="modal-body">' +
            '<div class="alert alert-danger small py-2 d-none pay-offline-rejected" role="alert"></div>' +
            '<div class="fw-semibold mb-1">1. Challan</div>' +
            '<p class="small text-muted mb-2 pay-offline-challan-text">Generate the challan, print it and pay it at the bank.</p>' +
            '<button type="button" class="btn btn-sm btn-outline-primary mb-3 pay-offline-challan"><i class="fa fa-file-invoice me-1"></i>Generate challan</button>' +
            '<div class="fw-semibold mb-1">2. Bank receipt (BR)</div>' +
            '<fieldset class="pay-offline-receipt" disabled>' +
            '<div class="mb-2"><label class="form-label" for="payOfflineNumber">Bank receipt (BR) number</label>' +
            '<input class="form-control" id="payOfflineNumber" maxlength="100" required /></div>' +
            '<div class="row g-2 mb-2"><div class="col-6"><label class="form-label" for="payOfflineDate">Date paid</label>' +
            '<input class="form-control" id="payOfflineDate" type="date" required /></div>' +
            '<div class="col-6"><label class="form-label" for="payOfflineBank">Bank / branch <span class="text-muted">(optional)</span></label>' +
            '<input class="form-control" id="payOfflineBank" maxlength="200" /></div></div>' +
            '<div class="mb-2"><label class="form-label" for="payOfflineFile">Receipt (PDF or photo)</label>' +
            '<input class="form-control" id="payOfflineFile" type="file" accept=".pdf,image/*" required /></div>' +
            '</fieldset>' +
            '<div class="alert alert-danger small py-2 d-none pay-offline-error" role="alert"></div>' +
            '</div>' +
            '<div class="modal-footer"><button type="button" class="btn btn-light" data-bs-dismiss="modal">Cancel</button>' +
            '<button type="submit" class="btn btn-primary-purple" disabled>Upload receipt</button></div>' +
            '</form></div></div>');
        $('body').append($modal);
        return $modal;
    }

    function uploadFile(file) {
        const data = new FormData();
        data.append('file', file);
        return fetch('/Files/Upload', { method: 'POST', headers: { RequestVerificationToken: token() }, body: data })
            .then(function (response) { return response.json().then(function (body) { return { ok: response.ok, body: body }; }); })
            .then(function (result) {
                if (!result.ok || !result.body || !result.body.success) {
                    throw new Error((result.body && result.body.message) || 'The receipt could not be uploaded.');
                }
                return result.body;
            });
    }

    function open(options) {
        const $modal = modal();
        const $form = $modal.find('form');
        const $error = $modal.find('.pay-offline-error').addClass('d-none');
        const $receipt = $modal.find('.pay-offline-receipt').prop('disabled', true);
        const $submit = $form.find('[type="submit"]').prop('disabled', true);
        const $challanButton = $modal.find('.pay-offline-challan').prop('disabled', false);
        const $challanText = $modal.find('.pay-offline-challan-text');
        let applicationId = null;
        let challan = null;

        $modal.find('.pay-offline-rejected').toggleClass('d-none', !options.rejectedReason)
            .text(options.rejectedReason ? 'Your last bank receipt was not accepted: ' + options.rejectedReason + ' Upload a valid receipt for the same challan.' : '');
        $challanText.text((options.label || 'Fee') + ': generate the challan, print it and pay it at the bank.');
        $challanButton.html('<i class="fa fa-file-invoice me-1"></i>Generate challan');
        $form[0].reset();
        $('#payOfflineDate').attr('max', new Date().toISOString().slice(0, 10));

        function showChallan(c, print) {
            challan = c;
            $challanText.empty().append(
                $('<span></span>').text('Challan '),
                $('<strong></strong>').text(c.challanNumber),
                $('<span></span>').text(' · ' + money(c.amount) + ' · pay by ' + day(c.validUntil) + (c.isExpired ? ' (expired: upload the receipt you got for it)' : '')));
            $challanButton.html('<i class="fa fa-print me-1"></i>Print challan');
            $('#payOfflineDate').attr('min', String(c.createdOn).slice(0, 10));
            $receipt.prop('disabled', false);
            $submit.prop('disabled', false);
            if (print) {
                window.open('/Payments/Challan/' + encodeURIComponent(c.id), '_blank', 'noopener');
            }
        }

        /** The challan for the saved application (the open one, or a new one). */
        function loadChallan(print) {
            $challanButton.prop('disabled', true);
            $error.addClass('d-none');
            return Promise.resolve(applicationId || options.subjectId()).then(function (id) {
                if (!id) {
                    throw new Error('Your details could not be saved.');
                }
                applicationId = id;
                return post('/Payments/GenerateChallan', { subjectId: id, purpose: options.purpose, serviceCode: options.serviceCode || null, stageKey: options.stageKey || null });
            }).then(function (res) {
                showChallan(res.data, print);
            }).catch(function (err) {
                $error.removeClass('d-none').text((err && err.message) || 'The challan could not be generated.');
            }).then(function () {
                $challanButton.prop('disabled', false);
            });
        }

        $challanButton.off('click').on('click', function () {
            if (challan) {
                window.open('/Payments/Challan/' + encodeURIComponent(challan.id), '_blank', 'noopener');
            } else {
                loadChallan(true);
            }
        });

        // A challan already made (e.g. the receipt was not accepted): shown straight away
        if (options.challan) {
            applicationId = options.challan.subjectId;
            showChallan(options.challan, false);
        }

        $form.off('submit').on('submit', function (e) {
            e.preventDefault();
            const file = $('#payOfflineFile')[0].files[0];
            const number = $('#payOfflineNumber').val().trim();
            const paidOn = $('#payOfflineDate').val();
            if (!challan || !number || !paidOn || !file) {
                $error.removeClass('d-none').text('Enter the bank receipt number and date, and attach the receipt.');
                return;
            }
            $submit.prop('disabled', true);
            $error.addClass('d-none');

            const prepared = window.UploadPrepare ? UploadPrepare.prepare(file) : file;
            Promise.resolve(prepared).then(function (ready) {
                return uploadFile(ready || file);
            }).then(function (uploaded) {
                return post('/Payments/SubmitOffline', {
                    subjectId: applicationId,
                    purpose: options.purpose,
                    serviceCode: options.serviceCode || null,
                    stageKey: options.stageKey || null,
                    challanId: challan.id,
                    receiptNumber: number,
                    paidOn: paidOn,
                    bank: $('#payOfflineBank').val().trim() || null,
                    amount: challan.amount,
                    receiptPath: uploaded.filePath,
                    receiptName: file.name
                });
            }).then(function (res) {
                bootstrap.Modal.getOrCreateInstance($modal[0]).hide();
                if (typeof options.done === 'function') {
                    options.done(applicationId, res.message, res.submitted === true);
                } else {
                    notify('success', res.message);
                }
            }).catch(function (err) {
                $error.removeClass('d-none').text((err && err.message) || 'The bank receipt could not be saved.');
                $submit.prop('disabled', false);
            });
        });

        bootstrap.Modal.getOrCreateInstance($modal[0]).show();
    }

    window.PaymentOffline = { open: open, notify: notify };
})(window, jQuery);
