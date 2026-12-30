/* Masters → My lists: the lists the user keeps as cards (item counts are the items in their jurisdiction when the list
   is limited by it) and the chosen list's items in the shared grid (master-items-grid.js) without delete, order or
   extra fields. The last list opened is remembered in the URL (?list=code). */
(function (window, $) {
    'use strict';

    const BASE = '/MasterData/';

    $(function () {
        if (!$('#myListsPage').length) {
            return;
        }

        let lists = [];
        let current = null;

        const grid = window.MasterItemsGrid.create({
            admin: false,
            urls: {
                items: BASE + 'Items',
                save: BASE + 'SaveItem',
                importItems: BASE + 'ImportItems',
                exportItems: BASE + 'ExportItems',
                levelItems: BASE + 'LevelItems'
            },
            onChanged: function () { loadLists(); }
        });

        function scopeNote(l) {
            return l.managersByJurisdiction ? 'You see the items in your jurisdiction (Workflows → Jurisdictions).' : '';
        }

        function renderCards() {
            const term = ($('#myListsSearch').val() || '').trim().toLowerCase();
            const shown = lists.filter(function (l) {
                return !term || l.name.toLowerCase().indexOf(term) >= 0 || l.code.indexOf(term) >= 0;
            });
            const $cards = $('#myListsCards').empty();
            if (!shown.length && lists.length) {
                $cards.append($('<div class="text-muted small"></div>').text('No list matches.'));
            }
            shown.forEach(function (l) {
                const levels = (l.levels || []).map(function (v) { return v.name; }).join(' › ');
                $cards.append($('<button type="button" class="ml-card" role="listitem"></button>')
                    .toggleClass('active', !!current && current.listID === l.listID)
                    .attr('aria-pressed', !!current && current.listID === l.listID)
                    .append(
                        $('<div class="d-flex align-items-start gap-2"></div>').append(
                            $('<div class="flex-grow-1 text-truncate"></div>').append(
                                $('<div class="ml-card-name text-truncate"></div>').text(l.name),
                                $('<div class="ml-card-meta text-truncate"></div>').text(levels ? 'under ' + levels : l.code)),
                            $('<div class="ml-card-count"></div>').text(l.itemCount.toLocaleString())),
                        l.managersByJurisdiction ? $('<div class="ml-card-meta mt-1"><i class="fa fa-location-dot me-1"></i>Your jurisdiction</div>') : null)
                    .on('click', function () { open(l); }));
            });
        }

        function loadLists() {
            return window.MasterItemsGrid.call('GET', BASE + 'Lists').then(function (res) {
                lists = res.data || [];
                $('#myListsEmpty').toggleClass('d-none', lists.length > 0);
                $('#myListsCards, #myListsFind').toggleClass('d-none', lists.length === 0);
                // A long set of lists gets the search box
                $('#myListsFind').toggleClass('invisible', lists.length < 7);
                if (current) {
                    current = lists.filter(function (l) { return l.listID === current.listID; })[0] || null;
                }
                renderCards();
            }).catch(function (m) {
                $('#myListsCards').empty().append($('<div class="text-danger small"></div>').text(m));
            });
        }

        function open(l) {
            current = l;
            renderCards();
            $('#myListsGrid').removeClass('d-none');
            grid.setList(l, scopeNote(l));
            try {
                const url = new URL(window.location.href);
                url.searchParams.set('list', l.code);
                window.history.replaceState(null, '', url);
            } catch (e) {
                // Old browsers: no remembered list
            }
        }

        $('#myListsSearch').on('input', renderCards);

        loadLists().then(function () {
            const wanted = new URLSearchParams(window.location.search).get('list');
            const first = lists.filter(function (l) { return l.code === wanted; })[0] || (lists.length === 1 ? lists[0] : null);
            if (first) {
                open(first);
            }
        });
    });
})(window, jQuery);
