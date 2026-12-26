/* Master lists tab of the Masters page: lists (each optionally under a parent list, e.g. Forest Division › Range ›
   Beat, or under a fixed master: District, Block, GPU, …), who keeps each list besides administrators (Masters → My
   lists), and their items in the shared grid (master-items-grid.js). Forms take a question's choices from a list and the
   workflow's jurisdiction levels can be lists. MasterLists.init() runs each time the tab's partial is loaded. */
(function (window, $) {
    'use strict';

    const BASE = '/Admin/Masters/';

    function toast(type, message) {
        if (window.toastr) {
            window.toastr[type](message);
        } else {
            window.alert(message);
        }
    }

    function call(type, action, body, query) {
        return window.MasterItemsGrid.call(type, BASE + action, body, query);
    }

    function debounce(fn) {
        let timer = null;
        return function () {
            window.clearTimeout(timer);
            timer = window.setTimeout(fn, 300);
        };
    }

    function init() {
        if (!$('#mlPage').length) {
            return;
        }
        // Modals are moved to the body so the tab's layout cannot clip them
        ['#mlListModal', '#mlManagersModal'].forEach(function (id) {
            $('body > ' + id).remove();
            $(id).appendTo('body');
        });
        const listModal = new bootstrap.Modal(document.getElementById('mlListModal'));
        const managersModal = new bootstrap.Modal(document.getElementById('mlManagersModal'));

        let lists = [];
        let fixedMasters = [];   // [{ code, name, parentCode }]: District, Block, GPU, …
        let list = null;
        let editingList = null;

        const grid = window.MasterItemsGrid.create({
            admin: true,
            urls: {
                items: BASE + 'MasterListItems',
                save: BASE + 'SaveMasterListItem',
                remove: BASE + 'DeleteMasterListItem',
                importItems: BASE + 'ImportMasterListItems',
                exportItems: BASE + 'ExportMasterListItems',
                levelItems: BASE + 'MasterLevelItems'
            },
            onChanged: function () { loadLists(); }
        });

        function listById(id) {
            return lists.filter(function (l) { return l.listID === id; })[0] || null;
        }

        function renderLists() {
            const term = ($('#mlListSearch').val() || '').trim().toLowerCase();
            const shown = lists.filter(function (l) {
                return !term || l.name.toLowerCase().indexOf(term) >= 0 || l.code.indexOf(term) >= 0;
            });
            const $box = $('#mlLists').empty();
            if (!shown.length) {
                $box.append($('<div class="list-group-item text-muted small"></div>').text(lists.length ? 'No list matches.' : 'No lists yet: add one, e.g. Forest division.'));
            }
            // Built-in masters first (District › Block › GPU, disability types, …), then the lists added here
            shown.sort(function (a, b) { return (a.builtIn ? 0 : 1) - (b.builtIn ? 0 : 1); });
            let group = null;
            shown.forEach(function (l) {
                const heading = l.builtIn ? 'Built-in' : 'Added here';
                if (heading !== group) {
                    group = heading;
                    $box.append($('<div class="list-group-item bg-light small fw-semibold text-uppercase text-muted py-1"></div>').text(heading));
                }
                const managed = l.managerCount > 0;
                $box.append($('<div class="list-group-item list-group-item-action d-flex align-items-center gap-2" role="option" tabindex="0"></div>')
                    .toggleClass('active', !!list && list.listID === l.listID).attr('aria-selected', !!list && list.listID === l.listID)
                    .append($('<div class="flex-grow-1 text-truncate"></div>')
                        .append($('<div class="fw-medium text-truncate"></div>').text(l.name).append(l.isActive ? '' : ' <span class="badge bg-secondary">Inactive</span>'))
                        .append($('<div class="small opacity-75 text-truncate"></div>').text((l.parentListName ? 'under ' + l.parentListName + ' · ' : '') + l.code)))
                    .append($('<span class="small text-nowrap"></span>').text(l.itemCount.toLocaleString() + ' item(s)'))
                    .append($('<button type="button" class="btn btn-sm position-relative"></button>').addClass(managed ? 'btn-outline-primary' : 'btn-light')
                        .attr('title', managed ? l.managerCount + ' manager(s): change who keeps it' : 'Who else keeps this list')
                        .attr('aria-label', 'Managers of ' + l.name)
                        .append('<i class="fa fa-user-gear"></i>')
                        .on('click', function (e) { e.stopPropagation(); openManagers(l); }))
                    .append($('<button type="button" class="btn btn-sm btn-light" title="Edit list"></button>').attr('aria-label', 'Edit ' + l.name)
                        .append('<i class="fa fa-pen"></i>')
                        .on('click', function (e) { e.stopPropagation(); openList(l); }))
                    .on('click', function () { select(l); })
                    .on('keydown', function (e) {
                        if (e.key === 'Enter' || e.key === ' ') {
                            e.preventDefault();
                            select(l);
                        }
                    }));
            });
        }

        function loadLists() {
            return call('GET', 'MasterListsJson').then(function (res) {
                lists = res.data || [];
                if (list) {
                    list = listById(list.listID);
                }
                renderLists();
            }).catch(function (m) { toast('error', m); });
        }

        function select(l) {
            list = l;
            renderLists();
            grid.setList(l, 'In a form: a dropdown with "Master list" = ' + l.code
                + (l.parentListName ? ' and "Depends on" = the ' + l.parentListName + ' question.' : '.')
                + ' In the workflow: Workflows → Jurisdictions → Add level.');
        }

        $('#mlListSearch').off().on('input', debounce(renderLists));

        // ---------------------------------------------------------------- lists

        function openList(l) {
            editingList = l || null;
            const fixed = !!(l && l.builtIn);
            $('#mlListModalLabel').text(fixed ? 'Edit built-in master' : l ? 'Edit list' : 'Add list');
            $('#mlListName').val(l ? l.name : '');
            $('#mlListCode').val(l ? l.code : '').data('typed', !!l).prop('readonly', !!(l && (l.itemCount > 0 || fixed)));
            // A fixed master ("m:district") or another list ("l:5")
            const $parent = $('#mlListParent').empty().append($('<option value=""></option>').text('Nothing (a top list)'));
            const $masters = $('<optgroup label="Fixed masters"></optgroup>').appendTo($parent);
            fixedMasters.forEach(function (m) {
                $masters.append($('<option></option>').val('m:' + m.code).text(m.name));
            });
            // Built-in masters are offered above, as fixed masters
            const others = lists.filter(function (x) { return !x.builtIn && (!l || x.listID !== l.listID); });
            if (others.length) {
                const $lists = $('<optgroup label="Master lists"></optgroup>').appendTo($parent);
                others.forEach(function (x) {
                    $lists.append($('<option></option>').val('l:' + x.listID).text(x.name));
                });
            }
            $parent.val(l && l.parentMaster ? 'm:' + l.parentMaster : l && l.parentListID ? 'l:' + l.parentListID : '')
                .prop('disabled', !!(l && (l.itemCount > 0 || fixed)));
            $('#mlListOrder').val(l ? l.sortOrder : 0);
            $('#mlListActive').prop('checked', !l || l.isActive).prop('disabled', fixed);
            $('#mlListDelete').toggleClass('d-none', !l || fixed);
            $('#mlListError').addClass('d-none');
            listModal.show();
        }

        $('#mlAddList').off().on('click', function () { openList(null); });
        $('#mlListName').off().on('input', function () {
            if (!editingList && !$('#mlListCode').data('typed')) {
                $('#mlListCode').val($(this).val().toLowerCase().replace(/[^a-z0-9]+/g, '-').replace(/^-+|-+$/g, '').replace(/^[0-9-]+/, ''));
            }
        });
        $('#mlListCode').off().on('input', function () { $(this).data('typed', true); });

        $('#mlListForm').off().on('submit', function (e) {
            e.preventDefault();
            const under = $('#mlListParent').val() || '';
            call('POST', 'SaveMasterList', {
                listID: editingList ? editingList.listID : null,
                name: $('#mlListName').val().trim(),
                code: $('#mlListCode').val().trim(),
                parentListID: under.indexOf('l:') === 0 ? Number(under.substring(2)) : null,
                parentMaster: under.indexOf('m:') === 0 ? under.substring(2) : null,
                sortOrder: parseInt($('#mlListOrder').val(), 10) || 0,
                isActive: $('#mlListActive').is(':checked')
            }).then(function (res) {
                listModal.hide();
                toast('success', res.message || 'Saved.');
                return loadLists().then(function () {
                    const saved = res.data && listById(res.data.listID);
                    if (saved) {
                        select(saved);
                    }
                });
            }).catch(function (m) { $('#mlListError').removeClass('d-none').text(m); });
        });

        $('#mlListDelete').off().on('click', function () {
            if (!editingList) {
                return;
            }
            AppDialog.confirm({ title: 'Delete the list "' + editingList.name + '"', message: 'The list and its items are deleted.', confirmText: 'Delete', variant: 'danger' }).then(function (ok) {
                if (!ok) {
                    return;
                }
                call('POST', 'DeleteMasterList', {}, { id: editingList.listID }).then(function () {
                    listModal.hide();
                    if (list && list.listID === editingList.listID) {
                        list = null;
                        grid.setList(null);
                    }
                    toast('success', 'List deleted.');
                    return loadLists();
                }).catch(function (m) { $('#mlListError').removeClass('d-none').text(m); });
            });
        });

        // ---------------------------------------------------------------- managers

        let mgrList = null;
        let mgrRoles = {};         // role name → true
        let mgrUsers = {};         // userId → display name
        let allRoles = [];         // [{ value, text }]

        function mgrSummary() {
            const roles = Object.keys(mgrRoles).length;
            const users = Object.keys(mgrUsers).length;
            $('#mlMgrSummary').text(roles + users === 0 ? 'Only administrators keep it.' : roles + ' role(s), ' + users + ' person(s)');
        }

        function renderRoles() {
            const term = ($('#mlMgrRoleSearch').val() || '').trim().toLowerCase();
            const $box = $('#mlMgrRoles').empty();
            // A saved role no longer in the directory still shows, so it can be removed
            const names = allRoles.map(function (r) { return r.value; });
            Object.keys(mgrRoles).forEach(function (r) {
                if (names.indexOf(r) < 0) {
                    names.push(r);
                }
            });
            const shown = names.filter(function (r) { return !term || r.toLowerCase().indexOf(term) >= 0; }).sort();
            if (!shown.length) {
                $box.append($('<div class="text-muted small p-2"></div>').text('No roles found.'));
            }
            shown.forEach(function (role, i) {
                const id = 'mlMgrRole_' + i;
                $box.append($('<label class="list-group-item d-flex align-items-center"></label>').attr('for', id).append(
                    $('<input type="checkbox" class="form-check-input me-2" />').attr('id', id).prop('checked', !!mgrRoles[role]).on('change', function () {
                        if ($(this).is(':checked')) {
                            mgrRoles[role] = true;
                        } else {
                            delete mgrRoles[role];
                        }
                        mgrSummary();
                    }),
                    $('<span></span>').text(role)));
            });
        }

        function renderUserChips() {
            const $chips = $('#mlMgrUserChips').empty();
            Object.keys(mgrUsers).forEach(function (id) {
                $chips.append($('<span class="mig-chip"></span>').attr('title', id).append(
                    $('<span></span>').text(mgrUsers[id]),
                    $('<button type="button" class="btn-close"></button>').attr('aria-label', 'Remove ' + mgrUsers[id]).on('click', function () {
                        delete mgrUsers[id];
                        renderUserChips();
                        $('#mlMgrUsers input').filter(function () { return $(this).data('user') === id; }).prop('checked', false);
                    })));
            });
            mgrSummary();
        }

        function openManagers(l) {
            mgrList = l;
            mgrRoles = {};
            mgrUsers = {};
            $('#mlManagersModalLabel').text('Who keeps "' + l.name + '"');
            $('#mlMgrRoleSearch, #mlMgrUserSearch').val('');
            $('#mlMgrUsers').empty();
            $('#mlMgrError').addClass('d-none');
            $('#mlMgrRoles').html('<div class="text-muted small p-2">Loading…</div>');
            const roles = allRoles.length ? Promise.resolve() : call('GET', '../Workflows/Roles').then(function (res) { allRoles = res.data || []; });
            Promise.all([roles, call('GET', 'MasterListManagersJson', null, { id: l.listID })]).then(function (results) {
                const data = results[1].data;
                data.roles.forEach(function (r) { mgrRoles[r] = true; });
                data.users.forEach(function (u) { mgrUsers[u.userId] = u.displayName; });
                const levelNames = (l.levels || []).map(function (v) { return v.name; });
                $('#mlMgrByJurisdiction').prop('checked', data.byJurisdiction).prop('disabled', !data.canUseJurisdiction && !data.byJurisdiction);
                $('#mlMgrJurisdictionHelp').text(data.canUseJurisdiction
                    ? 'Each manager sees and keeps only the items mapped to them on Workflows → Jurisdictions → Officers, or under a place mapped to them'
                        + (levelNames.length ? ' (' + levelNames.join(', ') + ')' : '') + '. Someone mapped to the whole state keeps every item. Off: every manager keeps every item.'
                    : 'Not available: neither this list nor a level above it' + (levelNames.length ? ' (' + levelNames.join(', ') + ')' : '')
                        + ' is a jurisdiction level (Workflows → Jurisdictions). Every manager keeps every item.');
                renderRoles();
                renderUserChips();
            }).catch(function (m) { toast('error', m); });
            managersModal.show();
        }

        $('#mlMgrRoleSearch').off().on('input', debounce(renderRoles));
        $('#mlMgrUserSearch').off().on('input', debounce(function () {
            const term = $('#mlMgrUserSearch').val().trim();
            const $results = $('#mlMgrUsers');
            if (term.length < 2) {
                $results.empty();
                return;
            }
            call('GET', '../Workflows/Users', null, { term: term }).then(function (res) {
                $results.empty();
                const users = res.data || [];
                if (!users.length) {
                    $results.append($('<div class="text-muted small p-2"></div>').text('Nobody found.'));
                }
                users.forEach(function (user, i) {
                    const id = 'mlMgrUser_' + i;
                    $results.append($('<label class="list-group-item d-flex align-items-center"></label>').attr('for', id).append(
                        $('<input type="checkbox" class="form-check-input me-2" />').attr('id', id).data('user', user.userId)
                            .prop('checked', !!mgrUsers[user.userId]).on('change', function () {
                                if ($(this).is(':checked')) {
                                    mgrUsers[user.userId] = user.displayName;
                                } else {
                                    delete mgrUsers[user.userId];
                                }
                                renderUserChips();
                            }),
                        $('<span></span>').text(user.displayName),
                        user.email ? $('<span class="text-muted ms-2"></span>').text(user.email) : null));
                });
            }).catch(function (m) { toast('error', m); });
        }));

        $('#mlMgrSave').off().on('click', function () {
            const $button = $(this).prop('disabled', true);
            call('POST', 'SaveMasterListManagers', {
                listID: mgrList.listID,
                byJurisdiction: $('#mlMgrByJurisdiction').is(':checked'),
                roles: Object.keys(mgrRoles),
                userIds: Object.keys(mgrUsers)
            }).then(function (res) {
                managersModal.hide();
                toast('success', res.message || 'Saved.');
                return loadLists();
            }).catch(function (m) { $('#mlMgrError').removeClass('d-none').text(m); })
                .then(function () { $button.prop('disabled', false); });
        });

        call('GET', 'FixedMastersJson').then(function (res) { fixedMasters = res.data || []; })
            .catch(function () { fixedMasters = []; })
            .then(loadLists)
            .then(function () {
                if (!list && lists.length) {
                    select(lists[0]);
                }
            });
        grid.setList(null);
    }

    window.MasterLists = { init: init };
})(window, jQuery);
