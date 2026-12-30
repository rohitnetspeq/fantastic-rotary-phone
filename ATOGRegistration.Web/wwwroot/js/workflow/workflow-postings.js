/* Jurisdictions → Postings: which department / section and designation each user holds. The departments / sections and
   designations are master lists (read-only copies here); postings are kept by the workflow for every directory (the
   sign-on server supplies only users and roles). Steps can be assigned by them on top of role and jurisdiction, and
   conditions can read the applicant's posting. */
(function (window, $) {
    'use strict';

    const Api = window.WorkflowApi;
    const PAGE_SIZE = 20;

    $(function () {
        const $page = $('#wfOrgPostings');
        if (!$page.length) {
            return;
        }

        const postingModal = new bootstrap.Modal(document.getElementById('wfOrgPostingModal'));

        let units = [];
        let designations = [];
        let pageNumber = 1;
        let editing = null; // { userId, displayName, postings }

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

        /** Unit options, indented under their parents. */
        function unitOptions($select, selected, emptyText) {
            $select.empty().append($('<option value=""></option>').text(emptyText));
            units.forEach(function (u) {
                $select.append($('<option></option>').val(u.id)
                    .text('  '.repeat(u.depth) + u.name + (u.kind ? ' (' + u.kind + ')' : '') + (u.isActive ? '' : ' — inactive')));
            });
            $select.val(selected ? String(selected) : '');
        }

        function designationOptions($select, selected, emptyText) {
            $select.empty().append($('<option value=""></option>').text(emptyText));
            designations.forEach(function (d) {
                $select.append($('<option></option>').val(d.id).text(d.name + (d.isActive ? '' : ' — inactive')));
            });
            $select.val(selected ? String(selected) : '');
        }

        function number(value) {
            return value === '' || value === null || value === undefined ? null : Number(value);
        }

        // ============================================================== lists (from the masters)

        let listsLoaded = null;

        /** Copies the master lists first (so items just added in Masters appear), then reads them. */
        function loadMasters(sync) {
            const synced = sync ? Api.syncOrganisation().then(showSource).catch(function (message) { toast('error', message); }) : Promise.resolve();
            return synced.then(function () {
                return Promise.all([Api.allOrgUnits(), Api.allDesignations()]);
            }).then(function (res) {
                units = res[0].data || [];
                designations = res[1].data || [];
                filterOptions();
            }).catch(function (message) { toast('error', message); });
        }

        function showSource(res) {
            const result = (res && res.data) || {};
            const unitLists = (result.unitLists || []).join(' › ');
            $('#wfOrgSource').empty()
                .append(document.createTextNode('Departments / sections come from the master lists '
                    + (unitLists || '(none yet)') + ', designations from ' + (result.designationList || '(none yet)') + ' — kept in '))
                .append($('<a></a>').attr('href', '/Admin/Masters').text('Masters → Master lists'))
                .append(document.createTextNode('. A designation\'s seniority is its "level" attribute, e.g. {"level": 8}.'));
            const notes = result.notes || [];
            $('#wfOrgSetupHint').toggleClass('d-none', !notes.length).text(notes.join(' '));
        }

        // ============================================================== users (quick mapping)

        const selected = {}; // userId -> true, kept across pages
        let rows = [];       // users on the current page

        function filterOptions() {
            const $unit = $('#wfOrgUnitFilter');
            const unitValue = $unit.val();
            unitOptions($unit, null, 'All users');
            $unit.find('option').first().after($('<option value="none"></option>').text('Not mapped yet'));
            $unit.val(unitValue || '');
            const $designation = $('#wfOrgDesignationFilter');
            const designationValue = $designation.val();
            designationOptions($designation, null, 'Any designation');
            $designation.val(designationValue || '');

            const $bulkUnit = $('#wfOrgBulkUnit');
            unitOptions($bulkUnit, null, 'Department: keep as is');
            $bulkUnit.find('option').first().after($('<option value="none"></option>').text('Department: clear'));
            const $bulkDesignation = $('#wfOrgBulkDesignation');
            designationOptions($bulkDesignation, null, 'Designation: keep as is');
            $bulkDesignation.find('option').first().after($('<option value="none"></option>').text('Designation: clear'));

        }

        function primaryOf(user) {
            return user.postings.filter(function (p) { return p.isPrimary; })[0] || user.postings[0] || null;
        }

        function loadPostings() {
            const unitFilter = $('#wfOrgUnitFilter').val();
            const query = {
                search: $.trim($('#wfOrgSearch').val()) || undefined,
                orgUnitId: unitFilter && unitFilter !== 'none' ? unitFilter : undefined,
                unmapped: unitFilter === 'none',
                designationId: $('#wfOrgDesignationFilter').val() || undefined,
                pageNumber: pageNumber,
                pageSize: PAGE_SIZE
            };
            Api.orgUsers(query).then(function (res) {
                const page = res.data || { items: [], totalCount: 0 };
                rows = page.items;
                const $rows = $('#wfOrgPostingRows').empty();
                if (!rows.length) {
                    $rows.append($('<tr><td colspan="5" class="wf-empty p-3"></td></tr>').find('td')
                        .text(query.unmapped ? 'Everyone is mapped.' : 'No user matches.').end());
                }
                rows.forEach(function (user) { $rows.append(userRow(user)); });
                const from = page.totalCount ? (pageNumber - 1) * PAGE_SIZE + 1 : 0;
                $('#wfOrgPostingCount').text(page.totalCount ? from + '–' + (from + rows.length - 1) + ' of ' + page.totalCount + ' users' : '');
                $('#wfOrgPrev').prop('disabled', pageNumber <= 1);
                $('#wfOrgNext').prop('disabled', pageNumber * PAGE_SIZE >= page.totalCount);
                updateBulk();
            }).catch(function (message) { toast('error', message); });
        }

        /** One user: tick box, name, and the primary posting's department and designation, saved on change. */
        function userRow(user) {
            const primary = primaryOf(user);
            const $tr = $('<tr></tr>').attr('data-user-id', user.userId);
            const $check = $('<input type="checkbox" class="form-check-input" />')
                .attr('aria-label', 'Select ' + user.displayName).prop('checked', !!selected[user.userId])
                .on('change', function () {
                    if (this.checked) { selected[user.userId] = true; } else { delete selected[user.userId]; }
                    updateBulk();
                });

            const $unit = $('<select class="form-select form-select-sm"></select>').attr('aria-label', 'Department / section of ' + user.displayName);
            unitOptions($unit, primary && primary.orgUnitId, '— none —');
            const $designation = $('<select class="form-select form-select-sm"></select>').attr('aria-label', 'Designation of ' + user.displayName);
            designationOptions($designation, primary && primary.designationId, '— none —');
            const $state = $('<span class="wf-org-state small"></span>');

            const save = function (change) {
                $state.removeClass('text-danger text-success').addClass('text-muted').html('<i class="fa fa-spinner fa-spin"></i>');
                Api.setPrimaryPostings($.extend({ userIds: [user.userId] }, change)).then(function () {
                    $state.removeClass('text-muted').addClass('text-success').html('<i class="fa fa-check"></i>').attr('title', 'Saved');
                    setTimeout(function () { $state.empty(); }, 1500);
                    refreshUser(user.userId);
                }).catch(function (message) {
                    $state.removeClass('text-muted').addClass('text-danger').html('<i class="fa fa-triangle-exclamation"></i>').attr('title', message);
                    toast('error', message);
                });
            };
            $unit.on('change', function () { save({ changeUnit: true, orgUnitId: number($unit.val()) }); });
            $designation.on('change', function () { save({ changeDesignation: true, designationId: number($designation.val()) }); });

            const extra = user.postings.length - 1;
            const $more = $('<td class="text-end text-nowrap"></td>').append($state);
            $more.append($('<button type="button" class="btn btn-sm btn-link"></button>')
                .text(extra > 0 ? '+' + extra + ' more' : 'More…')
                .attr('title', 'Several postings (holds charge of more than one section)')
                .on('click', function () { openPostings(user.userId, user.displayName, user.email, user.postings); }));

            return $tr.append(
                $('<td class="wf-org-check"></td>').append($check),
                $('<td></td>').append($('<div class="fw-semibold"></div>').text(user.displayName))
                    .append($('<div class="small text-muted"></div>').text(user.email || user.userId)),
                $('<td></td>').append($unit),
                $('<td></td>').append($designation),
                $more);
        }

        /** Re-reads one user's postings after a change (keeps the "+N more" count right) without reloading the page. */
        function refreshUser(userId) {
            Api.userPostings(userId).then(function (res) {
                const user = rows.filter(function (u) { return u.userId === userId; })[0];
                if (!user) {
                    return;
                }
                user.postings = res.data || [];
                const $old = $('#wfOrgPostingRows tr').filter(function () { return $(this).attr('data-user-id') === userId; });
                const $state = $old.find('.wf-org-state').detach();
                const $new = userRow(user);
                $new.find('.wf-org-state').replaceWith($state);
                $old.replaceWith($new);
            });
        }

        function selectedIds() {
            return Object.keys(selected);
        }

        function updateBulk() {
            const count = selectedIds().length;
            $('#wfOrgBulk').toggleClass('d-none', count === 0);
            $('#wfOrgBulkCount').text(count + (count === 1 ? ' user selected' : ' users selected'));
            const onPage = rows.length && rows.every(function (u) { return selected[u.userId]; });
            $('#wfOrgCheckAll').prop('checked', !!onPage).prop('indeterminate', !onPage && rows.some(function (u) { return selected[u.userId]; }));
        }

        $('#wfOrgCheckAll').on('change', function () {
            const on = this.checked;
            rows.forEach(function (u) { if (on) { selected[u.userId] = true; } else { delete selected[u.userId]; } });
            $('#wfOrgPostingRows input[type="checkbox"]').prop('checked', on);
            updateBulk();
        });

        $('#btnOrgBulkClear').on('click', function () {
            Object.keys(selected).forEach(function (id) { delete selected[id]; });
            $('#wfOrgPostingRows input[type="checkbox"]').prop('checked', false);
            updateBulk();
        });

        $('#btnOrgBulkApply').on('click', function () {
            const unit = $('#wfOrgBulkUnit').val();
            const designation = $('#wfOrgBulkDesignation').val();
            if (!unit && !designation) {
                toast('warning', 'Choose a department / section or a designation to set.');
                return;
            }
            const ids = selectedIds();
            const $button = $(this).prop('disabled', true);
            Api.setPrimaryPostings({
                userIds: ids,
                changeUnit: !!unit,
                orgUnitId: unit && unit !== 'none' ? Number(unit) : null,
                changeDesignation: !!designation,
                designationId: designation && designation !== 'none' ? Number(designation) : null
            }).then(function (res) {
                toast('success', res.message || 'Mapped.');
                $('#btnOrgBulkClear').trigger('click');
                $('#wfOrgBulkUnit, #wfOrgBulkDesignation').val('');
                loadPostings();
            }).catch(function (message) { toast('error', message); })
                .finally(function () { $button.prop('disabled', false); });
        });

        // ---- several postings for one user (rare): the dialog
        function openPostings(userId, displayName, email, postings) {
            editing = { userId: userId, postings: (postings || []).map(function (p) { return $.extend({}, p); }) };
            if (!editing.postings.length) {
                editing.postings.push({ orgUnitId: null, designationId: null, isPrimary: true });
            }
            $('#wfOrgPostingModalLabel').text('Postings of ' + displayName);
            $('#wfOrgPostingMeta').text(email || userId);
            renderPostingRows();
            postingModal.show();
        }

        function renderPostingRows() {
            const $list = $('#wfOrgPostingList').empty();
            editing.postings.forEach(function (p, index) {
                const $unit = $('<select class="form-select form-select-sm"></select>').attr('aria-label', 'Department / section');
                unitOptions($unit, p.orgUnitId, 'No department / section');
                $unit.on('change', function () { p.orgUnitId = number($unit.val()); });
                const $designation = $('<select class="form-select form-select-sm"></select>').attr('aria-label', 'Designation');
                designationOptions($designation, p.designationId, 'No designation');
                $designation.on('change', function () { p.designationId = number($designation.val()); });

                const radioId = 'wfOrgPrimary' + index;
                const $primary = $('<div class="form-check mb-0 text-nowrap"></div>')
                    .append($('<input type="radio" class="form-check-input" name="wfOrgPrimary" />').attr('id', radioId).prop('checked', !!p.isPrimary)
                        .on('change', function () { editing.postings.forEach(function (x, i) { x.isPrimary = i === index; }); }))
                    .append($('<label class="form-check-label small"></label>').attr('for', radioId).text('Primary'));
                const $remove = iconButton('fa-xmark', 'Remove posting', 'btn-light', function () {
                    editing.postings.splice(index, 1);
                    if (editing.postings.length && !editing.postings.some(function (x) { return x.isPrimary; })) {
                        editing.postings[0].isPrimary = true;
                    }
                    renderPostingRows();
                });
                $('<div class="wf-posting-row"></div>').append($unit, $designation, $primary, $remove).appendTo($list);
            });
            if (!editing.postings.length) {
                $list.append($('<div class="wf-empty"></div>').text('No postings: saving removes them all.'));
            }
        }

        $('#btnOrgAddPosting').on('click', function () {
            editing.postings.push({ orgUnitId: null, designationId: null, isPrimary: !editing.postings.length });
            renderPostingRows();
        });

        $('#btnOrgSavePostings').on('click', function () {
            const postings = editing.postings.filter(function (p) { return p.orgUnitId || p.designationId; });
            Api.saveUserPostings(editing.userId, postings).then(function (res) {
                postingModal.hide();
                toast('success', res.message || 'Saved.');
                refreshUser(editing.userId);
            }).catch(function (message) { toast('error', message); });
        });

        let searchTimer = null;
        $('#wfOrgSearch').on('input', function () {
            clearTimeout(searchTimer);
            searchTimer = setTimeout(function () { pageNumber = 1; loadPostings(); }, 300);
        });
        $('#wfOrgUnitFilter, #wfOrgDesignationFilter').on('change', function () { pageNumber = 1; loadPostings(); });
        $('#wfOrgPrev').on('click', function () { pageNumber = Math.max(1, pageNumber - 1); loadPostings(); });
        $('#wfOrgNext').on('click', function () { pageNumber += 1; loadPostings(); });

        // Loaded when the tab is first shown: the lists are copied from the masters then
        $('#wfOrgPostingsTab').on('shown.bs.tab', function () {
            if (!listsLoaded) {
                listsLoaded = loadMasters(true).then(loadPostings);
            }
        });
        if (window.location.hash === '#postings') {
            bootstrap.Tab.getOrCreateInstance(document.getElementById('wfOrgPostingsTab')).show();
        }
    });
})(window, jQuery);
