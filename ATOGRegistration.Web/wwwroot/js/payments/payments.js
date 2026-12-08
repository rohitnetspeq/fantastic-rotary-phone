/* Payment pages: hand-over to the gateway (auto-submit form or Razorpay Checkout), print receipt, single submit,
   and the _PaymentPanel box any page can include (loaded from data-pay-panel-url). */
(function (window, document) {
    'use strict';

    function openRazorpay(container) {
        let options;
        try {
            options = JSON.parse(container.getAttribute('data-options') || '{}');
        } catch (err) {
            window.location.href = container.getAttribute('data-result-url');
            return;
        }

        const button = document.getElementById('payOpenRazorpay');
        if (typeof window.Razorpay !== 'function') {
            // The gateway script did not load (blocked network): let the result page check the status
            window.location.href = container.getAttribute('data-result-url');
            return;
        }

        // Closing the window without paying: the result page asks Razorpay what happened
        options.modal = { ondismiss: function () { window.location.href = container.getAttribute('data-result-url'); } };
        const checkout = new window.Razorpay(options);
        checkout.open();
        if (button) {
            button.classList.remove('d-none');
            button.addEventListener('click', function () { checkout.open(); });
        }
    }

    function loadPanels() {
        document.querySelectorAll('[data-pay-panel-url]').forEach(function (panel) {
            fetch(panel.getAttribute('data-pay-panel-url'), { credentials: 'same-origin', headers: { 'X-Requested-With': 'XMLHttpRequest' } })
                .then(function (response) { return response.ok ? response.text() : ''; })
                .then(function (html) {
                    if (html.trim()) {
                        panel.innerHTML = html;
                        panel.classList.remove('d-none');
                    }
                })
                .catch(function () { /* no fee box when it cannot be loaded */ });
        });
    }

    document.addEventListener('DOMContentLoaded', function () {
        loadPanels();

        const container = document.getElementById('payCheckout');
        if (container) {
            const mode = container.getAttribute('data-mode');
            if (mode === 'post') {
                const form = document.getElementById('payGatewayForm');
                if (form) {
                    form.submit();
                }
            } else if (mode === 'razorpay') {
                openRazorpay(container);
            }
        }

        // One click only: a second submit would start a second payment
        document.querySelectorAll('.pay-submit').forEach(function (button) {
            button.form.addEventListener('submit', function () {
                button.disabled = true;
                button.innerHTML = '<span class="spinner-border spinner-border-sm me-1"></span>Starting…';
            });
        });

        document.querySelectorAll('.pay-print').forEach(function (button) {
            button.addEventListener('click', function () { window.print(); });
        });
    });
})(window, document);
