/* Pay page (Payments/Pay): choosing how to pay shows that method's steps and button; "Pay at the bank" opens the
   challan / bank receipt dialog (payment-offline.js); the page shows the receipt awaiting verification afterwards. */
(function (window, $) {
    'use strict';

    $(function () {
        const $page = $('.pay-v2');
        if (!$page.length) {
            return;
        }

        // Payment method: only the chosen method's panel is shown (both stay visible without this script)
        const $choices = $page.find('input[name="payMethod"]');
        function showMethod() {
            if (!$choices.length) {
                return;
            }
            const chosen = $choices.filter(':checked').val() || $choices.first().val();
            $choices.filter('[value="' + chosen + '"]').prop('checked', true);
            $choices.each(function () {
                $(this).closest('.pay-method-option').toggleClass('is-selected', this.checked);
            });
            $page.find('.pay-method-panel').each(function () {
                $(this).toggleClass('d-none', $(this).data('method') !== chosen);
            });
        }
        $choices.on('change', showMethod);
        showMethod();

        // The online button: stop a second click while the gateway page loads
        $page.find('.pay-online-form').on('submit', function () {
            $(this).find('.pay-submit').prop('disabled', true)
                .html('<span class="spinner-border spinner-border-sm me-2" aria-hidden="true"></span>Taking you to the payment page…');
        });

        $page.on('click', '.pay-offline-open', function () {
            const $button = $(this);
            const challan = $button.attr('data-challan');
            window.PaymentOffline.open({
                subjectId: function () { return $button.attr('data-subject-id'); },
                purpose: $button.attr('data-purpose'),
                serviceCode: $button.attr('data-service-code') || null,
                stageKey: $button.attr('data-stage') || null,
                rejectedReason: $button.attr('data-rejected') || null,
                challan: challan ? JSON.parse(challan) : null,
                done: function (id, message) {
                    window.PaymentOffline.notify('success', message);
                    window.location.reload();
                }
            });
        });

        // Back from the gateway with the browser's back button: the button works again
        window.addEventListener('pageshow', function (e) {
            if (e.persisted) {
                window.location.reload();
            }
        });
    });
})(window, jQuery);
