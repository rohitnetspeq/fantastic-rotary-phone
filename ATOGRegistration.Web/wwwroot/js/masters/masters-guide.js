/* Developer guide tab of the Masters page (ATOGRegistration SuperAdmin only): fills "Your lists and their URLs" with every list, what it
   sits under (the parent= of a cascading question), whether it is a jurisdiction level, and a copyable choices URL.
   MastersGuide.init() runs each time the tab's partial is loaded. */
(function (window, $) {
    'use strict';

    function copy(text, $button) {
        const done = function () {
            $button.find('i').attr('class', 'fa fa-check');
            window.setTimeout(function () { $button.find('i').attr('class', 'fa fa-copy'); }, 1200);
        };
        if (navigator.clipboard && window.isSecureContext) {
            navigator.clipboard.writeText(text).then(done);
        } else {
            const $area = $('<textarea class="visually-hidden"></textarea>').val(text).appendTo('body');
            $area[0].select();
            document.execCommand('copy');
            $area.remove();
            done();
        }
    }

    function init() {
        if (!$('#mgPage').length) {
            return;
        }
        const $body = $('#mgListTable tbody');
        let lists = [];
        let levels = [];

        function render() {
            const term = ($('#mgListSearch').val() || '').trim().toLowerCase();
            $body.empty();
            const shown = lists.filter(function (l) {
                return !term || l.name.toLowerCase().indexOf(term) >= 0 || l.code.indexOf(term) >= 0;
            });
            if (!shown.length) {
                $body.append('<tr><td colspan="6" class="text-muted text-center py-3">No list matches.</td></tr>');
            }
            shown.forEach(function (l) {
                const parent = (l.levels || []).length ? l.levels[l.levels.length - 1] : null;
                const url = '/Admin/Masters/GetListItemsJson?list=' + encodeURIComponent(l.code) + (parent ? '&parent={parentQuestion}' : '');
                const isLevel = levels.indexOf(l.code) >= 0;
                const $copy = $('<button type="button" class="btn btn-sm btn-light" title="Copy URL"></button>')
                    .attr('aria-label', 'Copy the URL of ' + l.name).append('<i class="fa fa-copy"></i>')
                    .on('click', function () { copy(url, $copy); });
                $body.append($('<tr></tr>').toggleClass('text-muted', !l.isActive).append(
                    $('<td></td>').text(l.name).append(
                        l.builtIn ? ' <span class="badge text-bg-light border">built-in</span>' : '',
                        isLevel ? ' <span class="badge text-bg-light border">jurisdiction</span>' : '',
                        l.isActive ? '' : ' <span class="badge bg-secondary">inactive</span>'),
                    $('<td></td>').append($('<code></code>').text(l.code)),
                    $('<td></td>').append(parent
                        ? $('<span></span>').text(parent.name + ' ').append($('<code></code>').text(parent.code))
                        : $('<span class="text-muted">—</span>')),
                    $('<td></td>').text(l.itemCount.toLocaleString()),
                    $('<td class="mg-url"></td>').append($('<code></code>').text(url)),
                    $('<td class="text-end"></td>').append($copy)));
            });
        }

        const listsCall = $.getJSON('/Admin/Masters/MasterListsJson');
        const levelsCall = $.getJSON('/Admin/Workflows/JurisdictionLevels').then(null, function () { return $.Deferred().resolve({ data: [] }); });
        $.when(listsCall, levelsCall).done(function (a, b) {
            const listsRes = a[0];
            const levelsRes = b && b[0] ? b[0] : b;
            lists = (listsRes && listsRes.success ? listsRes.data : []) || [];
            lists.sort(function (x, y) { return (x.builtIn ? 0 : 1) - (y.builtIn ? 0 : 1) || x.name.localeCompare(y.name); });
            levels = ((levelsRes && levelsRes.data) || []).map(function (lv) { return lv.masterCode; });
            render();
        }).fail(function () {
            $body.html('<tr><td colspan="6" class="text-danger text-center py-3">The lists could not be loaded.</td></tr>');
        });

        $('#mgListSearch').off().on('input', render);

        // In-page links scroll inside the tab
        $('#mgPage .mg-toc a').off().on('click', function (e) {
            const target = document.querySelector($(this).attr('href'));
            if (target) {
                e.preventDefault();
                target.scrollIntoView({ behavior: 'smooth', block: 'start' });
            }
        });
    }

    window.MastersGuide = { init: init };
})(window, jQuery);
