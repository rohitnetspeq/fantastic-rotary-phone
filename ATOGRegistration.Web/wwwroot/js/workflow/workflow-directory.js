/* Users & roles page: browse the workflow's directory, manage roles and users kept by the workflow, and sync from the
   sign-on server. What can change depends on the host's directory (DirectoryInfo). Where a user works (jurisdiction
   and posting) is only shown here; it is mapped on Jurisdictions. */
(function (window, $) {
    'use strict';

    const Api = window.WorkflowApi;

    const SOURCE_SSO = 2;
    const PAGE_SIZE = 20;

    $(function () {
        const $page = $('#wfDirectoryPage');
        if (!$page.length) {
            return;
        }

        const userModal = new bootstrap.Modal(document.getElementById('wfDirUserModal'));
        const editUserModal = new bootstrap.Modal(document.getElementById('wfDirEditUserModal'));
        const roleModal = new bootstrap.Modal(document.getElementById('wfDirRoleModal'));

        let info = null;
        let roles = [];
        let pageNumber = 1;
        let current = null; // user open in the details dialog

        function toast(type, message) {
            if (window.toastr) {
                window.toastr[type](message);
            } else {
                window.alert(message);
            }
        }

        function formatDate(value) {
            return value ? new Date(value).toLocaleString() : '';
        }

        function roleChip(role) {
            const fromSso = role.source === SOURCE_SSO;
            return $('<span class="badge rounded-pill me-1 mb-1"></span>')
                .addClass(fromSso ? 'bg-primary-subtle text-primary-emphasis' : 'bg-secondary-subtle text-secondary-emphasis')
                .attr('title', fromSso ? 'From the sign-on server' : 'Assigned here')
                .text(role.name)
                .prepend(fromSso ? $('<i class="fa fa-cloud me-1"></i>') : null);
        }

        // ------------------------------------------------------------------ overview

        function showSync(sync) {
            const $sync = $('#wfDirSync');
            if (!info.syncConfigured) {
                $sync.addClass('d-none');
                return;
            }
            if (!sync) {
                $sync.removeClass('d-none alert-success alert-danger').addClass('alert-secondary').text('Not synced with the sign-on server yet.');
                return;
            }
            $sync.removeClass('d-none alert-secondary alert-success alert-danger')
                .addClass(sync.success ? 'alert-success' : 'alert-danger')
                .text('Last sync ' + formatDate(sync.completedOn || sync.startedOn) + ': ' + (sync.message || (sync.success ? 'done' : 'failed')));
        }

        function loadInfo() {
            return Api.directoryInfo().then(function (res) {
                info = res.data;
                $('#wfDirDescription').text(info.description);
                $('#btnDirSync').toggleClass('d-none', !info.syncConfigured);
                $('#btnDirNewUser, #btnDirNewRole').toggleClass('d-none', !info.canEditLocal);
                showSync(info.lastSync);

                if (!info.canBrowse) {
                    // Departments / sections and designations are kept by the workflow in every mode: say where
                    $('#wfDirNotice').removeClass('d-none').empty()
                        .append(document.createTextNode('This application keeps users and roles in its own screens. '
                            + 'To map where users work (jurisdictions, departments / sections and designations), use '))
                        .append($('<a class="alert-link"></a>').attr('href', $('#btnDirJurisdictions').attr('href')).text('Workflows → Jurisdictions'))
                        .append(document.createTextNode('.'));
                    return false;
                }
                $('#wfDirBody').removeClass('d-none');
                return true;
            }).catch(function (message) {
                $('#wfDirDescription').text('');
                $('#wfDirNotice').removeClass('d-none alert-info').addClass('alert-danger').text(message);
                return false;
            });
        }

        // ------------------------------------------------------------------ users

        function loadUsers() {
            const $rows = $('#wfDirUserRows').html('<tr><td colspan="5" class="text-center text-muted py-4">Loading…</td></tr>');
            Api.directoryUsers({
                search: $('#wfDirSearch').val().trim(),
                role: $('#wfDirRoleFilter').val(),
                includeInactive: $('#wfDirInactive').is(':checked'),
                pageNumber: pageNumber,
                pageSize: PAGE_SIZE
            }).then(function (res) {
                const page = res.data;
                $rows.empty();
                if (!page.items.length) {
                    $rows.append('<tr><td colspan="5" class="text-center text-muted py-4">No users found.</td></tr>');
                }
                page.items.forEach(function (u) {
                    $rows.append($('<tr class="wf-clickable"></tr>').data('id', u.userId).append(
                        $('<td></td>').append($('<div class="fw-semibold"></div>').text(u.displayName),
                            $('<div class="small text-muted"></div>').text(u.email || u.mobile || u.userId)),
                        $('<td></td>').append(u.roles.length ? u.roles.map(roleChip) : $('<span class="text-muted small">None</span>')),
                        $('<td class="text-end"></td>').text(u.jurisdictionCount),
                        $('<td></td>').html(u.isActive ? '<i class="fa fa-check text-success"></i>' : '<span class="text-muted">No</span>'),
                        $('<td class="small text-muted"></td>').text(formatDate(u.lastSignInOn))));
                });

                const from = page.totalCount ? (page.pageNumber - 1) * page.pageSize + 1 : 0;
                const to = Math.min(page.pageNumber * page.pageSize, page.totalCount);
                $('#wfDirUserCount').text(from + '–' + to + ' of ' + page.totalCount);
                $('#wfDirPrev').prop('disabled', page.pageNumber <= 1);
                $('#wfDirNext').prop('disabled', to >= page.totalCount);
            }).catch(function (message) {
                $rows.html($('<tr><td colspan="5" class="text-danger py-4"></td></tr>').find('td').text(message).end());
            });
        }

        let searchTimer = null;
        $('#wfDirSearch').on('input', function () {
            clearTimeout(searchTimer);
            searchTimer = setTimeout(function () { pageNumber = 1; loadUsers(); }, 300);
        });
        $('#wfDirRoleFilter, #wfDirInactive').on('change', function () { pageNumber = 1; loadUsers(); });
        $('#wfDirPrev').on('click', function () { pageNumber = Math.max(1, pageNumber - 1); loadUsers(); });
        $('#wfDirNext').on('click', function () { pageNumber++; loadUsers(); });

        $('#wfDirUserRows').on('click', 'tr.wf-clickable', function () { openUser($(this).data('id')); });

        // ------------------------------------------------------------------ user details: roles

        function openUser(userId) {
            Api.directoryUser(userId).then(function (res) {
                current = res.data;
                $('#wfDirUserModalLabel').text(current.displayName);
                $('#wfDirUserMeta').text([current.userId, current.email, current.mobile].filter(Boolean).join(' · ')
                    + (current.isActive ? '' : ' · inactive'));
                $('#btnDirEditUser').toggleClass('d-none', !(info.canEditLocal && current.source !== SOURCE_SSO));
                renderUserRoles();
                renderWorkplace(current.userId);
                userModal.show();
            }).catch(function (message) { toast('error', message); });
        }

        function renderUserRoles() {
            const $roles = $('#wfDirUserRoles').empty();
            const editable = info.canEditLocal;
            $('#wfDirSaveRolesWrap').toggleClass('d-none', !editable);

            if (!editable) {
                $roles.append(current.roles.length ? current.roles.map(roleChip) : $('<span class="text-muted small">No roles.</span>'));
                $('#wfDirUserRolesHint').text(info.mode === 2 ? 'Roles come from this application\'s own accounts.'
                    : info.syncConfigured ? 'Roles come from the sign-on server and are changed there.' : '');
                return;
            }

            const fromSso = current.roles.filter(function (r) { return r.source === SOURCE_SSO; }).map(function (r) { return r.name; });
            const assigned = current.roles.map(function (r) { return r.name; });
            roles.filter(function (r) { return r.isActive; }).forEach(function (role, i) {
                const id = 'wfDirRole_' + i;
                const locked = fromSso.indexOf(role.name) >= 0;
                $roles.append($('<div class="form-check form-check-inline"></div>').append(
                    $('<input type="checkbox" class="form-check-input">').attr('id', id).val(role.name)
                        .prop('checked', assigned.indexOf(role.name) >= 0).prop('disabled', locked),
                    $('<label class="form-check-label small"></label>').attr('for', id).text(role.name)
                        .append(locked ? $('<i class="fa fa-cloud ms-1 text-primary" title="From the sign-on server"></i>') : null)));
            });
            $('#wfDirUserRolesHint').text(fromSso.length
                ? 'Roles marked with a cloud come from the sign-on server and change there.'
                : '');
        }

        $('#btnDirSaveRoles').on('click', function () {
            const chosen = $('#wfDirUserRoles input:checked:not(:disabled)').map(function () { return this.value; }).get();
            Api.setUserRoles(current.userId, chosen).then(function (res) {
                toast('success', res.message || 'Roles saved.');
                openUser(current.userId);
                loadUsers();
                loadRoles();
            }).catch(function (message) { toast('error', message); });
        });

        // ------------------------------------------------------------------ user details: where they work (read only)

        function renderWorkplace(userId) {
            const $jurisdictions = $('#wfDirJurisdictions').html('<span class="text-muted small">Loading…</span>');
            const $postings = $('#wfDirPostings').html('<span class="text-muted small">Loading…</span>');

            Api.jurisdictionOfficers({ userId: userId, page: 1, pageSize: 50 }).then(function (res) {
                const items = (res.data && res.data.items) || [];
                $jurisdictions.empty();
                if (!items.length) {
                    $jurisdictions.append($('<span class="text-muted small"></span>')
                        .text('Not mapped: steps limited to a district, office, range or other place do not go to this user.'));
                    return;
                }
                items.forEach(function (m) {
                    $jurisdictions.append($('<span class="badge rounded-pill bg-light text-dark border me-1 mb-1"></span>')
                        .attr('title', m.levelName).text(m.valuePath));
                });
            }).catch(function (message) { $jurisdictions.empty().append($('<span class="text-danger small"></span>').text(message)); });

            Api.userPostings(userId).then(function (res) {
                const postings = res.data || [];
                $postings.empty();
                if (!postings.length) {
                    $postings.append($('<span class="text-muted small">No department / section or designation.</span>'));
                    return;
                }
                postings.forEach(function (p) {
                    const text = [p.orgUnitName, p.designationName].filter(Boolean).join(' · ');
                    $postings.append($('<span class="badge rounded-pill bg-light text-dark border me-1 mb-1"></span>')
                        .text(text + (p.isPrimary && postings.length > 1 ? ' (primary)' : '')));
                });
            }).catch(function (message) { $postings.empty().append($('<span class="text-danger small"></span>').text(message)); });
        }

        // ------------------------------------------------------------------ users kept by the workflow

        function openEditUser(userId) {
            WorkflowForms.open(editUserModal, $('#wfDirUserFormContainer'),
                '/Admin/Workflows/DirectoryUserForm' + (userId ? '?userId=' + encodeURIComponent(userId) : ''), {
                    saved: function (result) {
                        loadUsers();
                        openUser(result.data.userId);
                    }
                });
        }

        $('#btnDirNewUser').on('click', function () { openEditUser(null); });
        $('#btnDirEditUser').on('click', function () { userModal.hide(); openEditUser(current.userId); });

        // ------------------------------------------------------------------ roles

        function loadRoles() {
            return Api.directoryRoles().then(function (res) {
                roles = res.data || [];
                const $filter = $('#wfDirRoleFilter');
                const selected = $filter.val();
                $filter.find('option:not(:first)').remove();
                roles.forEach(function (r) { $filter.append($('<option></option>').val(r.name).text(r.name)); });
                $filter.val(selected);

                const $rows = $('#wfDirRoleRows').empty();
                if (!roles.length) {
                    $rows.append('<tr><td colspan="6" class="text-center text-muted py-4">No roles yet.</td></tr>');
                }
                roles.forEach(function (r) {
                    const editable = info.canEditLocal && r.source !== SOURCE_SSO;
                    const $actions = $('<td class="text-end text-nowrap"></td>');
                    if (editable) {
                        $actions.append($('<button type="button" class="btn btn-sm btn-light wf-role-edit" title="Edit"><i class="fa fa-pen"></i></button>').data('id', r.id), ' ',
                            $('<button type="button" class="btn btn-sm btn-light text-danger wf-role-delete" title="Delete"><i class="fa fa-trash"></i></button>').data('id', r.id));
                    }
                    $rows.append($('<tr></tr>').append(
                        $('<td class="fw-semibold"></td>').text(r.name),
                        $('<td class="small text-muted"></td>').text(r.description || ''),
                        $('<td class="small"></td>').text(r.source === SOURCE_SSO ? 'Sign-on server' : r.source ? 'Added here' : 'This application'),
                        $('<td class="text-end"></td>').text(r.userCount),
                        $('<td></td>').html(r.isActive ? '<i class="fa fa-check text-success"></i>' : '<span class="text-muted">No</span>'),
                        $actions));
                });
            }).catch(function (message) { toast('error', message); });
        }

        function openRole(id) {
            WorkflowForms.open(roleModal, $('#wfDirRoleFormContainer'), '/Admin/Workflows/DirectoryRoleForm' + (id ? '?id=' + id : ''), {
                saved: function () {
                    loadRoles();
                    loadUsers();
                }
            });
        }

        function findRole(id) { return roles.filter(function (r) { return r.id === id; })[0]; }

        $('#btnDirNewRole').on('click', function () { openRole(null); });
        $('#wfDirRoleRows').on('click', '.wf-role-edit', function () { openRole($(this).data('id')); });

        $('#wfDirRoleRows').on('click', '.wf-role-delete', function () {
            const role = findRole($(this).data('id'));
            AppDialog.confirm({ title: 'Delete role "' + role.name + '"', message: 'Users lose this role.', confirmText: 'Delete', variant: 'danger' }).then(function (ok) {
                if (!ok) {
                    return;
                }
                Api.deleteDirectoryRole(role.id).then(function (res) {
                    toast('success', res.message || 'Role deleted.');
                    loadRoles();
                    loadUsers();
                }).catch(function (message) { toast('error', message); });
            });
        });

        // ------------------------------------------------------------------ sync

        $('#btnDirSync').on('click', function () {
            const $btn = $(this).prop('disabled', true);
            Api.directorySync().then(function (res) {
                toast('success', res.message || 'Sync finished.');
                showSync(res.data);
                loadRoles();
                loadUsers();
            }).catch(function (message) {
                toast('error', message);
                Api.directoryInfo().then(function (r) { showSync(r.data.lastSync); });
            }).finally(function () { $btn.prop('disabled', false); });
        });

        loadInfo().then(function (browsable) {
            if (browsable) {
                loadRoles().then(loadUsers);
            }
        });
    });
})(window, jQuery);
