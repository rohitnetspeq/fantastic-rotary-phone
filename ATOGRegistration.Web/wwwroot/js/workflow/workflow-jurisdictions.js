/* Jurisdictions page: levels, each a master list (Admin → Masters: District › Block › GPU, processing offices and
   locations, Division › Range › Beat, …) whose items are copied here automatically (read-only), and officers mapped
   to a value (covering everything under it) or to the whole state. */
(function (window, $) {
    'use strict';

    const Api = window.WorkflowApi;
    const PAGE_SIZE = 50;

    $(function () {
        if (!$('#wfJurPage').length) {
            return;
        }

        const levelModal = new bootstrap.Modal(document.getElementById('wfJurLevelModal'));
        const mapModal = new bootstrap.Modal(document.getElementById('wfJurMapModal'));

        let levels = [];
        let level = null;          // the level whose values are shown
        let valuePage = 1;
        let editingLevel = null;
        let officerPage = 1;
        let pickedValues = {};     // valueId → path
        let pickedUsers = {};      // userId → name

        function toast(type, message) {
            if (window.toastr) {
                window.toastr[type](message);
            } else {
                window.alert(message);
            }
        }

        function iconButton(icon, title, cssClass, onClick) {
            return $('<button type="button" class="btn btn-sm"></button>').addClass(cssClass || 'btn-light')
                .attr('title', title).attr('aria-label', title)
                .append($('<i class="fa"></i>').addClass(icon)).on('click', onClick);
        }

        function levelById(id) {
            return levels.filter(function (l) { return l.id === id; })[0] || null;
        }

        function debounce(fn) {
            let timer = null;
            return function () {
                window.clearTimeout(timer);
                timer = window.setTimeout(fn, 300);
            };
        }

        // ---------------------------------------------------------------- levels

        function loadLevels() {
            return Api.jurisdictionLevels().then(function (res) {
                levels = res.data || [];
                const $list = $('#wfJurLevels').empty();
                levels.forEach(function (l) {
                    const $item = $('<button type="button" class="list-group-item list-group-item-action d-flex align-items-center gap-2" role="option"></button>')
                        .toggleClass('active', !!level && level.id === l.id)
                        .attr('aria-selected', !!level && level.id === l.id)
                        .on('click', function () { selectLevel(l); });
                    const $text = $('<div class="flex-grow-1"></div>')
                        .append($('<div class="fw-medium"></div>').text(l.name).append(l.isActive ? '' : ' <span class="badge bg-secondary">Inactive</span>'))
                        .append($('<div class="small opacity-75"></div>').text(l.path + ' · ' + l.code));
                    const $badges = $('<div class="text-end small"></div>').append($('<div></div>').text(l.valueCount + ' value(s)'))
                        .append($('<span class="badge bg-info-subtle text-dark"></span>').text(l.masterName || l.masterCode).attr('title', 'Master list'));
                    $item.append($text, $badges, iconButton('fa-pen', 'Edit level', 'btn-light', function (e) { e.stopPropagation(); openLevel(l); }));
                    $list.append($item);
                });
                fillLevelSelects();
                if (!level && levels.length) {
                    selectLevel(levels[0]);
                } else if (level) {
                    level = levelById(level.id);
                }
            }).catch(function (m) { toast('error', m); });
        }

        function fillLevelSelects() {
            const $offLevel = $('#wfJurOffLevel');
            const selected = $offLevel.val();
            $offLevel.find('option:not(:first)').remove();
            const $mapLevel = $('#wfJurMapLevel').empty();
            levels.forEach(function (l) {
                $offLevel.append($('<option></option>').val(l.id).text(l.path));
                $mapLevel.append($('<option></option>').val(l.id).text(l.path));
            });
            $offLevel.val(selected || '');
        }

        function openLevel(l) {
            editingLevel = l || null;
            $('#wfJurLevelModalLabel').text(l ? 'Edit level' : 'Add level');
            $('#wfJurLevelName').val(l ? l.name : '');
            $('#wfJurLevelCode').val(l ? l.code : '').prop('readonly', !!l).data('typed', false);
            $('.wf-jur-level-new').toggleClass('d-none', !!l);
            $('.wf-jur-level-existing').toggleClass('d-none', !l).text(l ? 'Values from the master list "' + (l.masterName || l.masterCode) + '" · ' + l.path : '');
            if (!l) {
                const $master = $('#wfJurLevelMaster').empty().append($('<option value=""></option>').text('Loading…'));
                Api.jurisdictionMasters().then(function (res) {
                    $master.empty().append($('<option value=""></option>').text('Choose a master list'));
                    (res.data || []).filter(function (m) { return !m.isLevel; }).forEach(function (m) {
                        $master.append($('<option></option>').val(m.code).text(m.name + (m.parentName ? ' (under ' + m.parentName + ')' : ''))
                            .prop('disabled', !m.canAdd).data('master', m)
                            .attr('title', m.canAdd ? '' : 'Add ' + m.parentName + ' as a level first'));
                    });
                }).catch(function (m) { toast('error', m); });
            }
            $('#wfJurLevelOrder').val(l ? l.sortOrder : 0);
            $('#wfJurLevelActive').prop('checked', !l || l.isActive);
            $('#btnJurLevelDelete').toggleClass('d-none', !l || l.legacyLevel != null);
            $('#wfJurLevelError').addClass('d-none');
            levelModal.show();
        }

        $('#btnJurAddLevel').on('click', function () { openLevel(null); });
        $('#wfJurLevelMaster').on('change', function () {
            // A new level takes the master's name and code until they are typed
            const master = $(this).find('option:selected').data('master');
            if (!master) {
                return;
            }
            if (!$('#wfJurLevelName').val().trim()) {
                $('#wfJurLevelName').val(master.name);
            }
            if (!$('#wfJurLevelCode').data('typed')) {
                $('#wfJurLevelCode').val(master.code);
            }
        });
        $('#wfJurLevelCode').on('input', function () { $(this).data('typed', true); });

        $('#wfJurLevelForm').on('submit', function (e) {
            e.preventDefault();
            Api.saveJurisdictionLevel({
                id: editingLevel ? editingLevel.id : null,
                masterCode: editingLevel ? editingLevel.masterCode : $('#wfJurLevelMaster').val(),
                name: $('#wfJurLevelName').val().trim(),
                code: $('#wfJurLevelCode').val().trim(),
                sortOrder: parseInt($('#wfJurLevelOrder').val(), 10) || 0,
                isActive: $('#wfJurLevelActive').is(':checked')
            }).then(function (res) {
                levelModal.hide();
                $('#wfJurLevelCode').data('typed', false);
                toast('success', res.message || 'Saved.');
                level = res.data || level;
                return loadLevels().then(loadValues);
            }).catch(function (m) { $('#wfJurLevelError').removeClass('d-none').text(m); });
        });

        $('#btnJurLevelDelete').on('click', function () {
            if (!editingLevel) {
                return;
            }
            AppDialog.confirm({ title: 'Delete the level "' + editingLevel.name + '"', message: 'The level is deleted.', confirmText: 'Delete', variant: 'danger' }).then(function (ok) {
                if (!ok) {
                    return;
                }
                Api.deleteJurisdictionLevel(editingLevel.id).then(function () {
                    levelModal.hide();
                    if (level && level.id === editingLevel.id) {
                        level = null;
                    }
                    toast('success', 'Level deleted.');
                    return loadLevels();
                }).catch(function (m) { $('#wfJurLevelError').removeClass('d-none').text(m); });
            });
        });

        // ---------------------------------------------------------------- values

        function selectLevel(l) {
            level = l;
            valuePage = 1;
            $('#wfJurLevels .list-group-item').each(function (i) {
                $(this).toggleClass('active', levels[i] && levels[i].id === l.id).attr('aria-selected', levels[i] && levels[i].id === l.id);
            });
            $('#wfJurLevelTitle').text(l.name);
            $('#wfJurSyncNote').text('Values come from the master list "' + (l.masterName || l.masterCode)
                + '" (Admin → Masters): change them there; they are copied here every few hours, or now with "Sync values".');
            fillParentFilter().then(loadValues);
        }

        /** "Under" filter: the parent level's values (the first 500). */
        function fillParentFilter() {
            const $parent = $('#wfJurParent').empty();
            const parentLevel = level && level.parentLevelId ? levelById(level.parentLevelId) : null;
            if (!parentLevel) {
                $parent.addClass('d-none');
                return Promise.resolve();
            }
            $parent.removeClass('d-none').append($('<option value=""></option>').text('Under any ' + parentLevel.name));
            return Api.jurisdictionValues({ levelId: parentLevel.id, includeInactive: false, page: 1, pageSize: 500 }).then(function (res) {
                (res.data.items || []).forEach(function (v) {
                    $parent.append($('<option></option>').val(v.id).text((v.parentPath ? v.parentPath + ' › ' : '') + v.name));
                });
            }).catch(function (m) { toast('error', m); });
        }

        function loadValues() {
            if (!level) {
                return Promise.resolve();
            }
            return Api.jurisdictionValues({
                levelId: level.id,
                parentId: $('#wfJurParent').val() ? parseInt($('#wfJurParent').val(), 10) : null,
                search: $('#wfJurSearch').val().trim() || null,
                page: valuePage,
                pageSize: PAGE_SIZE
            }).then(function (res) {
                const data = res.data;
                const $body = $('#wfJurValueTable tbody').empty();
                $('#wfJurValueCount').text(data.total + ' value(s)');
                $('#wfJurPrev').prop('disabled', valuePage <= 1);
                $('#wfJurNext').prop('disabled', valuePage * PAGE_SIZE >= data.total);
                if (!data.items.length) {
                    $body.append($('<tr></tr>').append($('<td colspan="6" class="text-center text-muted py-4"></td>')
                        .text('No values yet: add items to the master list, then use "Sync values".')));
                }
                data.items.forEach(function (v) {
                    $body.append($('<tr></tr>').toggleClass('text-muted', !v.isActive).append(
                        $('<td></td>').text(v.name),
                        $('<td></td>').append(v.code ? $('<code></code>').text(v.code) : '—'),
                        $('<td class="small"></td>').text(v.parentPath || '—'),
                        $('<td></td>').append($('<a href="#" class="small"></a>').text(v.officerCount + ' officer(s)').on('click', function (e) {
                            e.preventDefault();
                            showOfficersOf(v);
                        })),
                        $('<td></td>').text(v.isActive ? 'Yes' : 'No')));
                });
            }).catch(function (m) { toast('error', m); });
        }

        $('#wfJurParent').on('change', function () { valuePage = 1; loadValues(); });
        $('#wfJurSearch').on('input', debounce(function () { valuePage = 1; loadValues(); }));
        $('#wfJurPrev').on('click', function () { valuePage = Math.max(1, valuePage - 1); loadValues(); });
        $('#wfJurNext').on('click', function () { valuePage += 1; loadValues(); });

        // ---------------------------------------------------------------- sync

        function sync(copyOfficers) {
            const $buttons = $('#btnJurSync, #btnJurCopyOfficers').prop('disabled', true);
            Api.syncJurisdictions(copyOfficers).then(function (res) {
                toast('success', res.message || 'Done.');
                (res.data.notes || []).slice(0, 5).forEach(function (note) { toast('warning', note); });
                return loadLevels().then(fillParentFilter).then(loadValues).then(loadOfficers);
            }).catch(function (m) { toast('error', m); })
                .then(function () { $buttons.prop('disabled', false); });
        }

        $('#btnJurSync').on('click', function () { sync(false); });
        $('#btnJurCopyOfficers').on('click', function () {
            AppDialog.confirm({
                title: 'Copy officer mappings',
                message: 'Copy the processing-location mappings and the workflow directory\'s officer zones? Existing mappings are kept.',
                confirmText: 'Copy'
            }).then(function (ok) {
                if (ok) {
                    sync(true);
                }
            });
        });

        // ---------------------------------------------------------------- officers

        const CHIP_LIMIT = 6;      // places shown per level before "+n more"

        function offView() {
            return $('input[name="wfJurOffView"]:checked').val() || 'officer';
        }

        function offQuery() {
            return {
                levelId: $('#wfJurOffLevel').val() ? parseInt($('#wfJurOffLevel').val(), 10) : null,
                search: $('#wfJurOffSearch').val().trim() || null,
                valueId: $('#wfJurOffTable').data('valueId') || null,
                byPlace: offView() === 'place',
                page: officerPage,
                pageSize: offView() === 'place' ? PAGE_SIZE : 20
            };
        }

        function setOffPaging(total, size, noun) {
            const first = total === 0 ? 0 : (officerPage - 1) * size + 1;
            const valueLabel = $('#wfJurOffTable').data('valueLabel');
            $('#wfJurOffCount').text(total + ' ' + noun + (valueLabel ? ' at ' + valueLabel : ''));
            $('#wfJurOffClearValue').toggleClass('d-none', !valueLabel);
            $('#wfJurOffPageInfo').text(total ? first + '–' + Math.min(total, officerPage * size) + ' of ' + total : '');
            $('#wfJurOffPrev').prop('disabled', officerPage <= 1);
            $('#wfJurOffNext').prop('disabled', officerPage * size >= total);
        }

        function unmap(mappingId, who, where) {
            AppDialog.confirm({ title: 'Remove officer', message: 'Remove ' + who + ' from ' + where + '?', confirmText: 'Remove', variant: 'danger' }).then(function (ok) {
                if (!ok) {
                    return;
                }
                Api.unmapJurisdictionOfficer(mappingId)
                    .then(function () { toast('success', 'Removed.'); return loadOfficers().then(loadValues); })
                    .catch(function (msg) { toast('error', msg); });
            });
        }

        function chip(text, title, onRemove) {
            const $chip = $('<span class="wf-jur-chip"></span>').attr('title', title || text).append($('<span></span>').text(text));
            if (onRemove) {
                $chip.append($('<button type="button" class="btn-close"></button>').attr('aria-label', 'Remove ' + text).on('click', onRemove));
            }
            return $chip;
        }

        /** The last part of a path ("East › Gangtok" → "Gangtok"); the full path is the chip's tooltip. */
        function leaf(path) {
            const parts = (path || '').split(' › ');
            return parts[parts.length - 1];
        }

        /** One officer: their places as chips per level ("All (6)" when they cover every active value of a level). */
        function officerRow(o) {
            const $places = $('<td></td>');
            if (o.wholeState) {
                const $row = $('<div class="wf-jur-level-row"></div>').append(
                    $('<span class="wf-jur-chip wf-jur-chip-all"></span>').text('Whole state').attr('title', 'Every level and value'));
                if (o.levels.length) {
                    $row.append($('<span class="small text-muted ms-2"></span>').text('(plus the places below)'));
                }
                $places.append($row);
            }
            o.levels.forEach(function (l) {
                const $row = $('<div class="wf-jur-level-row wf-jur-chips align-items-center"></div>')
                    .append($('<span class="wf-jur-level-name"></span>').text(l.levelName));
                if (l.coversAll) {
                    $row.append($('<span class="wf-jur-chip wf-jur-chip-all"></span>').text('All (' + l.mappings.length + ')')
                        .attr('title', 'Every active ' + l.levelName + ': ' + l.mappings.map(function (m) { return leaf(m.valuePath); }).join(', ')));
                } else {
                    const hidden = [];
                    l.mappings.forEach(function (m, i) {
                        const $c = chip(leaf(m.valuePath), m.valuePath, function () { unmap(m.mappingId, o.displayName, m.valuePath); });
                        if (i >= CHIP_LIMIT) {
                            $c.addClass('d-none');
                            hidden.push($c);
                        }
                        $row.append($c);
                    });
                    if (hidden.length) {
                        $row.append($('<button type="button" class="wf-jur-chip wf-jur-chip-more"></button>').text('+' + hidden.length + ' more')
                            .on('click', function () { hidden.forEach(function ($c) { $c.removeClass('d-none'); }); $(this).remove(); }));
                    }
                }
                $places.append($row);
            });
            return $('<tr></tr>').append(
                $('<td class="wf-jur-officer"></td>').append($('<div class="fw-medium"></div>').text(o.displayName),
                    $('<div class="small text-muted"></div>').text(o.email || '')),
                $places,
                $('<td class="text-end text-nowrap"></td>').append(
                    $('<button type="button" class="btn btn-sm btn-outline-secondary"></button>').append('<i class="fa fa-pen me-1"></i>Edit')
                        .attr('aria-label', 'Edit places of ' + o.displayName)
                        .on('click', function () { openMap({ userId: o.userId, displayName: o.displayName }); })));
        }

        function loadOfficers() {
            const query = offQuery();
            const $head = $('#wfJurOffTable thead').empty();
            if (query.byPlace) {
                $head.append('<tr><th>Place (and everything under it)</th><th>Level</th><th>Officer</th><th class="text-end"><span class="visually-hidden">Actions</span></th></tr>');
                return Api.jurisdictionOfficers(query).then(function (res) {
                    const data = res.data;
                    const $body = $('#wfJurOffTable tbody').empty();
                    setOffPaging(data.total, query.pageSize, 'mapping(s)');
                    if (!data.items.length) {
                        $body.append('<tr><td colspan="4" class="text-center text-muted py-4">No officers mapped.</td></tr>');
                    }
                    data.items.forEach(function (m) {
                        $body.append($('<tr></tr>').append(
                            $('<td></td>').text(m.valuePath),
                            $('<td class="small"></td>').text(m.levelName),
                            $('<td></td>').append($('<a href="#"></a>').text(m.displayName).attr('title', 'Edit places of ' + m.displayName).on('click', function (e) {
                                e.preventDefault();
                                openMap({ userId: m.userId, displayName: m.displayName });
                            })),
                            $('<td class="text-end"></td>').append(iconButton('fa-xmark', 'Remove', 'btn-outline-danger', function () {
                                unmap(m.mappingId, m.displayName, m.valuePath);
                            }))));
                    });
                }).catch(function (m) { toast('error', m); });
            }

            $head.append('<tr><th>Officer</th><th>Jurisdiction (each place covers everything under it)</th><th class="text-end"><span class="visually-hidden">Actions</span></th></tr>');
            return Api.jurisdictionOfficersGrouped(query).then(function (res) {
                const data = res.data;
                const $body = $('#wfJurOffTable tbody').empty();
                setOffPaging(data.total, query.pageSize, 'officer(s)');
                if (!data.items.length) {
                    $body.append('<tr><td colspan="3" class="text-center text-muted py-4">No officers mapped.</td></tr>');
                }
                data.items.forEach(function (o) { $body.append(officerRow(o)); });
            }).catch(function (m) { toast('error', m); });
        }

        function clearValueFilter() {
            $('#wfJurOffTable').removeData('valueId').removeData('valueLabel');
        }

        /** The Officers tab for one value (from the "n officer(s)" link): by place, that value only. */
        function showOfficersOf(v) {
            $('#wfJurOffTable').data('valueId', v.id).data('valueLabel', v.name);
            $('#wfJurOffLevel').val('');
            $('#wfJurOffSearch').val('');
            $('#wfJurOffViewPlace').prop('checked', true);
            officerPage = 1;
            bootstrap.Tab.getOrCreateInstance(document.getElementById('wfJurOfficersTab')).show();
            loadOfficers();
        }

        $('#wfJurOfficersTab').on('shown.bs.tab', function () { loadOfficers(); });
        $('input[name="wfJurOffView"]').on('change', function () { officerPage = 1; loadOfficers(); });
        $('#wfJurOffClearValue').on('click', function () { clearValueFilter(); officerPage = 1; loadOfficers(); });
        $('#wfJurOffLevel').on('change', function () { clearValueFilter(); officerPage = 1; loadOfficers(); });
        $('#wfJurOffSearch').on('input', debounce(function () { clearValueFilter(); officerPage = 1; loadOfficers(); }));
        $('#wfJurOffPrev').on('click', function () { officerPage = Math.max(1, officerPage - 1); loadOfficers(); });
        $('#wfJurOffNext').on('click', function () { officerPage += 1; loadOfficers(); });

        // ---------------------------------------------------------------- map dialog
        // One officer: their places are ticked and saving replaces them. Several officers: the ticked places are added
        // to each of them and their other places stay.

        let mapMode = 'none';      // none | set (one officer) | add (several)
        let mapUser = null;        // the officer whose places are loaded (set mode)
        let mapLoadToken = 0;

        function firstPickedName() {
            const ids = Object.keys(pickedUsers);
            return ids.length ? pickedUsers[ids[0]] : '';
        }

        function renderMapChips() {
            const $users = $('#wfJurMapUserChips').empty();
            Object.keys(pickedUsers).forEach(function (id) {
                $users.append(chip(pickedUsers[id], id, function () {
                    delete pickedUsers[id];
                    $('#wfJurMapUsers input[type="checkbox"]').filter(function () { return $(this).data('user') === id; }).prop('checked', false);
                    usersChanged();
                }));
            });

            const $values = $('#wfJurMapValueChips').empty();
            if ($('#wfJurMapState').is(':checked')) {
                $values.append($('<span class="wf-jur-chip wf-jur-chip-all"></span>').text('Whole state'));
            } else {
                const ids = Object.keys(pickedValues).sort(function (a, b) { return pickedValues[a].localeCompare(pickedValues[b]); });
                ids.forEach(function (id) {
                    $values.append(chip(pickedValues[id], pickedValues[id], function () {
                        delete pickedValues[id];
                        $('#wfJurMapValue_' + id).prop('checked', false);
                        updatePicked();
                    }));
                });
                if (!ids.length) {
                    $values.append($('<span class="small text-muted"></span>').text('None yet: tick places in the list above.'));
                }
            }
            $('#wfJurMapSelectedTitle').text(mapMode === 'set' ? 'Places of ' + firstPickedName() : 'Places to add');
        }

        function syncSelectAll() {
            const $boxes = $('#wfJurMapValues input[type="checkbox"]');
            const ticked = $boxes.filter(':checked').length;
            $('#wfJurMapAll').prop('checked', $boxes.length > 0 && ticked === $boxes.length)
                .prop('indeterminate', ticked > 0 && ticked < $boxes.length).prop('disabled', $boxes.length === 0);
        }

        function updatePicked() {
            const values = Object.keys(pickedValues).length;
            const users = Object.keys(pickedUsers).length;
            const state = $('#wfJurMapState').is(':checked');
            const places = state ? 'the whole state' : values + ' place(s)';
            $('#wfJurMapPicked').text(mapMode === 'set' ? firstPickedName() + ' → ' + places : users + ' officer(s) → ' + places);
            // One officer may be saved with nothing ticked (removes all their places)
            $('#btnJurMapSave').prop('disabled', users === 0 || (mapMode === 'add' && !state && values === 0))
                .text(mapMode === 'add' ? 'Add to ' + users + ' officers' : 'Save');
            $('.wf-jur-map-places').toggleClass('d-none', state);
            renderMapChips();
            syncSelectAll();
        }

        function clearPickedValues() {
            pickedValues = {};
            $('#wfJurMapState').prop('checked', false);
            $('#wfJurMapValues input[type="checkbox"]').prop('checked', false);
        }

        /** Switches between one officer (load and replace their places) and several (add places to each). */
        function usersChanged() {
            const ids = Object.keys(pickedUsers);
            const mode = ids.length === 0 ? 'none' : ids.length === 1 ? 'set' : 'add';
            if (mode === 'set' && mapUser !== ids[0]) {
                mapUser = ids[0];
                loadOfficerPlaces(ids[0]);
            } else if (mode !== 'set') {
                if (mapMode === 'set' || mode === 'none') {
                    clearPickedValues();   // the single officer's places were ticked: start the shared list empty
                }
                mapUser = null;
                mapLoadToken++;
            }
            mapMode = mode;
            $('#wfJurMapModeNote').toggleClass('d-none', mode === 'none')
                .toggleClass('alert-info', mode === 'set').toggleClass('alert-warning', mode === 'add')
                .text(mode === 'set' ? 'Their current places are ticked. Tick or untick, then Save: places you untick are removed.'
                    : mode === 'add' ? 'Several officers: the places you tick are added to each of them and their other places stay. To remove a place, edit one officer at a time.'
                        : '');
            updatePicked();
        }

        function loadOfficerPlaces(userId) {
            const token = ++mapLoadToken;
            clearPickedValues();
            $('#btnJurMapSave').prop('disabled', true);
            return Api.jurisdictionOfficersGrouped({ userId: userId, page: 1, pageSize: 1 }).then(function (res) {
                if (token !== mapLoadToken) {
                    return;
                }
                const officer = (res.data.items || [])[0];
                if (officer) {
                    $('#wfJurMapState').prop('checked', !!officer.wholeState);
                    officer.levels.forEach(function (l) {
                        l.mappings.forEach(function (m) { pickedValues[m.valueId] = m.valuePath; });
                    });
                }
                $('#wfJurMapValues input[type="checkbox"]').each(function () {
                    $(this).prop('checked', !!pickedValues[$(this).data('value')]);
                });
                updatePicked();
            }).catch(function (m) { toast('error', m); });
        }

        function loadMapValues() {
            const levelId = parseInt($('#wfJurMapLevel').val(), 10);
            if (!levelId) {
                return;
            }
            Api.jurisdictionValues({ levelId: levelId, search: $('#wfJurMapValueSearch').val().trim() || null, includeInactive: false, page: 1, pageSize: 200 }).then(function (res) {
                const $list = $('#wfJurMapValues').empty();
                const items = res.data.items || [];
                items.forEach(function (v) {
                    const path = (v.parentPath ? v.parentPath + ' › ' : '') + v.name;
                    const id = 'wfJurMapValue_' + v.id;
                    $list.append($('<label class="list-group-item d-flex align-items-center"></label>').attr('for', id).append(
                        $('<input type="checkbox" class="form-check-input me-2" />').attr('id', id).data('value', v.id).data('path', path)
                            .prop('checked', !!pickedValues[v.id]).on('change', function () {
                                if ($(this).is(':checked')) {
                                    pickedValues[v.id] = path;
                                } else {
                                    delete pickedValues[v.id];
                                }
                                updatePicked();
                            }),
                        $('<span class="flex-grow-1"></span>').text(v.name),
                        v.parentPath ? $('<span class="text-muted small ms-2"></span>').text(v.parentPath) : null));
                });
                $('#wfJurMapShown').text(res.data.total > items.length ? items.length + ' of ' + res.data.total + ' shown: search to narrow' : items.length + ' place(s)');
                if (!items.length) {
                    $list.append($('<div class="text-muted small p-2"></div>').text('No places found.'));
                }
                syncSelectAll();
            }).catch(function (m) { toast('error', m); });
        }

        /** Opens the dialog, for one officer (their places ticked) or empty. */
        function openMap(officer) {
            pickedValues = {};
            pickedUsers = {};
            mapMode = 'none';
            mapUser = null;
            $('#wfJurMapState').prop('checked', false);
            $('#wfJurMapValueSearch, #wfJurMapUserSearch').val('');
            $('#wfJurMapUsers').empty();
            $('#wfJurMapModalLabel').text(officer ? 'Places of ' + officer.displayName : 'Map officers');
            if (level) {
                $('#wfJurMapLevel').val(String(level.id));
            }
            if (officer) {
                pickedUsers[officer.userId] = officer.displayName;
            }
            usersChanged();
            loadMapValues();
            mapModal.show();
        }

        $('#btnJurMap').on('click', function () { openMap(null); });
        $('#wfJurMapLevel').on('change', loadMapValues);
        $('#wfJurMapValueSearch').on('input', debounce(loadMapValues));
        $('#wfJurMapState').on('change', updatePicked);
        $('#wfJurMapAll').on('change', function () {
            const on = $(this).is(':checked');
            $('#wfJurMapValues input[type="checkbox"]').each(function () {
                const id = $(this).data('value');
                $(this).prop('checked', on);
                if (on) {
                    pickedValues[id] = $(this).data('path');
                } else {
                    delete pickedValues[id];
                }
            });
            updatePicked();
        });

        $('#wfJurMapUserSearch').on('input', debounce(function () {
            const term = $('#wfJurMapUserSearch').val().trim();
            const $results = $('#wfJurMapUsers');
            if (term.length < 2) {
                $results.empty();
                return;
            }
            Api.users(term).then(function (response) {
                $results.empty();
                const users = response.data || [];
                if (!users.length) {
                    $results.append($('<div class="text-muted small p-2"></div>').text('Nobody found.'));
                }
                users.forEach(function (user) {
                    const id = 'wfJurMapUser_' + user.userId.replace(/[^A-Za-z0-9_-]/g, '_');
                    $results.append($('<label class="list-group-item d-flex align-items-center"></label>').attr('for', id).append(
                        $('<input type="checkbox" class="form-check-input me-2" />').attr('id', id).data('user', user.userId)
                            .prop('checked', !!pickedUsers[user.userId]).on('change', function () {
                                if ($(this).is(':checked')) {
                                    pickedUsers[user.userId] = user.displayName;
                                } else {
                                    delete pickedUsers[user.userId];
                                }
                                usersChanged();
                            }),
                        $('<span></span>').text(user.displayName),
                        user.email ? $('<span class="text-muted ms-2"></span>').text(user.email) : null));
                });
            }).catch(function (m) { toast('error', m); });
        }));

        $('#btnJurMapSave').on('click', function () {
            const state = $('#wfJurMapState').is(':checked');
            const valueIds = state ? [] : Object.keys(pickedValues).map(Number);
            const userId = Object.keys(pickedUsers)[0];
            const $button = $(this);
            const confirmed = !(mapMode === 'set' && !state && valueIds.length === 0) ? Promise.resolve(true)
                : AppDialog.confirm({ title: 'Remove every place', message: 'Remove every place of ' + pickedUsers[userId] + '?', confirmText: 'Remove', variant: 'danger' });
            confirmed.then(function (ok) {
                if (!ok) {
                    return;
                }
                const request = mapMode === 'set'
                    ? Api.setJurisdictionOfficer({ userId: userId, valueIds: valueIds, wholeState: state })
                    : Api.mapJurisdictionOfficers({ valueIds: valueIds, userIds: Object.keys(pickedUsers) });
                $button.prop('disabled', true);
                request.then(function (res) {
                    mapModal.hide();
                    toast('success', res.message || 'Saved.');
                    return loadOfficers().then(loadValues);
                }).catch(function (m) { toast('error', m); })
                    .then(function () { $button.prop('disabled', false); });
            });
        });

        loadLevels();

        // Opened from Officials → "Jurisdictions" (?officer=<user id>): that officer's mappings
        const officer = new URLSearchParams(window.location.search).get('officer');
        if (officer) {
            $('#wfJurOffSearch').val(officer);
            bootstrap.Tab.getOrCreateInstance(document.getElementById('wfJurOfficersTab')).show();
        }
    });
})(window, jQuery);
