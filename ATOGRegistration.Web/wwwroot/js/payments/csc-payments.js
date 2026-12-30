/* CSC payments register (Csc/Payments): filter, pages and each payment's answers from CSC. */
(function ($) {
    'use strict';

    const $list = $('#cscPaymentList');
    if (!$list.length) {
        return;
    }
    const $filter = $('#cscFilter');
    const spinner = '<div class="text-center py-4"><div class="spinner-border spinner-border-sm"></div></div>';

    function load(page) {
        $list.html(spinner);
        $.get($list.data('url') + '?' + $filter.serialize() + '&page=' + (page || 1)).done(function (html) {
            $list.html(html);
        }).fail(function () {
            $list.html('<div class="alert alert-danger">The payments could not be loaded.</div>');
        });
    }

    $filter.on('submit', function (e) {
        e.preventDefault();
        load(1);
    });

    $list.on('click', '.csc-page', function () {
        load($(this).data('page'));
    });

    $list.on('click', '.csc-logs', function () {
        const $body = $('#cscLogsBody').html(spinner);
        bootstrap.Modal.getOrCreateInstance(document.getElementById('cscLogsModal')).show();
        $.get($list.data('logs-url'), { id: $(this).data('id') }).done(function (html) {
            $body.html(html);
        }).fail(function () {
            $body.html('<div class="alert alert-danger">The answers could not be loaded.</div>');
        });
    });

    load(1);
})(jQuery);
