/* A master list's items (~/Views/Shared/_MasterItemsGrid.cshtml): search, one "Under" picker per level above the list
   (District › Office › …, each searching as you type), status, sortable columns, paging, CSV export, import checked before
   it is saved, and the item dialog. Used by Admin → Masters → Master lists (admin: true: delete, order, extra fields) and
   Masters → My lists (a list's managers: add, edit, deactivate).

   MasterItemsGrid.create({ admin, urls: { items, save, remove, importItems, exportItems, levelItems }, onChanged })
   returns { setList(list) }; list is a MasterListDto (with levels). */
(function (window, $) {
    'use strict';

    function toast(type, message) {
        if (window.toastr) {
            window.toastr[type](message);
        } else {
            window.alert(message);
        }
    }

    function token() {
        return $('input[name="__RequestVerificationToken"]').first().val();
    }

    /** GET/POST to a Web relay; resolves with the { success, data } response, rejects with its message. */
    function call(type, url, body, query) {
        return new Promise(function (resolve, reject) {
            $.ajax({
                url: url + (query ? (url.indexOf('?') < 0 ? '?' : '&') + $.param(query) : ''),
                type: type,
                contentType: 'application/json',
                dataType: 'json',
                cache: false,
                data: type === 'POST' ? JSON.stringify(body || {}) : undefined,
                headers: type === 'POST' ? { RequestVerificationToken: token() } : {}
            }).done(function (res) {
                if (res && res.success) {
                    resolve(res);
                } else {
                    reject((res && res.message) || 'The request failed.');
                }
            }).fail(function (xhr) {
                reject((xhr.responseJSON && xhr.responseJSON.message) || 'The request failed (' + xhr.status + ').');
            });
        });
    }

    function debounce(fn, wait) {
        let timer = null;
        return function () {
            const args = arguments;
            window.clearTimeout(timer);
            timer = window.setTimeout(function () { fn.apply(null, args); }, wait || 300);
        };
    }

    function saveFile(name, text, type) {
        // A BOM so spreadsheets read UTF-8 names correctly
        const blob = new Blob(['﻿' + text], { type: type || 'text/csv;charset=utf-8' });
        const link = document.createElement('a');
        link.href = URL.createObjectURL(blob);
        link.download = name;
        document.body.appendChild(link);
        link.click();
        window.setTimeout(function () { URL.revokeObjectURL(link.href); link.remove(); }, 0);
    }

    function formatDate(value) {
        if (!value) {
            return '';
        }
        const date = new Date(value);
        return isNaN(date) ? '' : date.toLocaleDateString(undefined, { day: 'numeric', month: 'short', year: 'numeric' });
    }

    // ------------------------------------------------------------------ picker

    /**
     * A searchable single choice: a text box that lists matches as you type (load(term) → Promise of [{ id, name }]),
     * with a clear button. Keyboard: arrows, Enter, Escape. onChange(item or null).
     */
    function Picker($host, options) {
        const id = 'migPick' + Math.random().toString(36).slice(2, 9);
        const $wrap = $('<div class="mig-picker"></div>');
        const $input = $('<input type="text" class="form-control form-control-sm" autocomplete="off" role="combobox" aria-autocomplete="list" aria-expanded="false" />')
            .attr('placeholder', options.placeholder || 'Any').attr('aria-label', options.label || options.placeholder || 'Choose')
            .attr('aria-controls', id);
        const $clear = $('<button type="button" class="btn-close mig-picker-clear d-none" aria-label="Clear"></button>');
        const $menu = $('<div class="list-group mig-picker-menu d-none" role="listbox"></div>').attr('id', id);
        $wrap.append($input, $clear, $menu);
        $host.empty().append($wrap);

        let selected = null;
        let items = [];
        let active = -1;
        let requestNo = 0;

        function close() {
            $menu.addClass('d-none');
            $input.attr('aria-expanded', 'false');
            active = -1;
        }

        function render() {
            $menu.empty();
            if (!items.length) {
                $menu.append($('<div class="list-group-item small text-muted"></div>').text(options.empty || 'Nothing found.'));
            }
            items.forEach(function (item, i) {
                $menu.append($('<button type="button" class="list-group-item list-group-item-action small" role="option"></button>')
                    .toggleClass('active', i === active).attr('aria-selected', i === active)
                    .text(item.name)
                    .on('mousedown', function (e) { e.preventDefault(); choose(item); }));
            });
            $menu.removeClass('d-none');
            $input.attr('aria-expanded', 'true');
        }

        const search = debounce(function () {
            const no = ++requestNo;
            options.load($input.val().trim()).then(function (rows) {
                if (no !== requestNo || !$input.is(':focus')) {
                    return;
                }
                items = rows || [];
                active = items.length ? 0 : -1;
                render();
            }).catch(function (m) { toast('error', m); });
        }, 250);

        function set(item, silent) {
            selected = item || null;
            $input.val(selected ? selected.name : '');
            $clear.toggleClass('d-none', !selected || !!options.required);
            if (!silent && options.onChange) {
                options.onChange(selected);
            }
        }

        function choose(item) {
            close();
            set(item);
        }

        $input.on('focus', function () { $input.select(); search(); })
            .on('input', function () { search(); })
            .on('blur', function () {
                close();
                $input.val(selected ? selected.name : '');   // typed text without a choice is dropped
            })
            .on('keydown', function (e) {
                if (e.key === 'ArrowDown' || e.key === 'ArrowUp') {
                    e.preventDefault();
                    if (!items.length) {
                        return;
                    }
                    active = (active + (e.key === 'ArrowDown' ? 1 : -1) + items.length) % items.length;
                    render();
                } else if (e.key === 'Enter') {
                    if (!$menu.hasClass('d-none') && items[active]) {
                        e.preventDefault();
                        choose(items[active]);
                    }
                } else if (e.key === 'Escape') {
                    close();
                }
            });
        $clear.on('click', function () { set(null); $input.trigger('focus'); });

        return {
            get: function () { return selected; },
            set: set,
            enable: function (on) { $input.prop('disabled', !on); }
        };
    }

    // ------------------------------------------------------------------ grid

    function create(config) {
        const urls = config.urls;
        const admin = !!config.admin;
        // Modals go to the body so a tab's layout cannot clip them; a copy left there by an earlier load is replaced
        ['migItemModal', 'migImportModal'].forEach(function (id) {
            const $copies = $('[id="' + id + '"]');
            if ($copies.length > 1) {
                $copies.filter(function () { return this.parentNode === document.body; }).each(function () {
                    const instance = bootstrap.Modal.getInstance(this);
                    if (instance) {
                        instance.dispose();
                    }
                }).remove();
            }
            $('#' + id).appendTo('body');
        });
        const itemModal = bootstrap.Modal.getOrCreateInstance(document.getElementById('migItemModal'));
        const importModal = bootstrap.Modal.getOrCreateInstance(document.getElementById('migImportModal'));
        $('.mig-admin-only').toggleClass('d-none', !admin);

        let list = null;
        let page = 1;
        let total = 0;
        let sort = { by: 'order', desc: false };
        let under = [];            // one picker per level above the list
        let editing = null;
        let parentPicker = null;
        let checkedText = null;    // the import text last checked

        function pageSize() {
            return parseInt($('#migPageSize').val(), 10) || 50;
        }

        function levels() {
            return (list && list.levels) || [];
        }

        /** A built-in master (District, Disability type, …): no codes, no order, deactivated rather than deleted. */
        function builtIn() {
            return !!(list && list.builtIn);
        }

        /** Extra fields: any list's; of the built-in masters only caregiver types ({"isPaid": true}). */
        function hasExtraFields() {
            return !builtIn() || list.builtIn === 'caregiver-type';
        }

        function levelItems(level, parent, term) {
            return call('POST', urls.levelItems, { listID: list.listID, level: level, parentItemID: parent ? parent.id : null, search: term || null, take: 30 })
                .then(function (res) { return (res.data || []).map(function (i) { return { id: i.itemID, name: i.name }; }); });
        }

        /** The deepest level picked in the Under filters: { level, item } or null. */
        function deepestUnder() {
            for (let k = under.length - 1; k >= 0; k--) {
                if (under[k].get()) {
                    return { level: k, item: under[k].get() };
                }
            }
            return null;
        }

        function buildUnder() {
            const $box = $('#migUnder').empty();
            under = levels().map(function (lvl, k) {
                const $cell = $('<div class="mig-under-cell"></div>').appendTo($box);
                return Picker($cell, {
                    placeholder: 'Any ' + lvl.name.toLowerCase(),
                    label: lvl.name,
                    load: function (term) { return levelItems(k, k > 0 ? under[k - 1].get() : null, term); },
                    onChange: function () {
                        // A level below that no longer fits is cleared
                        for (let j = k + 1; j < under.length; j++) {
                            under[j].set(null, true);
                        }
                        reload();
                    }
                });
            });
        }

        function filtersOn() {
            return !!$('#migSearch').val().trim() || $('#migStatus').val() !== 'active' || !!deepestUnder();
        }

        function query() {
            const deepest = deepestUnder();
            return {
                listID: list.listID,
                search: $('#migSearch').val().trim() || null,
                status: $('#migStatus').val(),
                sort: sort.by,
                descending: sort.desc,
                underLevel: deepest ? deepest.level : null,
                underItemID: deepest ? deepest.item.id : null,
                page: page,
                pageSize: pageSize()
            };
        }

        function header() {
            const cols = [{ key: 'name', text: 'Name' }];
            if (!builtIn()) {
                cols.push({ key: 'code', text: 'Code' });
            }
            if (levels().length) {
                cols.push({ text: levels()[levels().length - 1].name });
            }
            cols.push({ text: 'Status' }, { key: 'updated', text: 'Last changed' }, { text: '', actions: true });
            const $tr = $('<tr></tr>');
            cols.forEach(function (c) {
                const $th = $('<th scope="col"></th>');
                if (c.actions) {
                    $th.addClass('text-end').append('<span class="visually-hidden">Actions</span>');
                } else if (c.key) {
                    const on = sort.by === c.key;
                    $th.attr('aria-sort', on ? (sort.desc ? 'descending' : 'ascending') : 'none').append(
                        $('<button type="button" class="btn btn-link btn-sm p-0 mig-sort"></button>').text(c.text)
                            .append(on ? $('<i class="fa ms-1"></i>').addClass(sort.desc ? 'fa-arrow-down-wide-short' : 'fa-arrow-up-short-wide') : null)
                            .on('click', function () {
                                sort = { by: c.key, desc: on ? !sort.desc : c.key === 'updated' };
                                page = 1;
                                load();
                            }));
                } else {
                    $th.text(c.text);
                }
                $tr.append($th);
            });
            $('#migTable thead').empty().append($tr);
            return cols.length;
        }

        function load() {
            if (!list) {
                return Promise.resolve();
            }
            const colCount = header();
            $('#migClear').toggleClass('d-none', !filtersOn());
            return call('POST', urls.items, query()).then(function (res) {
                const data = res.data;
                total = data.total;
                const pages = Math.max(1, Math.ceil(total / pageSize()));
                if (page > pages) {
                    page = pages;
                    return load();
                }
                const first = total ? (page - 1) * pageSize() + 1 : 0;
                $('#migInfo').text(total ? first.toLocaleString() + '–' + Math.min(total, page * pageSize()).toLocaleString() + ' of ' + total.toLocaleString() : '0 items');
                $('#migPage').text('Page ' + page + ' of ' + pages);
                $('#migFirst, #migPrev').prop('disabled', page <= 1);
                $('#migNext, #migLast').prop('disabled', page >= pages);

                const $body = $('#migTable tbody').empty();
                if (!data.items.length) {
                    $body.append($('<tr></tr>').append($('<td class="text-center text-muted py-5"></td>').attr('colspan', colCount)
                        .text(filtersOn() ? 'No items match the filters.' : 'No items yet: add them, or import them from a spreadsheet.')));
                }
                data.items.forEach(function (i) {
                    const $actions = $('<td class="text-end text-nowrap"></td>').append(
                        $('<button type="button" class="btn btn-sm btn-light" title="Edit"></button>').attr('aria-label', 'Edit ' + i.name)
                            .append('<i class="fa fa-pen"></i>').on('click', function () { openItem(i); }));
                    if (admin && !builtIn()) {
                        $actions.append($('<button type="button" class="btn btn-sm btn-outline-danger ms-1" title="Delete"></button>').attr('aria-label', 'Delete ' + i.name)
                            .append('<i class="fa fa-trash"></i>').on('click', function () { removeItem(i); }));
                    } else if (!admin || builtIn()) {
                        $actions.append($('<button type="button" class="btn btn-sm btn-outline-secondary ms-1"></button>')
                            .text(i.isActive ? 'Deactivate' : 'Activate').on('click', function () { toggleActive(i); }));
                    }
                    const $row = $('<tr></tr>').toggleClass('text-muted', !i.isActive).append($('<td class="fw-medium"></td>').text(i.name));
                    if (!builtIn()) {
                        $row.append($('<td></td>').append(i.code ? $('<code></code>').text(i.code) : $('<span class="text-muted">—</span>')));
                    }
                    if (levels().length) {
                        $row.append($('<td class="small"></td>').text(i.parentName || '—'));
                    }
                    $row.append(
                        $('<td></td>').append($('<span class="badge rounded-pill"></span>')
                            .addClass(i.isActive ? 'text-bg-success' : 'text-bg-secondary').text(i.isActive ? 'Active' : 'Inactive')),
                        $('<td class="small text-muted"></td>').text(formatDate(i.lastUpdatedOn)),
                        $actions);
                    $body.append($row);
                });
            }).catch(function (m) { toast('error', m); });
        }

        function reload() {
            page = 1;
            return load();
        }

        function changed() {
            if (config.onChanged) {
                config.onChanged();
            }
            return load();
        }

        $('#migSearch').off().on('input', debounce(reload));
        $('#migStatus').off().on('change', reload);
        $('#migPageSize').off().on('change', reload);
        $('#migFirst').off().on('click', function () { page = 1; load(); });
        $('#migPrev').off().on('click', function () { page = Math.max(1, page - 1); load(); });
        $('#migNext').off().on('click', function () { page += 1; load(); });
        $('#migLast').off().on('click', function () { page = Math.max(1, Math.ceil(total / pageSize())); load(); });
        $('#migClear').off().on('click', function () {
            $('#migSearch').val('');
            $('#migStatus').val('active');
            under.forEach(function (p) { p.set(null, true); });
            reload();
        });

        // ---------------------------------------------------------------- item dialog

        function openItem(i) {
            editing = i || null;
            const lv = levels();
            $('#migItemModalLabel').text((i ? 'Edit ' : 'Add to ') + list.name);
            $('.mig-item-parent').toggleClass('d-none', !lv.length);
            if (lv.length) {
                const last = lv.length - 1;
                $('#migItemParentLabel').text(lv[last].name);
                parentPicker = Picker($('#migItemParent'), {
                    placeholder: 'Search ' + lv[last].name.toLowerCase(),
                    label: lv[last].name,
                    required: true,
                    // Narrowed by the filter above it, when one is picked
                    load: function (term) { return levelItems(last, last > 0 ? under[last - 1].get() : null, term); }
                });
                if (i && i.parentItemID) {
                    parentPicker.set({ id: i.parentItemID, name: i.parentName || ('#' + i.parentItemID) }, true);
                } else if (under[last] && under[last].get()) {
                    parentPicker.set(under[last].get(), true);
                }
            } else {
                parentPicker = null;
            }
            $('#migItemName').val(i ? i.name : '');
            $('#migItemCode').val(i ? i.code || '' : '');
            $('#migItemActive').prop('checked', !i || i.isActive);
            $('#migItemOrder').val(i ? i.sortOrder : 0);
            $('#migItemAttributes').val(i && i.attributesJson ? JSON.stringify(JSON.parse(i.attributesJson), null, 2) : (builtIn() && hasExtraFields() ? '{ "isPaid": false }' : ''));
            $('#migItemCode').closest('.mb-3').toggleClass('d-none', builtIn());
            $('#migItemOrder').parent().toggleClass('d-none', builtIn());
            $('#migItemAttributes').parent().toggleClass('d-none', !hasExtraFields());
            $('.mig-admin-only').toggleClass('d-none', !admin || (builtIn() && !hasExtraFields()));
            $('#migItemUpdated').text(i && i.lastUpdatedOn ? 'Last changed ' + formatDate(i.lastUpdatedOn) : '');
            $('#migItemDelete').toggleClass('d-none', !admin || !i || builtIn());
            $('#migItemError').addClass('d-none');
            itemModal.show();
        }

        function saveItem(body) {
            return call('POST', urls.save, body);
        }

        function itemBody(i, overrides) {
            return $.extend({
                itemID: i ? i.itemID : null,
                listID: list.listID,
                parentItemID: i ? i.parentItemID : null,
                name: i ? i.name : '',
                code: i ? i.code : null,
                isActive: i ? i.isActive : true,
                sortOrder: i ? i.sortOrder : 0,
                attributesJson: i ? i.attributesJson : null
            }, overrides);
        }

        $('#migItemModal').off('shown.bs.modal').on('shown.bs.modal', function () { $('#migItemName').trigger('focus'); });
        $('#migItemForm').off().on('submit', function (e) {
            e.preventDefault();
            if (parentPicker && !parentPicker.get()) {
                $('#migItemError').removeClass('d-none').text('Choose the ' + levels()[levels().length - 1].name.toLowerCase() + ' it sits under.');
                return;
            }
            const $save = $('#migItemSave').prop('disabled', true);
            saveItem(itemBody(editing, {
                parentItemID: parentPicker ? parentPicker.get().id : null,
                name: $('#migItemName').val().trim(),
                code: $('#migItemCode').val().trim() || null,
                isActive: $('#migItemActive').is(':checked'),
                sortOrder: parseInt($('#migItemOrder').val(), 10) || 0,
                attributesJson: admin ? ($('#migItemAttributes').val().trim() || null) : (editing ? editing.attributesJson : null)
            })).then(function () {
                itemModal.hide();
                toast('success', 'Saved.');
                return changed();
            }).catch(function (m) { $('#migItemError').removeClass('d-none').text(m); })
                .then(function () { $save.prop('disabled', false); });
        });

        $('#migItemDelete').off().on('click', function () {
            if (editing) {
                removeItem(editing, function () { itemModal.hide(); });
            }
        });

        function removeItem(i, done) {
            if (!urls.remove) {
                return;
            }
            AppDialog.confirm({
                title: 'Delete "' + i.name + '"',
                message: 'Answers already given keep it; deactivate it instead to stop offering it.',
                confirmText: 'Delete',
                variant: 'danger'
            }).then(function (ok) {
                if (!ok) {
                    return;
                }
                call('POST', urls.remove, {}, { id: i.itemID, listId: list.listID })
                    .then(function () { toast('success', 'Deleted.'); if (done) { done(); } return changed(); })
                    .catch(function (m) { toast('error', m); });
            });
        }

        function toggleActive(i) {
            const confirmed = !i.isActive ? Promise.resolve(true) : AppDialog.confirm({
                title: 'Deactivate "' + i.name + '"',
                message: 'It will no longer be offered in forms; answers already given keep it.',
                confirmText: 'Deactivate',
                variant: 'danger'
            });
            confirmed.then(function (ok) {
                if (ok) {
                    toggleActiveConfirmed(i);
                }
            });
        }

        function toggleActiveConfirmed(i) {
            saveItem(itemBody(i, { isActive: !i.isActive }))
                .then(function () { toast('success', i.isActive ? 'Deactivated.' : 'Activated.'); return changed(); })
                .catch(function (m) { toast('error', m); });
        }

        $('#migAdd').off().on('click', function () {
            if (list) {
                openItem(null);
            }
        });

        // ---------------------------------------------------------------- export and import

        $('#migExport').off().on('click', function () {
            const $button = $(this).prop('disabled', true);
            call('POST', urls.exportItems, $.extend(query(), { page: 1 }))
                .then(function (res) { saveFile(list.code + '.csv', res.data || ''); })
                .catch(function (m) { toast('error', m); })
                .then(function () { $button.prop('disabled', false); });
        });

        function importColumns() {
            const lv = levels();
            return (builtIn() ? ['Name'] : ['Name', 'Code']).concat(lv.length ? [lv[lv.length - 1].name] : []);
        }

        $('#migImport').off().on('click', function () {
            if (!list) {
                return;
            }
            const lv = levels();
            const parent = lv.length ? lv[lv.length - 1] : null;
            $('#migImportModalLabel').text('Import into ' + list.name);
            $('#migImportColumns').text('Columns: Name' + (builtIn() ? '' : ', Code (optional)') + (parent ? ', ' + parent.name + ' (its ' + (parent.isFixed ? 'id' : 'code') + ' or name)' : '')
                + '. Separated by commas or tabs; a heading row is skipped.');
            $('#migImportText').val('').attr('placeholder', importColumns().join(','));
            $('#migImportFile').val('');
            $('#migImportResult').empty();
            $('#migImportRun').prop('disabled', true);
            checkedText = null;
            importModal.show();
        });

        $('#migImportTemplate').off().on('click', function (e) {
            e.preventDefault();
            saveFile(list.code + '-template.csv', importColumns().join(',') + '\r\n');
        });

        $('#migImportFile').off().on('change', function () {
            const file = this.files && this.files[0];
            if (!file) {
                return;
            }
            const reader = new FileReader();
            reader.onload = function () {
                $('#migImportText').val(String(reader.result || '').replace(/^﻿/, '')).trigger('input');
            };
            reader.readAsText(file);
        });

        $('#migImportText').off().on('input', function () {
            if (checkedText !== null && $(this).val() !== checkedText) {
                checkedText = null;
                $('#migImportRun').prop('disabled', true);
                $('#migImportResult').empty();
            }
        });

        function showImportResult(res, final) {
            const errors = (res.data && res.data.errors) || [];
            const $result = $('#migImportResult').empty()
                .append($('<div class="fw-semibold"></div>').addClass(errors.length ? 'text-warning-emphasis' : 'text-success').text(res.message || ''));
            if (errors.length) {
                const $list = $('<ul class="text-danger mb-0 mt-1 ps-3 mig-import-errors"></ul>').appendTo($result);
                errors.slice(0, 200).forEach(function (err) { $list.append($('<li></li>').text(err)); });
                if (errors.length > 200) {
                    $list.append($('<li></li>').text('… and ' + (errors.length - 200) + ' more.'));
                }
                if (!final) {
                    $result.append($('<div class="text-muted mt-1"></div>').text('Fix those lines and check again, or import to skip them.'));
                }
            }
        }

        $('#migImportCheck').off().on('click', function () {
            const text = $('#migImportText').val();
            if (!text.trim()) {
                $('#migImportResult').text('Paste rows or choose a file first.');
                return;
            }
            call('POST', urls.importItems, { listID: list.listID, text: text, dryRun: true }).then(function (res) {
                checkedText = text;
                showImportResult(res, false);
                $('#migImportRun').prop('disabled', !(res.data.added + res.data.updated));
            }).catch(function (m) { toast('error', m); });
        });

        $('#migImportRun').off().on('click', function () {
            const $button = $(this).prop('disabled', true);
            call('POST', urls.importItems, { listID: list.listID, text: checkedText }).then(function (res) {
                showImportResult(res, true);
                checkedText = null;
                return changed();
            }).catch(function (m) { toast('error', m); $button.prop('disabled', false); });
        });

        // ---------------------------------------------------------------- list

        function setList(l, note) {
            list = l;
            page = 1;
            sort = { by: 'order', desc: false };
            $('#migSearch').val('');
            $('#migStatus').val('active');
            $('#migTitle').text(l ? l.name : 'Items');
            $('#migSubtitle').text(l ? l.code + (levels().length ? ' · under ' + levels().map(function (v) { return v.name; }).join(' › ') : '') : '');
            $('#migNote').text(note || '').toggleClass('d-none', !note);
            $('#migAdd, #migImport, #migExport, #migSearch, #migStatus').prop('disabled', !l);
            buildUnder();
            if (!l) {
                $('#migTable thead').empty();
                $('#migTable tbody').html('<tr><td class="text-center text-muted py-5">Choose a list.</td></tr>');
                $('#migInfo').text('');
                return Promise.resolve();
            }
            return load();
        }

        return { setList: setList, reload: load };
    }

    window.MasterItemsGrid = { create: create, call: call, Picker: Picker };
})(window, jQuery);
