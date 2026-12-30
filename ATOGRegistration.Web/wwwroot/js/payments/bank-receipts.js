/* Bank Receipts (Payments/Receipts): accept or return a bank receipt, and filter the list. */
(function (window, document) {
    'use strict';

    function notify(type, message) {
        if (window.toastr) {
            window.toastr[type](message);
        } else {
            window.alert(message);
        }
    }

    function token() {
        const input = document.querySelector('input[name="__RequestVerificationToken"]');
        return input ? input.value : '';
    }

    function verify(id, approve, remarks, button) {
        if (button) button.disabled = true;
        return fetch('/Payments/VerifyReceipt?id=' + encodeURIComponent(id), {
            method: 'POST',
            headers: { 'Content-Type': 'application/json', 'RequestVerificationToken': token() },
            body: JSON.stringify({ approve: approve, remarks: remarks || null })
        })
            .then(function (r) { return r.json(); })
            .then(function (result) {
                if (!result.success) {
                    notify('error', result.message || 'The bank receipt could not be verified.');
                    if (button) button.disabled = false;
                    return false;
                }
                notify('success', result.message);
                const row = document.querySelector('[data-id="' + id + '"]');
                const tr = row ? row.closest('tr') : null;
                if (tr) tr.remove();
                return true;
            })
            .catch(function () {
                notify('error', 'The bank receipt could not be verified.');
                if (button) button.disabled = false;
                return false;
            });
    }

    document.querySelectorAll('.receipt-accept').forEach(function (button) {
        button.addEventListener('click', function () {
            AppDialog.confirm({
                title: 'Accept bank receipt',
                message: 'Accept the bank receipt of ' + button.getAttribute('data-label') + '? The fee is then paid and the application moves on.',
                confirmText: 'Accept'
            }).then(function (ok) {
                if (ok)
                    verify(button.getAttribute('data-id'), true, null, button);
            });
        });
    });

    const modalElement = document.getElementById('receiptReturnModal');
    const modal = modalElement && window.bootstrap ? new window.bootstrap.Modal(modalElement) : null;
    const remarks = document.getElementById('receiptReturnRemarks');
    let returning = null;

    document.querySelectorAll('.receipt-return').forEach(function (button) {
        button.addEventListener('click', function () {
            returning = button;
            remarks.value = '';
            document.getElementById('receiptReturnTitle').textContent = 'Return bank receipt of ' + button.getAttribute('data-label');
            if (modal) modal.show();
        });
    });

    const confirm = document.querySelector('.receipt-return-confirm');
    if (confirm) {
        confirm.addEventListener('click', function () {
            const text = remarks.value.trim();
            if (!text) {
                notify('warning', 'Say why the bank receipt is not accepted.');
                remarks.focus();
                return;
            }
            confirm.disabled = true;
            verify(returning.getAttribute('data-id'), false, text, returning).then(function (done) {
                confirm.disabled = false;
                if (done && modal) modal.hide();
            });
        });
    }

    const search = document.querySelector('.receipts-search');
    if (search) {
        search.addEventListener('input', function () {
            const term = search.value.trim().toLowerCase();
            document.querySelectorAll('.receipts-table tbody tr').forEach(function (tr) {
                tr.hidden = term.length > 0 && (tr.getAttribute('data-search') || '').indexOf(term) < 0;
            });
        });
    }
})(window, document);
