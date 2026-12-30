/* Settings drawer: renders the form for the selected step (or the workflow itself) and writes changes back
   through ctx.update(mutator, { rerender }). Built with jQuery elements only — no inline handlers or styles. */
(function (window, $) {
    'use strict';

    const M = window.WorkflowModel;

    // ------------------------------------------------------------------ small form helpers

    let uid = 0;
    function nextId() {
        uid += 1;
        return 'wfField' + uid;
    }

    /**
     * The (?) next to a setting: opens a box under the label with why it exists, how to set it and when it is needed
     * (window.WorkflowTips[key]). Returns null for an unknown key.
     */
    function tip(key) {
        const text = key && window.WorkflowTips ? window.WorkflowTips[key] : null;
        if (!text) {
            return null;
        }
        const $box = $('<div class="wf-tip d-none"></div>');
        [['Why', text.why], ['How', text.how], ['Use it when', text.when]].forEach(function (row) {
            if (row[1]) {
                $box.append($('<div></div>').append($('<span class="wf-tip-term"></span>').text(row[0] + ': '), document.createTextNode(row[1])));
            }
        });
        const $button = $('<button type="button" class="wf-tip-button" aria-expanded="false"></button>')
            .attr('title', 'What is this?').append($('<i class="fa fa-circle-question"></i>'));
        $button.on('click', function (e) {
            e.preventDefault();
            e.stopPropagation();
            const open = $box.hasClass('d-none');
            $box.toggleClass('d-none', !open);
            $button.attr('aria-expanded', String(open));
        });
        return { $button: $button, $box: $box };
    }

    function group(label, $control, help, tipKey) {
        const id = $control.attr('id') || nextId();
        if ($control.is('input, select, textarea')) {
            $control.attr('id', id);
        }
        const $group = $('<div class="mb-2"></div>');
        const help$ = tip(tipKey);
        if (label) {
            const $label = $('<label class="form-label"></label>').attr('for', id).text(label);
            $group.append(help$ ? $('<div class="wf-label-row"></div>').append($label, help$.$button) : $label);
        }
        if (help$) {
            $group.append(help$.$box);
        }
        $group.append($control);
        if (help) {
            $group.append($('<div class="form-text"></div>').text(help));
        }
        return $group;
    }

    function textInput(value, onChange, options) {
        options = options || {};
        const $input = options.multiline
            ? $('<textarea class="form-control form-control-sm" rows="3"></textarea>')
            : $('<input class="form-control form-control-sm" />').attr('type', options.type || 'text');
        $input.val(value === undefined || value === null ? '' : value);
        if (options.placeholder) {
            $input.attr('placeholder', options.placeholder);
        }
        if (options.min !== undefined) {
            $input.attr('min', options.min);
        }
        $input.on('input', function () {
            const raw = $(this).val();
            onChange(options.type === 'number' ? (raw === '' ? null : Number(raw)) : raw);
        });
        return $input;
    }

    function selectInput(items, value, onChange) {
        const $select = $('<select class="form-select form-select-sm"></select>');
        items.forEach(function (item) {
            const option = typeof item === 'string' ? { value: item, text: item } : item;
            $select.append($('<option></option>').val(option.value).text(option.text));
        });
        $select.val(value === undefined || value === null ? '' : String(value));
        $select.on('change', function () { onChange($(this).val()); });
        return $select;
    }

    /**
     * A dropdown of named values (groups of { value, text }) instead of a typed path; "Other: type a path…" shows a
     * text box for anything not listed. onChange(path) on every choice. The returned element's addGroup(label, items)
     * adds a group loaded later (the saved value is selected once it appears).
     */
    function pathPicker(groups, value, onChange, placeholder) {
        let current = value === undefined || value === null ? '' : String(value);
        const $select = $('<select class="form-select form-select-sm"></select>')
            .append($('<option value=""></option>').text('Choose…'));
        const $other = $('<option value="__other"></option>').text('Other: type a path…');
        $select.append($other);
        const $input = $('<input type="text" class="form-control form-control-sm font-monospace mt-1 d-none" />')
            .attr('placeholder', placeholder || 'path').attr('aria-label', 'Path');
        const $wrap = $('<div class="flex-grow-1"></div>').append($select, $input);

        function sync() {
            const known = current === '' || $select.find('option').filter(function () { return this.value === current; }).length > 0;
            $select.val(known ? current : '__other');
            $input.toggleClass('d-none', known).val(known ? '' : current);
        }

        $wrap.addGroup = function (label, items) {
            if (!items || !items.length) {
                return $wrap;
            }
            const $group = $('<optgroup></optgroup>').attr('label', label);
            items.forEach(function (item) { $group.append($('<option></option>').val(item.value).text(item.text)); });
            $other.before($group);
            sync();
            return $wrap;
        };

        $select.on('change', function () {
            const chosen = $select.val();
            if (chosen === '__other') {
                $input.removeClass('d-none').trigger('focus');
                return;
            }
            current = chosen;
            $input.addClass('d-none').val('');
            onChange(chosen);
        });
        $input.on('change', function () {
            current = $input.val().trim();
            onChange(current);
        });

        (groups || []).forEach(function (g) { $wrap.addGroup(g.label, g.items); });
        sync();
        return $wrap;
    }

    /** A form question as a picker item: its title, then its name. */
    function questionItem(f) {
        return { value: 'data.' + f.name, text: (f.title || f.name) + (f.title && f.title !== f.name ? ' (' + f.name + ')' : '') };
    }

    function checkbox(label, checked, onChange, tipKey) {
        const id = nextId();
        const $wrap = $('<div class="form-check form-check-sm"></div>');
        const $input = $('<input type="checkbox" class="form-check-input" />').attr('id', id).prop('checked', !!checked);
        $input.on('change', function () { onChange($(this).is(':checked')); });
        $wrap.append($input, $('<label class="form-check-label small"></label>').attr('for', id).text(label));
        const help$ = tip(tipKey);
        if (help$) {
            $wrap.append(help$.$button.addClass('ms-1'), help$.$box);
        }
        return $wrap;
    }

    /** Multi-select as a scrollable checkbox list. */
    function checkList(items, selected, onChange, emptyText) {
        const $list = $('<div class="wf-check-list"></div>');
        const chosen = (selected || []).slice();
        if (!items.length) {
            return $list.append($('<div class="wf-empty"></div>').text(emptyText || 'Nothing to choose from.'));
        }
        items.forEach(function (item) {
            $list.append(checkbox(item.text, chosen.indexOf(item.value) >= 0, function (on) {
                const index = chosen.indexOf(item.value);
                if (on && index < 0) { chosen.push(item.value); }
                if (!on && index >= 0) { chosen.splice(index, 1); }
                onChange(chosen.slice());
            }));
        });
        return $list;
    }

    /** Review step: the officer assesses a fee (ReviewParams.FeeAssessment) and what they may change. */
    function feeAssessmentFields(ctx, settings) {
        const $box = $('<div></div>');
        function write(mutate, rerender) {
            ctx.update(function (node) {
                node.params.feeAssessment = node.params.feeAssessment || { purpose: 'payment', canChangeAmounts: true, canAddItems: true };
                mutate(node.params.feeAssessment);
            }, { rerender: !!rerender });
        }
        $box.append(checkbox('Officers of this step assess a fee (enter, change or exempt charges)', !!settings, function (checked) {
            ctx.update(function (node) {
                if (checked) {
                    node.params.feeAssessment = node.params.feeAssessment || { purpose: 'payment', canChangeAmounts: true, canAddItems: true };
                } else {
                    delete node.params.feeAssessment;
                }
            }, { rerender: true });
        }, 'feeAssessment'));
        if (!settings) {
            return $box;
        }
        $box.append(group('Fee (purpose)', textInput(settings.purpose, function (value) {
            write(function (f) { f.purpose = (value || '').trim().toLowerCase() || 'payment'; });
        }, { placeholder: 'payment' }), 'The fee the applicant later pays: the purpose of its fee lines / fee stage / Wait for Event event key.'));
        $box.append(group('Heading', textInput(settings.label, function (value) {
            write(function (f) { f.label = value || undefined; });
        }, { placeholder: 'Fee assessment' })));
        [
            ['canChangeAmounts', 'Change amounts (worked out from the fee lines or assessed earlier)'],
            ['canAddItems', 'Add charges (penalty, backlog, other charges…)'],
            ['canRemoveItems', 'Remove charges'],
            ['canExempt', 'Exempt charges, with the order or reason'],
            ['canRecalculate', 'Take the fee back to its fee lines']
        ].forEach(function (option) {
            $box.append(checkbox(option[1], !!settings[option[0]], function (on) {
                write(function (f) { f[option[0]] = on || undefined; });
            }));
        });
        if (settings.canAddItems) {
            $box.append(group('Suggested charges (optional)', textInput((settings.suggestedItems || []).join(', '), function (value) {
                write(function (f) {
                    const list = (value || '').split(',').map(function (s) { return s.trim(); }).filter(Boolean);
                    f.suggestedItems = list.length ? list : undefined;
                });
            }, { placeholder: 'Late fee, Backlog fee, Penalty' }), 'Offered when the officer adds a charge; they may still type another. Separate with commas.'));
        }
        return $box;
    }

    function sectionTitle(text) {
        return $('<div class="wf-section-title"></div>').text(text);
    }

    function button(text, cssClass, onClick) {
        return $('<button type="button"></button>').addClass('btn btn-sm ' + cssClass).html(text).on('click', onClick);
    }

    function lookupItems(response) {
        return (response && response.data ? response.data : []).map(function (x) { return { value: x.value, text: x.text || x.value }; });
    }

    // ------------------------------------------------------------------ shared sections

    function nameField(ctx) {
        return group('Step name', textInput(ctx.node.name, function (value) {
            ctx.update(function (node) { node.name = value; });
        }), null, 'stepName');
    }

    function assignmentSection(ctx, assign, write) {
        const $section = $('<div class="wf-section"></div>').append(sectionTitle('Assigned to'));
        assign = assign || { by: 'role', roles: [], zoneLevel: 'State', strategy: 'pool' };

        // 1. Who may act
        $section.append(group('Assign by', selectInput([
            { value: 'role', text: 'Role(s)' },
            { value: 'permission', text: 'Permission (from the permission matrix)' },
            { value: 'user', text: 'A specific user' },
            { value: 'previousActor', text: 'The officer who handled an earlier step' }
        ], assign.by || 'role', function (value) {
            write(function (a) { a.by = value; }, true);
        }), null, 'assignBy'));

        if (assign.by === 'permission') {
            $section.append(group('Permission', permissionSelect(ctx, assign.permission, function (value) {
                write(function (a) { a.permission = value || null; });
            }), 'Assignees must hold this permission key.', 'permission'));
        }

        if (assign.by === 'role' || assign.by === 'permission') {
            $section.append(group(assign.by === 'permission' ? 'Also require role (optional)' : 'Roles', rolesList(ctx, assign.roles, function (roles) {
                write(function (a) { a.roles = roles; });
            }), null, 'roles'));
        }

        if (assign.by === 'user') {
            $section.append(group('User', userPicker(ctx, assign, write), 'Type part of a name, e-mail or mobile number, then pick the user from the list.', 'user'));
        }

        if (assign.by === 'previousActor') {
            const steps = ctx.nodes().filter(function (n) { return (n.type === 'review' || n.type === 'generateDocument') && n.id !== ctx.node.id; });
            $section.append(group('Earlier step', selectInput(
                [{ value: '', text: 'Select step' }].concat(steps.map(function (n) { return { value: n.id, text: n.name }; })),
                assign.nodeId, function (value) { write(function (a) { a.nodeId = value || null; }); }), null, 'earlierStep'));
        }

        if (assign.by === 'user' || assign.by === 'previousActor') {
            return $section;
        }

        // 2. Where: the application's value of a jurisdiction level (any level: District, Range, Beat, Office…)
        $section.append(group('Jurisdiction', jurisdictionSelect(ctx, assign, write),
            'Only officers mapped to the application\'s value of this level, or to a value above it (Workflows → Jurisdictions), get it. '
            + 'No jurisdiction = everyone with the role.', 'jurisdiction'));

        // 3. How it is handed out
        $section.append(group('Given to', selectInput([
            { value: 'pool', text: 'Shared pool — every eligible officer sees it, the first to act takes it' },
            { value: 'direct', text: 'One officer, chosen automatically' }
        ], assign.strategy || 'pool', function (value) {
            write(function (a) { a.strategy = value; }, true);
        }), null, 'distribution'));

        if (assign.strategy === 'direct') {
            $section.append(group('Choose the officer by', selectInput([
                { value: 'leastLoaded', text: 'Fewest open tasks' },
                { value: 'roundRobin', text: 'Round robin (take turns)' }
            ], assign.pick || 'leastLoaded', function (value) { write(function (a) { a.pick = value; }); }), null, 'pickOfficer'));
        }

        // 4. Postings: only for organisation-based workflows, so folded away unless used
        $section.append(organisationFields(ctx, assign, write));
        return $section;
    }

    /** Zone levels of older workflows and the jurisdiction levels standing for them (legacyLevel). */
    const LEGACY_LEVELS = { District: 1, Block: 2, GPU: 3 };

    /**
     * A jurisdiction level (by code) of a step, a transfer target, reassign or take back: any level of Workflows →
     * Jurisdictions (each a master list). A level standing for an older zone level also writes that zone level, so older
     * readers keep working; the engine prefers the level.
     */
    function jurisdictionSelect(ctx, assign, write) {
        const $select = $('<select class="form-select form-select-sm"></select>').append($('<option value=""></option>').text('Loading levels…'));
        ctx.lookups.jurisdictionLevels().then(function (levels) {
            $select.empty().append($('<option value=""></option>').text('No jurisdiction (everyone with the role)'));
            levels.filter(function (l) { return l.isActive || l.code === assign.jurisdictionLevel; }).forEach(function (l) {
                $select.append($('<option></option>').val(l.code).text(l.path + ' of the application').data('level', l));
            });
            let current = assign.jurisdictionLevel || '';
            if (!current && assign.zoneLevel && LEGACY_LEVELS[M.zoneName(assign.zoneLevel)]) {
                const legacy = levels.filter(function (l) { return l.legacyLevel === LEGACY_LEVELS[M.zoneName(assign.zoneLevel)]; })[0];
                current = legacy ? legacy.code : '';
            }
            if (current && !$select.find('option').filter(function () { return this.value === current; }).length) {
                $select.append($('<option></option>').val(current).text(current + ' (no longer a level)'));
            }
            $select.val(current);
            $select.prop('disabled', !!ctx.readOnly);
        });
        $select.on('change', function () {
            const level = $select.find('option:selected').data('level');
            const legacyName = level && level.legacyLevel ? Object.keys(LEGACY_LEVELS).filter(function (k) { return LEGACY_LEVELS[k] === level.legacyLevel; })[0] : null;
            write(function (a) {
                if (level) {
                    a.jurisdictionLevel = level.code;
                    a.jurisdictionLevelName = level.name;
                } else {
                    delete a.jurisdictionLevel;
                    delete a.jurisdictionLevelName;
                }
                a.zoneLevel = legacyName || 'State';
            });
        });
        return $select;
    }

    /** Roles as a checkbox list; read-only is applied after loading (renderNode disabled the drawer before). */
    function rolesList(ctx, selected, onChange) {
        const $roles = $('<div></div>').append($('<div class="wf-empty"></div>').text('Loading roles…'));
        ctx.lookups.roles().then(function (res) {
            $roles.empty().append(checkList(lookupItems(res), selected, onChange));
            $roles.find('input').prop('disabled', !!ctx.readOnly);
        });
        return $roles;
    }

    function permissionSelect(ctx, value, onChange) {
        const $permission = selectInput([{ value: '', text: 'Loading…' }], value, onChange);
        ctx.lookups.permissions().then(function (res) {
            $permission.empty().append($('<option value=""></option>').text('Select permission'));
            lookupItems(res).forEach(function (p) { $permission.append($('<option></option>').val(p.value).text(p.value)); });
            $permission.val(value || '');
            $permission.prop('disabled', !!ctx.readOnly);
        });
        return $permission;
    }

    const ORG_SOURCES_SHORT = { applicant: 'applicant\'s unit', applicantParent: 'unit above the applicant\'s', fixed: 'specific units' };

    /**
     * Department / section and designation on top of role and jurisdiction (Workflows → Organisation). Both optional
     * and only for workflows routed by postings (e.g. role "Section Head" + the applicant's section), so they sit in a
     * folded box that opens by itself when either is set.
     */
    function organisationFields(ctx, assign, write) {
        const from = assign.orgUnitFrom || 'any';
        const designations = assign.designationIds || [];
        const used = from !== 'any' || designations.length > 0;
        const $wrap = moreOptions('Department / designation (optional)', used).addClass('wf-org-fields');
        const $summary = $wrap.children('summary');
        $summary.append($('<span class="wf-summary-hint"></span>').text(used
            ? ' — ' + [from !== 'any' ? ORG_SOURCES_SHORT[from] : null, designations.length ? designations.length + ' designation(s)' : null].filter(Boolean).join(' · ')
            : ' — not used'));
        const tipped = tip('orgUnit');
        if (tipped) {
            $summary.append(tipped.$button.addClass('ms-1'));
            $wrap.append(tipped.$box);
        }
        $wrap.append($('<div class="form-text mb-2"></div>').text('Only for workflows that route by where people are posted (Workflows → Organisation), '
            + 'e.g. employee requests going to the head of the applicant\'s section. Service workflows usually leave this unused.'));

        $wrap.append(group('Department / section', selectInput([
            { value: 'any', text: 'Not used' },
            { value: 'applicant', text: 'The applicant\'s own department / section' },
            { value: 'applicantParent', text: 'The unit above the applicant\'s (e.g. their department)' },
            { value: 'fixed', text: 'Specific departments / sections' }
        ], from, function (value) {
            write(function (a) {
                a.orgUnitFrom = value === 'any' ? undefined : value;
                if (value !== 'fixed') { delete a.orgUnitIds; }
                if (value === 'any') { delete a.includeSubUnits; }
            }, true);
        }), from === 'applicant' || from === 'applicantParent'
            ? 'Read from the applicant\'s primary posting. If they have none, any officer with the role and jurisdiction can act (noted in the history).'
            : from === 'fixed' ? 'Officers must be posted there as well as having the role and jurisdiction.' : null));

        if (from === 'fixed') {
            const $units = $('<div></div>').append($('<div class="wf-empty"></div>').text('Loading…'));
            ctx.lookups.orgUnits().then(function (res) {
                const items = (res.data || []).map(function (u) { return { value: u.id, text: '\u00a0\u00a0'.repeat(u.depth) + u.name }; });
                $units.empty().append(checkList(items, assign.orgUnitIds, function (ids) {
                    write(function (a) { a.orgUnitIds = ids; });
                }, 'No departments / sections yet: add them in Workflows → Organisation.'));
                $units.find('input').prop('disabled', !!ctx.readOnly);
            }, function () { $units.empty().append($('<div class="wf-empty"></div>').text('Could not be loaded.')); });
            $wrap.append(group(null, $units));
        }
        if (from !== 'any') {
            $wrap.append(checkbox('Also units under it (e.g. every section of the department)', assign.includeSubUnits, function (on) {
                write(function (a) { a.includeSubUnits = on || undefined; });
            }));
        }

        const $designations = $('<div></div>').append($('<div class="wf-empty"></div>').text('Loading…'));
        ctx.lookups.designations().then(function (res) {
            const items = (res.data || []).map(function (d) {
                return { value: d.id, text: d.name + (d.level === null || d.level === undefined ? '' : ' (level ' + d.level + ')') };
            });
            $designations.empty().append(checkList(items, assign.designationIds, function (ids) {
                write(function (a) { a.designationIds = ids.length ? ids : undefined; });
            }, 'No designations yet: add them in Workflows → Organisation.'));
            $designations.find('input').prop('disabled', !!ctx.readOnly);
        }, function () { $designations.empty().append($('<div class="wf-empty"></div>').text('Could not be loaded.')); });
        $wrap.append(group('Designation', $designations,
            'Leave all unticked for any designation. With a department too, both must be in the same posting.', 'designation'));
        return $wrap;
    }

    /**
     * Search-and-pick for one user: results appear under the box as you type; the choice is shown by name.
     * The user id is what the engine uses; the name is kept only for display.
     */
    function userPicker(ctx, assign, write) {
        const $wrap = $('<div class="wf-user-picker"></div>');
        if (assign.userId) {
            const $name = $('<span class="fw-semibold"></span>').text(assign.userName || assign.userId);
            const $chip = $('<div class="wf-user-chosen"></div>').append($('<i class="fa fa-user me-1 text-muted"></i>'), $name);
            $chip.append(button('Change', 'btn-link btn-sm p-0 ms-auto', function () {
                write(function (a) { delete a.userId; delete a.userName; }, true);
            }));
            if (!assign.userName) {
                // Older workflows kept only the id: look the name up
                ctx.lookups.users(assign.userId).then(function (res) {
                    const match = (res.data || []).filter(function (u) { return u.userId === assign.userId; })[0];
                    $name.text(match ? match.displayName : assign.userId + ' (not found)');
                });
            }
            return $wrap.append($chip);
        }

        const $input = $('<input type="search" class="form-control form-control-sm" autocomplete="off" />').attr('placeholder', 'Search users…');
        const $results = $('<div class="list-group wf-user-results d-none"></div>');
        let timer = null;
        let seq = 0;
        const search = function () {
            const term = $.trim($input.val());
            const mine = ++seq;
            if (term.length < 2) {
                $results.addClass('d-none').empty();
                return;
            }
            ctx.lookups.users(term).then(function (res) {
                if (mine !== seq) {
                    return; // a newer search is running
                }
                const users = res.data || [];
                $results.empty().removeClass('d-none');
                if (!users.length) {
                    $results.append($('<div class="list-group-item small text-muted"></div>').text('No active user matches "' + term + '".'));
                    return;
                }
                users.forEach(function (u) {
                    const $item = $('<button type="button" class="list-group-item list-group-item-action py-1"></button>')
                        .append($('<div class="small fw-semibold"></div>').text(u.displayName))
                        .append($('<div class="wf-item-key"></div>').text(u.email || u.userId));
                    $item.on('click', function () {
                        write(function (a) { a.userId = u.userId; a.userName = u.displayName; }, true);
                    });
                    $results.append($item);
                });
            }, function () {
                $results.empty().removeClass('d-none').append($('<div class="list-group-item small text-danger"></div>').text('Users could not be loaded.'));
            });
        };
        $input.on('input', function () {
            clearTimeout(timer);
            timer = setTimeout(search, 250);
        });
        return $wrap.append($input, $results);
    }

    function slaField(value, write) {
        return group('SLA (hours, optional)', textInput(value, write, { type: 'number', min: 0, placeholder: 'No deadline' }),
            'When it passes nothing moves by itself: the task shows as overdue and reminders go to the officer(s). '
            + 'To move it on, an officer still has to act.', 'sla');
    }

    /** Says the workflow's "Form for field lists" is not set, with a link to the workflow settings where it is. */
    function noFieldForm(ctx) {
        const $note = $('<div class="wf-empty"></div>').text('Set the "Form for field lists" in the workflow settings to list the form\'s fields. ');
        if (ctx.openWorkflowSettings) {
            $note.append(button('Open workflow settings', 'btn-link btn-sm p-0 align-baseline', function () { ctx.openWorkflowSettings(); }));
        }
        return $note;
    }

    function fieldsPicker(ctx, selected, write) {
        const $holder = $('<div></div>');
        if (!ctx.fieldFormId()) {
            return $holder.append(noFieldForm(ctx));
        }
        $holder.append($('<div class="wf-empty"></div>').text('Loading fields…'));
        ctx.lookups.fields().then(function (fields) {
            $holder.empty().append(checkList(fields.map(function (f) {
                return { value: f.name, text: (f.title || f.name) + (f.filledLater ? ' (filled later)' : '') };
            }), selected, write, 'This form has no fields.'));
        });
        return $holder;
    }

    /**
     * The applicant's mobile, email and name as questions of the application form (Notify step: forms filled by a VLE
     * or an officer for a citizen), and whether the filing account's contact is used too (applicantContact).
     */
    function applicantContactEditor(ctx, p, write) {
        const $wrap = $('<div class="wf-applicant-contact"></div>');
        if (!ctx.fieldFormId()) {
            return $wrap.append(noFieldForm(ctx));
        }
        const $rows = $('<div></div>').append($('<div class="wf-empty"></div>').text('Loading fields…')).appendTo($wrap);
        const picker = function (fields, key, label) {
            const items = [{ value: '', text: label + ': the account’s' }].concat(fields.map(function (f) {
                return { value: f.name, text: (f.title || f.name) + (f.title && f.title !== f.name ? ' (' + f.name + ')' : '') };
            }));
            if (p[key] && !fields.some(function (f) { return f.name === p[key]; })) {
                items.push({ value: p[key], text: p[key] + ' (not in the form)' });
            }
            return $('<div class="mb-1"></div>').append(
                $('<div class="form-text mt-0"></div>').text(label),
                selectInput(items, p[key] || '', function (value) {
                    write(function (params) {
                        if (value) { params[key] = value; } else { delete params[key]; }
                        if (!params.applicantMobileField && !params.applicantEmailField) { delete params.applicantContact; }
                    }, true);
                }));
        };
        ctx.lookups.fields().then(function (fields) {
            const plain = (fields || []).filter(function (f) { return !(f.columns && f.columns.length); });
            $rows.empty().append(
                picker(plain, 'applicantMobileField', 'Mobile number'),
                picker(plain, 'applicantEmailField', 'Email'),
                picker(plain, 'applicantNameField', 'Name ({name}, {applicant})'));
            if (p.applicantMobileField || p.applicantEmailField) {
                $rows.append($('<div class="mb-1"></div>').append(
                    $('<div class="form-text mt-0"></div>').text('The filing account’s own mobile / email'),
                    selectInput([
                        { value: '', text: 'Only where the form has none (the form’s first)' },
                        { value: 'formOnly', text: 'Never (e.g. not the VLE’s or officer’s own number)' },
                        { value: 'both', text: 'Also (the form’s and the account’s)' }
                    ], p.applicantContact || '', function (value) {
                        write(function (params) { if (value) { params.applicantContact = value; } else { delete params.applicantContact; } });
                    })));
            }
            $rows.find('select').prop('disabled', !!ctx.readOnly);
        }, function () { $rows.empty().append($('<div class="wf-empty"></div>').text('The form’s questions could not be loaded.')); });
        return $wrap;
    }

    /**
     * Date questions (inputType date / datetime-local) of the application form ("data.<name>") and of the report forms
     * this workflow's steps use ("reports.<formId>.<name>", e.g. notice dates RC records).
     */
    function dateFieldsPicker(ctx, selected, write) {
        const $holder = $('<div></div>').append($('<div class="wf-empty"></div>').text('Loading fields…'));
        const isDate = function (f) { return /^date/i.test(f.inputType || ''); };
        Promise.all([
            ctx.fieldFormId() ? ctx.lookups.fields() : Promise.resolve([]),
            ctx.lookups.reportFields ? ctx.lookups.reportFields() : Promise.resolve([])
        ]).then(function (res) {
            const dates = res[0].filter(isDate).map(function (f) {
                return { value: 'data.' + f.name, text: f.title || f.name };
            }).concat(res[1].filter(isDate).map(function (f) { return { value: f.path, text: f.title }; }));
            (selected || []).forEach(function (path) {
                if (!dates.some(function (d) { return d.value === path; })) { dates.push({ value: path, text: path + ' (not a date field of the form)' }); }
            });
            $holder.empty().append(checkList(dates, selected, write,
                'No date questions (a Single-Line Input with input type Date) in the application form or in the report forms of this workflow\'s steps.'));
        });
        return $holder;
    }

    // ------------------------------------------------------------------ review actions

    /**
     * Cards the user expanded, per step ("nodeId:key"), so they stay open while the drawer re-renders. A new action
     * opens expanded; the others show one summary line each, so a step with many actions stays readable.
     */
    const expanded = {};

    function cardKey(ctx, key) {
        return ctx.node.id + ':' + key;
    }

    /** Where an action leads, for its summary line: the arrow's target, or what the engine does. */
    function actionRoute(ctx, action) {
        const kind = action.kind || 'wired';
        const target = ctx.targetOf ? ctx.targetOf(action.key) : null;
        if (kind === 'wired') {
            const step = ctx.stepOf ? ctx.stepOf(action.key) : target;
            return !target ? '→ (draw its arrow)'
                : step && step.id !== target.id ? '→ ' + target.name + ' → ' + step.name : '→ ' + target.name;
        }
        if (kind === 'openPage') {
            return '↗ ' + (action.pageUrl || 'page?');
        }
        return M.ACTION_KIND_SHORT[kind] + (target ? ' · also ' + target.name : '');
    }

    /** Collapsible card: a summary line (label, where it goes, delete) and, when open, the settings. */
    /** move (optional): { index, count, list } moves the card's item up / down in node.params[list] (button order). */
    function collapsibleCard(ctx, key, title, meta, onDelete, move) {
        const id = cardKey(ctx, key);
        const open = !!expanded[id];
        const $card = $('<div class="wf-item-card wf-collapsible"></div>').toggleClass('is-open', open);
        const $head = $('<div class="wf-item-card-summary" role="button" tabindex="0"></div>').attr('aria-expanded', String(open));
        $head.append($('<i class="fa fa-chevron-right wf-chevron"></i>'));
        $head.append($('<div class="wf-summary-text"></div>')
            .append($('<div class="wf-summary-title"></div>').text(title || '(no label)'))
            .append($('<div class="wf-summary-meta"></div>').text(meta)));
        const $delete = button('<i class="fa fa-trash"></i>', 'btn-light btn-sm text-danger', function (e) {
            e.stopPropagation();
            onDelete();
        }).attr('title', 'Remove');
        if (move && move.count > 1) {
            [[-1, 'up', 'Move up (shown earlier)'], [1, 'down', 'Move down (shown later)']].forEach(function (m) {
                const to = move.index + m[0];
                $head.append(button('<i class="fa fa-arrow-' + m[1] + '"></i>', 'btn-light btn-sm', function (e) {
                    e.stopPropagation();
                    // Arrows on the canvas follow the button's key, so they stay connected
                    ctx.update(function (node) {
                        const items = node.params[move.list];
                        items.splice(to, 0, items.splice(move.index, 1)[0]);
                    }, { rerender: true, structural: true });
                }).attr('title', m[2]).prop('disabled', to < 0 || to >= move.count || !!ctx.readOnly));
            });
        }
        $head.append($delete);
        const $body = $('<div class="wf-item-card-body"></div>').toggleClass('d-none', !open);
        const toggle = function () {
            expanded[id] = !expanded[id];
            $card.toggleClass('is-open', expanded[id]);
            $head.attr('aria-expanded', String(expanded[id]));
            $body.toggleClass('d-none', !expanded[id]);
        };
        $head.on('click', toggle).on('keydown', function (e) {
            if (e.key === 'Enter' || e.key === ' ') {
                e.preventDefault();
                toggle();
            }
        });
        $card.append($head, $body);
        return { $card: $card, $body: $body };
    }

    /**
     * options.wiredOnly: the action always follows its arrow (Waiting Period), so no behaviour choice.
     * options.stayOnly: the action only records, the application stays (Wait for Event officer buttons).
     * options.list: the params list holding the actions (default "actions").
     */
    function actionCard(ctx, action, index, options) {
        const wiredOnly = !!(options && options.wiredOnly);
        const stayOnly = !!(options && options.stayOnly);
        const list = (options && options.list) || 'actions';
        const writeAction = function (mutate, rerender) {
            ctx.update(function (node) { mutate(node.params[list][index]); }, { rerender: !!rerender });
        };
        const kind = action.kind || (stayOnly ? 'stay' : 'wired');
        const card = collapsibleCard(ctx, action.key, action.label, actionRoute(ctx, action), function () {
            ctx.update(function (node) { node.params[list].splice(index, 1); }, { rerender: true, structural: true });
        }, { index: index, count: (ctx.node.params[list] || []).length, list: list });
        const $body = card.$body;

        $body.append(group('Button label', textInput(action.label, function (value) {
            writeAction(function (a) { a.label = value; });
            card.$card.find('.wf-summary-title').first().text(value || '(no label)');
        }, { placeholder: 'Button label' }), null, 'actionLabel'));
        $body.append($('<div class="wf-item-key mb-2"></div>').text('key: ' + action.key));

        if (stayOnly) {
            $body.append($('<div class="form-text mb-2"></div>').text('Records the remarks, its form or document and field updates; the application keeps waiting. '
                + 'An arrow from it is optional: a Notify or Update Fields step that also runs.'));
        } else if (wiredOnly) {
            $body.append($('<div class="form-text mb-2"></div>').text('Draw this action\'s arrow to the step it leads to.'));
        } else $body.append(group('Behaviour', selectInput(M.ACTION_KINDS, kind, function (value) {
            writeAction(function (a) {
                a.kind = value;
                if (value !== 'wired') { delete a.finalApproval; }
                if (value === 'applicant' || value === 'hold' || value === 'openPage') { delete a.document; }
                if (value !== 'applicant' && value !== 'hold') { delete a.pickFields; delete a.pickableFields; delete a.resubmitTo; delete a.resubmitMode; delete a.applicantMayChange; }
                if (value !== 'applicant' && value !== 'hold' && value !== 'stay') { delete a.statusCode; }
                if (value !== 'transfer') { delete a.transferTo; }
                if (value !== 'jurisdiction') { delete a.jurisdictionKind; delete a.transferLevels; }
            }, true);
        }), kind === 'wired'
            ? 'Draw this action\'s arrow to the step it leads to.'
            : kind === 'openPage' ? null
                : 'The workflow decides where it goes. Its arrow is optional (dashed): connect it to a Notify or Update Fields step to also send a message or set fields.',
        'behaviour'));

        $body.append(group('Button style', selectInput([
            { value: '', text: 'Default' }, { value: 'primary', text: 'Primary' }, { value: 'secondary', text: 'Secondary' },
            { value: 'warning', text: 'Warning' }, { value: 'danger', text: 'Danger' }
        ], action.style || '', function (value) { writeAction(function (a) { a.style = value || undefined; }); }), null, 'buttonStyle'));

        $body.append(remarksField(ctx, action, writeAction));

        // A "stay" button can be a ready-made fee waiver (ATOGRegistration.Payment), for any service
        if (kind === 'stay') {
            $body.append(waiverPresetField(action, writeAction));
        }

        // A document the officer attaches (e.g. verification report); returns and hold say what to fix in the remarks
        if (kind !== 'openPage' && kind !== 'applicant' && kind !== 'hold') {
            $body.append(documentField(ctx, action.document, writeAction));
        }

        if (kind !== 'openPage') {
            $body.append(actionFormFields(ctx, action, writeAction, ctx.node.type === 'review'));
        }

        if (kind === 'wired' && !wiredOnly) {
            $body.append(checkbox('Final approval (marks the application approved)', action.finalApproval, function (on) {
                writeAction(function (a) { a.finalApproval = on; });
            }, 'finalApproval'));
        }

        // The officer picks who acts at the step the button leads to (from that step's own eligible officers)
        if (kind === 'wired' || kind === 'chooseStep') {
            $body.append(group('Officer picks who acts next', selectInput([
                { value: '', text: 'No: the next step assigns as set' },
                { value: 'optional', text: 'Optional: may pick one of the next step\'s officers' },
                { value: 'required', text: 'Required: must pick one of the next step\'s officers' }
            ], action.pickNextOfficer || '', function (value) {
                writeAction(function (a) { a.pickNextOfficer = value || undefined; });
            }), 'For a next step assigned by role or permission (Notify / Update Fields steps on the arrow are passed through): the dialog '
                + 'lists the officers eligible there for this application (role, jurisdiction, posting) and the task goes to the one picked. '
                + 'E.g. the inspector chooses the BO. A Notify step on that arrow can tell the picked officer ("The next officer").', 'pickNextOfficer'));
        }

        // Books an officer's time (inspection date…), refused when they are booked then
        if (kind !== 'openPage' && kind !== 'pull' && kind !== 'release') {
            $body.append(appointmentFields(action, writeAction, kind));
            $body.append(externalCheckFields(ctx, action, writeAction));
        }

        if (kind === 'applicant' || kind === 'hold') {
            $body.append($('<p class="wf-empty"></p>').text(kind === 'hold'
                ? 'Like a return to the applicant, but shown as On hold. The officer writes what is needed in the remarks (always required); the applicant makes the changes and resubmits.'
                : 'The officer writes what must be corrected in the remarks (always required). Re-uploading a document is correcting its upload field.'));
            $body.append(group('The applicant may change', selectInput([
                { value: '', text: 'The form' },
                { value: 'payment', text: 'Only the payment (e.g. upload another bank receipt); the form is read-only' }
            ], action.applicantMayChange || '', function (value) {
                writeAction(function (a) {
                    a.applicantMayChange = value || undefined;
                    if (value === 'payment') { delete a.pickFields; delete a.pickableFields; }
                }, true);
            }), null, 'applicantMayChange'));
            if (action.applicantMayChange !== 'payment') {
                $body.append(checkbox('Officer ticks the fields the applicant may correct (in the action dialog)', action.pickFields, function (on) {
                    writeAction(function (a) { a.pickFields = on || undefined; if (!on) { delete a.pickableFields; } }, true);
                }, 'pickFields'));
            }
            if (action.pickFields && action.applicantMayChange !== 'payment') {
                $body.append(group('Fields offered to tick (optional)', fieldsPicker(ctx, action.pickableFields, function (fields) {
                    writeAction(function (a) { a.pickableFields = fields.length ? fields : undefined; });
                }), 'Leave all unticked to offer every field of the form. The officer chooses from these when returning.'));
            }
            const steps = ctx.nodes().filter(function (n) { return (n.type === 'review' || n.type === 'condition') && n.id !== ctx.node.id; });
            // '@start' stands for resubmitMode "start" (the workflow starts again); otherwise resubmitTo picks the step
            $body.append(group('After resubmission go to', selectInput(
                [{ value: '', text: 'Back to this step (same officer)' }].concat(steps.map(function (n) {
                    return { value: n.id, text: (n.type === 'condition' ? 'Condition: ' : '') + n.name };
                }), [{ value: '@start', text: 'Start the workflow again (as a fresh submission)' }]),
                action.resubmitMode === 'start' ? '@start' : action.resubmitTo, function (value) {
                    writeAction(function (a) {
                        a.resubmitMode = value === '@start' ? 'start' : undefined;
                        a.resubmitTo = value && value !== '@start' ? value : undefined;
                    });
                }),
                'A Condition can route the resubmitted application, e.g. by what was corrected.', 'resubmitTo'));
        }

        if (kind === 'chooseStep') {
            $body.append(group('Allowed steps', selectInput([
                { value: 'visited', text: 'Any step the application already passed through' },
                { value: 'list', text: 'Only the steps selected below' }
            ], action.allowed || 'visited', function (value) { writeAction(function (a) { a.allowed = value; }, true); }), null, 'allowedSteps'));
            if (action.allowed === 'list') {
                const steps = ctx.nodes().filter(function (n) { return n.id !== ctx.node.id && n.type !== 'applicationSubmitted'; });
                $body.append(checkList(steps.map(function (n) { return { value: n.id, text: n.name }; }), action.targets, function (targets) {
                    writeAction(function (a) { a.targets = targets; });
                }));
            }
        }

        if (kind === 'consult') {
            $body.append(group('Can be marked to', rolesList(ctx, action.allowedRoles, function (roles) {
                writeAction(function (a) { a.allowedRoles = roles; });
            }), 'The officer picks one person with these roles; it comes back to them with the remarks.', 'consultRoles'));
        }

        if (kind === 'transfer') {
            $body.append(transferTargetFields(ctx, action, writeAction));
        }

        if (kind === 'jurisdiction') {
            $body.append(transferFields(ctx, action, writeAction));
        }

        if (kind === 'openPage') {
            $body.append(pageUrlField(action.pageUrl, function (value) { writeAction(function (a) { a.pageUrl = value || undefined; }); }));
        }

        // Fees: what the button does to bank receipts waiting at this step, and whether it needs the fees settled
        if (ctx.node.type === 'review' && ctx.node.params && ctx.node.params.verifiesOfflinePayments
            && kind !== 'openPage' && kind !== 'pull' && kind !== 'release') {
            // Receipts are verified with "Verify BR"; a button decides them only when set here
            $body.append(group('Bank receipts awaiting verification', selectInput([
                { value: '', text: 'Default: leave them waiting (the officer uses Verify BR)' },
                { value: 'accept', text: 'Accept them (the fee is paid)' },
                { value: 'reject', text: 'Reject them (the applicant uploads another)' },
                { value: 'leave', text: 'Leave them waiting' }
            ], action.receiptOutcome || '', function (value) {
                writeAction(function (a) { a.receiptOutcome = value || undefined; });
            }), 'E.g. a return for a blurred document can leave a good receipt waiting, so the applicant does not upload it again.', 'receiptOutcome'));
        }
        if (kind === 'wired' || kind === 'chooseStep' || kind === 'stay') {
            $body.append(checkbox('Only when the fees are settled (no bank receipt awaiting verification or not accepted)', action.requirePaidFees, function (on) {
                writeAction(function (a) { a.requirePaidFees = on || undefined; });
            }, 'requirePaidFees'));
            if (ctx.node.type === 'review' && ctx.node.params && ctx.node.params.feeAssessment) {
                $body.append(checkbox('Only when the fee is assessed at this step (its fee assessment saved)', action.requireFeeAssessment, function (on) {
                    writeAction(function (a) { a.requireFeeAssessment = on || undefined; });
                }, 'requireFeeAssessment'));
            }
        }

        // Remarks: a minimum length (e.g. 8) so "ok" is not accepted
        if (kind !== 'openPage' && action.remarksMode !== 'hidden') {
            $body.append(group('Minimum remarks length (optional)', textInput(action.remarksMinLength, function (v) {
                writeAction(function (a) { a.remarksMinLength = v ? v : undefined; });
            }, { type: 'number', min: 0, placeholder: 'e.g. 8' }), null, 'remarksMinLength'));
        }

        // A step that checks documents: buttons that need them all verified, or send back the ones marked
        if (ctx.node.type === 'review' && ctx.node.params && ctx.node.params.documentChecks) {
            if (kind === 'applicant' || kind === 'hold') {
                $body.append(checkbox('Only for re-uploads: needs a document marked, and opens just the marked documents (any return sends them)', action.returnCheckedDocuments, function (on) {
                    writeAction(function (a) { a.returnCheckedDocuments = on || undefined; });
                }, 'returnCheckedDocuments'));
            } else if (kind !== 'openPage') {
                $body.append(checkbox('Only when every document is verified', action.requireDocumentsVerified, function (on) {
                    writeAction(function (a) { a.requireDocumentsVerified = on || undefined; });
                }, 'requireDocumentsVerified'));
            }
        }

        // A one-time code the officer enters to take the action (e.g. final approval)
        if (kind !== 'openPage') {
            $body.append(otpFields(action, writeAction));
        }

        // Settings most actions never need
        const $more = moreOptions('More options', !!(action.condition || (action.setFields || []).length || action.statusCode
            || (action.custom && (action.custom.formUrl || action.custom.submitUrl || action.custom.apiUrl))));
        if (kind === 'applicant' || kind === 'hold') {
            $more.append(statusField(ctx, action.statusCode, [kind === 'hold' ? 'OnHold' : 'ReturnedToApplicant'], function (value) {
                writeAction(function (a) { a.statusCode = value; });
            }));
        } else if (kind === 'stay') {
            // E.g. "Report prepared – awaiting signed copy" after saving a report, until the officer acts again
            const waiting = stayOnly ? [ctx.node.params.waitStatus || 'UnderReview'] : ['UnderReview', 'InProgress'];
            $more.append(statusField(ctx, action.statusCode, waiting, function (value) {
                writeAction(function (a) { a.statusCode = value; });
            }));
        }
        $more.append(visibilityEditor(ctx, action.condition, conditionWriter(writeAction)));
        if (kind !== 'openPage') {
            $more.append(visibilityEditor(ctx, action.enabledWhen, function (mutate, rerender) {
                writeAction(function (a) {
                    const holder = { when: a.enabledWhen || { all: [] } };
                    mutate(holder);
                    a.enabledWhen = groupRules(holder).length ? holder.when : undefined;
                }, rerender);
            }, 'Enabled only when (optional)', 'The button is shown but disabled until every condition holds, e.g. reports.checklist.complete = true.'));
            $more.append(group('Message while disabled', textInput(action.enabledWhenMessage, function (v) {
                writeAction(function (a) { a.enabledWhenMessage = v || undefined; });
            }, { placeholder: 'e.g. Complete the inspection checklist first.' })));
        }
        $more.append(fieldUpdatesEditor(ctx, action.setFields, function (mutate, rerender) {
            writeAction(function (a) { a.setFields = a.setFields || []; mutate(a.setFields); }, rerender);
        }, 'Also set fields when taken (optional)'));
        if (kind !== 'openPage') {
            $more.append(customHandlingEditor(action.custom, customWriter(writeAction)));
        }
        $body.append($more);
        return card.$card;
    }

    /**
     * "Officers check each document": which uploads (all, or ticked), the statuses offered (one per line, "key|Label|ok"),
     * whether a problem needs remarks, and when checks are cleared (resubmission, another office).
     */
    function documentCheckFields(ctx, checks) {
        const $wrap = $('<div></div>');
        const write = function (mutate, rerender) {
            ctx.update(function (node) {
                node.params.documentChecks = node.params.documentChecks || {};
                mutate(node.params.documentChecks);
            }, { rerender: !!rerender });
        };
        $wrap.append(checkbox('Officers of this step check each uploaded document (a status and remarks)', !!checks, function (on) {
            ctx.update(function (node) { node.params.documentChecks = on ? (node.params.documentChecks || {}) : undefined; }, { rerender: true });
        }, 'documentChecks'));
        if (!checks) {
            return $wrap;
        }
        const $box = $('<div class="ps-3"></div>').appendTo($wrap);
        $box.append(group('Documents checked (optional)', fieldsPicker(ctx, checks.fields || [], function (fields) {
            write(function (c) { c.fields = fields.length ? fields : undefined; });
        }), 'Leave all unticked for every document the applicant uploaded (the form\u2019s upload questions and the documents from Configuration \u2192 Documents).'));
        const statuses = (checks.statuses || []).map(function (s) { return s.key + '|' + s.label + (s.ok ? '|ok' : ''); }).join('\n');
        $box.append(group('Statuses (optional)', textInput(statuses, function (text) {
            write(function (c) {
                const list = String(text || '').split('\n').map(function (line) { return line.split('|').map(function (x) { return x.trim(); }); })
                    .filter(function (parts) { return parts[0]; })
                    .map(function (parts) { return { key: parts[0], label: parts[1] || parts[0], ok: (parts[2] || '').toLowerCase() === 'ok' }; });
                c.statuses = list.length ? list : undefined;
            });
        }, { multiline: true, placeholder: 'verified|Verified|ok\nunclear|Not clear / unreadable\nwrong|Wrong document\ninvalid|Expired or not valid\nother|Other (see remarks)' }),
            'One per line: key|Label, with |ok for a status that means the document is fine. Empty: the five shown.'));
        $box.append(checkbox('A problem status needs remarks', checks.problemRemarksRequired !== false, function (on) {
            write(function (c) { c.problemRemarksRequired = on ? undefined : false; });
        }));
        $box.append(checkbox('Keep checks of unchanged documents after a resubmission', checks.keepOnResubmit !== false, function (on) {
            write(function (c) { c.keepOnResubmit = on ? undefined : false; });
        }, 'keepOnResubmit'));
        $box.append(checkbox('Keep checks when the application moves to another office (jurisdiction)', !!checks.keepOnTransfer, function (on) {
            write(function (c) { c.keepOnTransfer = on || undefined; });
        }));
        return $wrap;
    }

    /**
     * "Confirm with a one-time code": who sends it (a provider set up on the site: sms, email, or your own) and the
     * code's length, characters, minutes, tries and wait before another; the message may use {code}, {minutes},
     * {action}, {number} and {step}.
     */
    function otpFields(action, writeAction) {
        const $wrap = $('<div></div>');
        const otp = action.otp;
        $wrap.append(checkbox('Confirm with a one-time code (OTP) sent to the officer', !!otp, function (on) {
            writeAction(function (a) { a.otp = on ? (a.otp || {}) : undefined; }, true);
        }, 'otp'));
        if (!otp) {
            return $wrap;
        }
        const set = function (name, value) {
            writeAction(function (a) {
                a.otp = a.otp || {};
                if (value === '' || value === null || value === undefined) { delete a.otp[name]; } else { a.otp[name] = value; }
            });
        };
        const listId = 'wfOtpChannels';
        if (!document.getElementById(listId)) {
            $('body').append($('<datalist></datalist>').attr('id', listId)
                .append('<option value="sms">SMS to the mobile number</option>', '<option value="email">E-mail</option>',
                    '<option value="fixed">Fixed test code</option>', '<option value="log">Log only (development)</option>'));
        }
        const $grid = $('<div class="row g-2 ps-3"></div>');
        const cell = function ($group) { return $('<div class="col-6"></div>').append($group); };
        $grid.append(cell(group('Sent by', textInput(otp.channel, function (v) { set('channel', (v || '').trim()); }, { placeholder: 'Default (first set up)' }).attr('list', listId),
            'sms, email, or a provider your developers added.')));
        $grid.append(cell(group('Characters', selectInput([
            { value: '', text: 'Digits' }, { value: 'letters', text: 'Letters' }, { value: 'alphanumeric', text: 'Letters and digits' }
        ], otp.characters || '', function (v) { set('characters', v); }))));
        $grid.append(cell(group('Length', textInput(otp.length, function (v) { set('length', v); }, { type: 'number', min: 4, placeholder: '6' }))));
        $grid.append(cell(group('Valid for (minutes)', textInput(otp.validMinutes, function (v) { set('validMinutes', v); }, { type: 'number', min: 1, placeholder: '5' }))));
        $grid.append(cell(group('Wrong tries allowed', textInput(otp.maxAttempts, function (v) { set('maxAttempts', v); }, { type: 'number', min: 1, placeholder: '3' }))));
        $grid.append(cell(group('New code after (seconds)', textInput(otp.resendSeconds, function (v) { set('resendSeconds', v); }, { type: 'number', min: 0, placeholder: '60' }))));
        $grid.append($('<div class="col-12"></div>').append(group('Message (optional)', textInput(otp.message, function (v) { set('message', v); },
            { multiline: true, placeholder: '{code} is your OTP to {action} application {number}. It is valid for {minutes} minutes. Do not share it.' }),
            'Use {code}, {minutes}, {action}, {number} and {step}. For SMS in India, match the DLT template exactly.')));
        $grid.append($('<div class="col-12"></div>').append(group('SMS template id (optional)', textInput(otp.templateId, function (v) { set('templateId', (v || '').trim()); },
            { placeholder: 'e.g. the DLT template id' }))));
        return $wrap.append($grid);
    }

    /**
     * "Change jurisdiction" (transfer): the levels the officer may change (any, across hierarchies), who approves it
     * (nobody, officers with roles covering the application at a level, a particular user, or an approver the officer
     * picks), and whether the applicant is told.
     */
    function transferFields(ctx, action, writeAction) {
        const $wrap = $('<div></div>');
        const $levels = $('<div></div>').append($('<div class="wf-empty"></div>').text('Loading levels…'));
        ctx.lookups.jurisdictionLevels().then(function (levels) {
            const items = levels.filter(function (l) { return l.isActive; }).map(function (l) { return { value: l.code, text: l.path }; });
            $levels.empty().append(checkList(items, action.transferLevels || [], function (codes) {
                writeAction(function (a) {
                    delete a.jurisdictionKind;
                    if (codes.length) {
                        a.transferLevels = codes;
                    } else {
                        delete a.transferLevels;
                    }
                });
            }, 'No levels yet: add them under Workflows → Jurisdictions.'));
            if (!(action.transferLevels || []).length) {
                $levels.append($('<div class="form-text"></div>').text('None ticked: every level the application type\'s form asks.'));
            }
            $levels.find('input').prop('disabled', !!ctx.readOnly);
        });
        $wrap.append(group('Levels the officer may change', $levels,
            'The application stays at this step with the same status and goes to the officers of the new values. Levels under a changed one are chosen again. '
            + 'The form answers named in the application type\'s routing map are updated.', 'jurisdiction'));
        $wrap.append(checkbox('Also choose the levels above a ticked level (e.g. Location code: District → Office → Location code)',
            action.transferLevelsAbove !== false, function (checked) {
                writeAction(function (a) { if (checked) { delete a.transferLevelsAbove; } else { a.transferLevelsAbove = false; } });
            }));
        $wrap.append($('<div class="form-text mb-2"></div>').text(
            'Each dropdown lists only what is under the one above it. Unticked: only the ticked levels are offered; the levels above follow from the choice '
            + '(e.g. only Location code: a location of the office the application is at now).'));
        $wrap.append(checkbox('Also choose again the levels below that the application has (e.g. Office: its Location code too)',
            action.transferLevelsBelow !== false, function (checked) {
                writeAction(function (a) { if (checked) { delete a.transferLevelsBelow; } else { a.transferLevelsBelow = false; } });
            }));
        $wrap.append($('<div class="form-text mb-2"></div>').text(
            'Unticked: a level below a changed one is cleared, and so is its form answer.'));

        const approval = action.transferApproval || { mode: 'none' };
        const writeApproval = function (mutate, rerender) {
            writeAction(function (a) {
                a.transferApproval = a.transferApproval || { mode: 'none' };
                mutate(a.transferApproval);
                if (a.transferApproval.mode === 'none') {
                    delete a.transferApproval;
                }
            }, rerender);
        };
        $wrap.append(group('Approval', selectInput([
            { value: 'none', text: 'Not needed: the transfer happens at once' },
            { value: 'role', text: 'Officers with a role (covering the application)' },
            { value: 'user', text: 'A particular user' },
            { value: 'chosen', text: 'The officer picks the approver' }
        ], approval.mode || 'none', function (value) {
            writeApproval(function (t) {
                t.mode = value;
                if (value !== 'user') { delete t.userId; delete t.userName; }
                if (value === 'user' || value === 'none') { delete t.roles; delete t.level; }
            }, true);
        }), 'Until it is approved, the application stays where it is; the approver approves or rejects it on the application.'));

        if (approval.mode === 'role' || approval.mode === 'chosen') {
            $wrap.append(group(approval.mode === 'role' ? 'Approver roles' : 'Approvers to pick from (roles; none: any officer)',
                rolesList(ctx, approval.roles || [], function (roles) { writeApproval(function (t) { t.roles = roles; }); })));
            const $level = $('<select class="form-select form-select-sm"></select>');
            ctx.lookups.jurisdictionLevels().then(function (levels) {
                $level.append($('<option value=""></option>').text('Any (no jurisdiction)'));
                levels.forEach(function (l) { $level.append($('<option></option>').val(l.code).text(l.path)); });
                $level.val(approval.level || '').prop('disabled', !!ctx.readOnly);
            });
            $level.on('change', function () { const v = $level.val(); writeApproval(function (t) { t.level = v || undefined; }); });
            $wrap.append(group('Approver covers the application at', $level, 'e.g. Territorial Division: the DFO of the application\'s division.'));
        }
        if (approval.mode === 'user') {
            $wrap.append(group('Approver', userPicker(ctx, approval, writeApproval), 'Type part of a name, e-mail or mobile number, then pick the user.'));
        }

        $wrap.append(checkbox('Tell the applicant where the application went', action.transferNotifyApplicant !== false, function (checked) {
            writeAction(function (a) { if (checked) { delete a.transferNotifyApplicant; } else { a.transferNotifyApplicant = false; } });
        }));
        return $wrap;
    }

    /**
     * Who a transfer action may hand the task to (action.transferTo; none = the officers eligible for this step).
     * The task stays at this step; only the officer changes.
     */
    function transferTargetFields(ctx, action, writeAction) {
        const to = action.transferTo || { by: 'step' };
        const writeTo = function (mutate, rerender) {
            writeAction(function (a) {
                a.transferTo = a.transferTo || { by: 'step' };
                mutate(a.transferTo);
                if (a.transferTo.by === 'step') { delete a.transferTo; }
            }, rerender);
        };
        const $wrap = $('<div></div>');
        $wrap.append(group('Can be transferred to', selectInput([
            { value: 'step', text: 'Officers of this step (same roles, jurisdiction and posting)' },
            { value: 'role', text: 'Officers with role(s)' },
            { value: 'permission', text: 'Officers with a permission' },
            { value: 'user', text: 'A specific user' }
        ], to.by || 'step', function (value) {
            writeTo(function (t) {
                t.by = value;
                if (value !== 'role' && value !== 'permission') { delete t.roles; delete t.permission; delete t.zoneLevel; delete t.jurisdictionLevel; delete t.jurisdictionLevelName; }
                if (value !== 'user') { delete t.userId; delete t.userName; }
                if (value === 'role') { delete t.permission; }
            }, true);
        }), 'The officer picks the person in the action dialog. The application stays at this step.', 'transferTo'));

        if (to.by === 'permission') {
            $wrap.append(group('Permission', permissionSelect(ctx, to.permission, function (value) {
                writeTo(function (t) { t.permission = value || undefined; });
            })));
        }
        if (to.by === 'role' || to.by === 'permission') {
            $wrap.append(group(to.by === 'permission' ? 'Also require role (optional)' : 'Roles', rolesList(ctx, to.roles, function (roles) {
                writeTo(function (t) { t.roles = roles; });
            })));
            $wrap.append(group('Jurisdiction', jurisdictionSelect(ctx, to, writeTo),
                'Only officers mapped to the application\'s value at this level (or a value above it).'));
        }
        if (to.by === 'user') {
            $wrap.append(group('User', userPicker(ctx, to, writeTo), 'The task always goes to this person.'));
        }
        return $wrap;
    }

    /**
     * Who may reassign applications at an officer step (params.reassign; none = nobody): a supervisor hands an
     * application, pulled by an officer or still in the pool, to another officer eligible for the step.
     */
    function reassignFields(ctx, reassign, write) {
        const by = reassign ? reassign.by || 'role' : 'none';
        const $wrap = $('<div class="mt-2"></div>');
        $wrap.append(group('Who may reassign applications', selectInput([
            { value: 'none', text: 'Nobody' },
            { value: 'role', text: 'Users with role(s)' },
            { value: 'permission', text: 'Users with a permission' },
            { value: 'user', text: 'A specific user' }
        ], by, function (value) {
            write(function (r) {
                r.by = value;
                if (value !== 'role' && value !== 'permission') { delete r.roles; delete r.permission; delete r.zoneLevel; delete r.jurisdictionLevel; delete r.jurisdictionLevelName; }
                if (value !== 'user') { delete r.userId; delete r.userName; }
                if (value === 'role') { delete r.permission; }
            }, true);
        }), 'They get a "Reassign" button in the applications list and on the application, and pick an officer of this step.', 'reassign'));

        if (by === 'none') {
            return $wrap;
        }
        if (by === 'permission') {
            $wrap.append(group('Permission', permissionSelect(ctx, reassign.permission, function (value) {
                write(function (r) { r.permission = value || undefined; });
            })));
        }
        if (by === 'role' || by === 'permission') {
            $wrap.append(group(by === 'permission' ? 'Also require role (optional)' : 'Roles', rolesList(ctx, reassign.roles, function (roles) {
                write(function (r) { r.roles = roles; });
            })));
            $wrap.append(group('Jurisdiction', jurisdictionSelect(ctx, reassign, write),
                'Only users mapped to the application\'s value at this level, e.g. District for a district supervisor.'));
        }
        if (by === 'user') {
            $wrap.append(group('User', userPicker(ctx, reassign, write)));
        }
        $wrap.append(group('Reassign button text', textInput(reassign.label, function (value) {
            write(function (r) { r.label = value || undefined; });
        }, { placeholder: 'Reassign' })));
        return $wrap;
    }

    /**
     * Who may take an application back from this step's officer to their own step (params.takeBack; none = nobody),
     * e.g. a range officer from a beat officer, to return it or give it to another officer from there.
     */
    function takeBackFields(ctx, takeBack, write) {
        const by = takeBack ? takeBack.by || 'role' : 'none';
        const $wrap = $('<div class="mt-2"></div>');
        $wrap.append(group('Who may take applications back', selectInput([
            { value: 'none', text: 'Nobody' },
            { value: 'role', text: 'Users with role(s)' },
            { value: 'permission', text: 'Users with a permission' },
            { value: 'user', text: 'A specific user' }
        ], by, function (value) {
            write(function (r) {
                r.by = value;
                if (value !== 'role' && value !== 'permission') { delete r.roles; delete r.permission; delete r.zoneLevel; delete r.jurisdictionLevel; delete r.jurisdictionLevelName; }
                if (value !== 'user') { delete r.userId; delete r.userName; }
                if (value === 'role') { delete r.permission; }
            }, true);
        }), 'A supervisor gets a "Take back" button while an officer of this step has the application (or it waits in the pool): '
            + 'it comes back to the supervisor\'s step, where they return it or send it to another officer.', 'takeBack'));
        if (by === 'none') {
            return $wrap;
        }
        if (by === 'permission') {
            $wrap.append(group('Permission', permissionSelect(ctx, takeBack.permission, function (value) {
                write(function (r) { r.permission = value || undefined; });
            })));
        }
        if (by === 'role' || by === 'permission') {
            $wrap.append(group(by === 'permission' ? 'Also require role (optional)' : 'Roles', rolesList(ctx, takeBack.roles, function (roles) {
                write(function (r) { r.roles = roles; });
            })));
            $wrap.append(group('Jurisdiction', jurisdictionSelect(ctx, takeBack, write),
                'Only users mapped to the application\'s value at this level.'));
        }
        if (by === 'user') {
            $wrap.append(group('User', userPicker(ctx, takeBack, write)));
        }
        const steps = ctx.nodes().filter(function (n) { return n.type === 'review' && n.id !== ctx.node.id; });
        $wrap.append(group('Comes back to', selectInput(
            [{ value: '', text: 'The officer step that sent it here' }].concat(steps.map(function (n) { return { value: n.id, text: n.name }; })),
            takeBack.targetNodeId, function (value) { write(function (r) { r.targetNodeId = value || undefined; }); }),
            'The supervisor must work at that step; they get the application there with their remarks in the history.'));
        $wrap.append(group('Take back button text', textInput(takeBack.label, function (value) {
            write(function (r) { r.label = value || undefined; });
        }, { placeholder: 'Take back' })));
        return $wrap;
    }

    /**
     * Suggested answers of an officer form: rows of [question] = [formula], filled in while the question is empty, which
     * the officer may change. Formulas are worked out by the web application (the fee formula language).
     */
    function suggestionsEditor(ctx, formId, list, write) {
        const rows = (list || []).map(function (s) { return { field: s.field, formula: s.formula }; });
        const $wrap = $('<div class="wf-suggestions"></div>');
        const save = function () {
            const kept = rows.filter(function (r) { return r.field || r.formula; });
            write(kept.length ? kept.map(function (r) { return { field: r.field || '', formula: r.formula || '' }; }) : undefined);
        };
        const $rows = $('<div></div>').appendTo($wrap);
        let fields = [];
        const draw = function () {
            $rows.empty();
            rows.forEach(function (row, i) {
                const $row = $('<div class="d-flex gap-1 mb-1 align-items-start"></div>');
                const $field = $('<select class="form-select form-select-sm" style="max-width:40%"></select>')
                    .append($('<option value=""></option>').text('Question'));
                fields.forEach(function (f) { $field.append($('<option></option>').val(f.name).text(f.title || f.name)); });
                if (row.field && !fields.some(function (f) { return f.name === row.field; })) {
                    $field.append($('<option></option>').val(row.field).text(row.field));
                }
                $field.val(row.field || '').on('change', function () { row.field = $(this).val(); save(); });
                const $formula = $('<input class="form-control form-control-sm font-monospace" />')
                    .val(row.formula || '').attr('placeholder', 'e.g. renewal.afterGrace ? 2000 + renewal.daysLate * 10 : 2000')
                    .on('input', function () { row.formula = $(this).val(); save(); });
                const $remove = $('<button type="button" class="btn btn-sm btn-outline-danger" title="Remove"><i class="fa fa-times"></i></button>')
                    .on('click', function () { rows.splice(i, 1); save(); draw(); });
                $rows.append($row.append($field, $formula, $remove));
            });
            $rows.find('select, input, button').prop('disabled', !!ctx.readOnly);
        };
        ctx.lookups.formFieldsOf(formId).then(function (list) { fields = list; draw(); });
        draw();
        const $add = $('<button type="button" class="btn btn-sm btn-outline-secondary"><i class="fa fa-plus me-1"></i>Suggested answer</button>')
            .prop('disabled', !!ctx.readOnly)
            .on('click', function () { rows.push({ field: '', formula: '' }); draw(); });
        $wrap.append($add);
        return group('Suggested answers (optional)', $wrap,
            'Filled in while the question is empty; the officer may change them. Formulas read data.<question>, reports.<form>.<question>, '
            + 'licence.number / validTo / data.<question> (the licence renewed or changed), renewal.daysLate / monthsLate / inGrace / afterGrace / graceDays, '
            + 'with + - * / , min, max, round, if(c, a, b) and c ? a : b.', 'suggestions');
    }

    /**
     * "Start from the application's answers" for questions named differently: report question ← application question,
     * and for lists, report column ← application column (one report row per application row). Stored as
     * [{ field, source, columns: [{ field, source }] }]; questions with the same names need no mapping.
     */
    function prefillMappingsEditor(ctx, formId, list, write) {
        const rows = (list || []).map(function (m) {
            return { field: m.field || '', source: m.source || '', columns: (m.columns || []).map(function (c) { return { field: c.field || '', source: c.source || '' }; }) };
        });
        const save = function () {
            const kept = rows.filter(function (r) { return r.field || r.source; }).map(function (r) {
                const columns = r.columns.filter(function (c) { return c.field || c.source; });
                return columns.length ? { field: r.field, source: r.source, columns: columns } : { field: r.field, source: r.source };
            });
            write(kept.length ? kept : undefined);
        };
        let reportFields = [];
        let appFields = [];
        const byName = function (fields, name) { return fields.filter(function (f) { return f.name === name; })[0]; };
        const picker = function (fields, value, placeholder, onChange) {
            const $select = $('<select class="form-select form-select-sm"></select>').append($('<option value=""></option>').text(placeholder));
            fields.forEach(function (f) {
                const isList = f.columns && f.columns.length ? ' (list)' : '';
                $select.append($('<option></option>').val(f.name).text((f.title || f.name) + isList));
            });
            if (value && !byName(fields, value)) {
                $select.append($('<option></option>').val(value).text(value));
            }
            return $select.val(value || '').on('change', function () { onChange($(this).val()); });
        };
        const $wrap = $('<div class="wf-prefill-mappings"></div>');
        const $rows = $('<div></div>').appendTo($wrap);
        const draw = function () {
            $rows.empty();
            rows.forEach(function (row, i) {
                $rows.append($('<div class="d-flex gap-1 align-items-center mb-1"></div>').append(
                    picker(reportFields, row.field, 'Report question', function (v) { row.field = v; save(); draw(); }),
                    $('<i class="fa fa-arrow-left text-muted" title="gets the answer of"></i>'),
                    picker(appFields, row.source, 'Application question', function (v) { row.source = v; save(); draw(); }),
                    $('<button type="button" class="btn btn-sm btn-outline-danger" title="Remove"><i class="fa fa-times"></i></button>')
                        .on('click', function () { rows.splice(i, 1); save(); draw(); })));

                // Both lists: their columns, one report row per application row
                const report = byName(reportFields, row.field);
                const source = byName(appFields, row.source);
                if (report && source && (report.columns || []).length && (source.columns || []).length) {
                    const $columns = $('<div class="ms-4 mb-2 ps-2 border-start"></div>');
                    $columns.append($('<div class="form-text mt-0 mb-1"></div>').text('Columns named differently (cells with the same names are copied anyway):'));
                    row.columns.forEach(function (column, j) {
                        $columns.append($('<div class="d-flex gap-1 align-items-center mb-1"></div>').append(
                            picker(report.columns, column.field, 'Report column', function (v) { column.field = v; save(); }),
                            $('<i class="fa fa-arrow-left text-muted"></i>'),
                            picker(source.columns, column.source, 'Application column', function (v) { column.source = v; save(); }),
                            $('<button type="button" class="btn btn-sm btn-outline-danger" title="Remove"><i class="fa fa-times"></i></button>')
                                .on('click', function () { row.columns.splice(j, 1); save(); draw(); })));
                    });
                    $columns.append($('<button type="button" class="btn btn-sm btn-link p-0"><i class="fa fa-plus me-1"></i>Column</button>')
                        .on('click', function () { row.columns.push({ field: '', source: '' }); draw(); }));
                    $rows.append($columns);
                }
            });
            $rows.find('select, button').prop('disabled', !!ctx.readOnly);
        };
        Promise.all([ctx.lookups.formFieldsOf(formId), ctx.lookups.fields().catch(function () { return []; })]).then(function (lists) {
            reportFields = lists[0] || [];
            appFields = lists[1] || [];
            draw();
        });
        draw();
        $wrap.append($('<button type="button" class="btn btn-sm btn-outline-secondary"><i class="fa fa-plus me-1"></i>Copy another answer</button>')
            .prop('disabled', !!ctx.readOnly)
            .on('click', function () { rows.push({ field: '', source: '', columns: [] }); draw(); }));
        return group('Answers named differently (optional)', $wrap,
            'Questions with the same names are copied without this. E.g. report "Trees verified" (list) ← application "Tree details", '
            + 'column "Species" ← "Tree species".', 'prefillMappings');
    }

    /**
     * A check with an outside system run with the button (action.externalCheck: { code, required }), e.g. land records:
     * the checks are set up on the site (ExternalChecks section); what comes back goes to the history and to
     * reports.check_<code>.* for later conditions.
     */
    function externalCheckFields(ctx, action, writeAction) {
        const check = action.externalCheck || null;
        const $wrap = $('<div></div>');
        const $select = selectInput([{ value: '', text: 'Loading…' }], check ? check.code : '', function (value) {
            writeAction(function (a) { a.externalCheck = value ? $.extend({}, a.externalCheck || {}, { code: value }) : undefined; }, true);
        });
        ctx.lookups.externalChecks().then(function (res) {
            const items = (res && res.data) || [];
            $select.empty().append($('<option value=""></option>').text(items.length ? 'No check' : 'No check (none set up on this site)'));
            items.forEach(function (c) { $select.append($('<option></option>').val(c.code).text(c.name)); });
            if (check && check.code && !items.some(function (c) { return c.code === check.code; })) {
                $select.append($('<option></option>').val(check.code).text(check.code + ' (not set up on this site)'));
            }
            $select.val(check ? check.code : '').prop('disabled', !!ctx.readOnly);
        });
        $wrap.append(group('Check with an outside system first', $select,
            'E.g. the land records of the plot entered. The result is recorded in the history and read by later conditions as reports.check_<code>.<value>.', 'externalCheck'));
        if (check && check.code) {
            $wrap.append(checkbox('Refuse the action when the check fails (not found, no answer)', check.required !== false, function (on) {
                writeAction(function (a) { a.externalCheck = $.extend({}, a.externalCheck, { required: on }); });
            }));
        }
        return $wrap;
    }

    /** A button that books an officer's time (action.appointment), refused when that officer is booked then. */
    function appointmentFields(action, writeAction, kind) {
        const $wrap = $('<div></div>');
        const a = action.appointment;
        $wrap.append(checkbox('Books an officer\'s time (inspection, visit, hearing) with a check for double booking', !!a, function (on) {
            writeAction(function (x) { x.appointment = on ? (x.appointment || { label: 'Inspection' }) : undefined; }, true);
        }, 'appointment'));
        if (!a) {
            return $wrap;
        }
        const set = function (name, value, rerender) {
            writeAction(function (x) {
                x.appointment = x.appointment || {};
                if (value === '' || value === null || value === undefined) { delete x.appointment[name]; } else { x.appointment[name] = value; }
            }, rerender);
        };
        const timed = a.mode === 'dateTime';
        $wrap.append(group('What is booked', textInput(a.label, function (v) { set('label', v); }, { placeholder: 'e.g. Field inspection' })));
        $wrap.append(group('Booked for', selectInput([
            { value: 'date', text: 'A day' }, { value: 'dateTime', text: 'A date and time' }
        ], a.mode || 'date', function (v) { set('mode', v === 'date' ? undefined : v, true); })));
        if (timed) {
            $wrap.append(group('Takes (minutes)', textInput(a.durationMinutes, function (v) { set('durationMinutes', v); }, { type: 'number', min: 5, placeholder: '60' }),
                'Another booking of the officer may not overlap it.'));
        } else {
            $wrap.append(group('Bookings an officer may have a day', textInput(a.perDay, function (v) { set('perDay', v); }, { type: 'number', min: 1, placeholder: '1' })));
        }
        if (kind === 'wired' || kind === 'chooseStep') {
            $wrap.append(group('Whose time', selectInput([
                { value: 'actor', text: 'The officer pressing the button' },
                { value: 'nextOfficer', text: 'The officer picked for the next step (turn on "Officer picks who acts next")' }
            ], a.officer || 'actor', function (v) { set('officer', v === 'actor' ? undefined : v); })));
        }
        $wrap.append(checkbox('The date must be given', a.required !== false, function (on) { set('required', on ? undefined : false); }));
        $wrap.append(group('Earliest, in days from today', textInput(a.minDaysAhead, function (v) { set('minDaysAhead', v); }, { type: 'number', min: 0, placeholder: '0 (today)' })));
        $wrap.append(group('Latest, in days from today (optional)', textInput(a.maxDaysAhead, function (v) { set('maxDaysAhead', v); }, { type: 'number', min: 0, placeholder: 'Any day' })));
        $wrap.append(checkbox('Not on Saturdays or Sundays', !!a.skipWeekends, function (on) { set('skipWeekends', on || undefined); }));
        return $wrap;
    }

    /**
     * The report form asked with an action: the step's form (on the page, above the buttons: the work every decision
     * needs, e.g. the inspection report before Approve / Forward) or the action's own form (in its dialog when clicked:
     * what only this decision needs, e.g. rejection reasons). Stored as stageFormMode + formId / formTitle.
     */
    function actionFormFields(ctx, action, writeAction, allowStepForm) {
        const p = ctx.node.params;
        const mode = action.stageFormMode === 'optional' || action.stageFormMode === 'required' ? action.stageFormMode : null;
        // formId '' = own form chosen, report form not picked yet
        const source = typeof action.formId === 'string' ? 'own' : mode ? 'step' : 'none';
        const $wrap = $('<div></div>');

        const options = [{ value: 'none', text: 'No form' }];
        if ((allowStepForm && p.stageFormId) || source === 'step') {
            options.push({ value: 'step', text: 'The step\'s form' + (p.stageFormTitle ? ' (' + p.stageFormTitle + ')' : '') + ' — on the page, above the buttons' });
        }
        options.push({ value: 'own', text: 'Its own form — opens in the dialog when the button is clicked' });
        $wrap.append(group('Form with this action', selectInput(options, source, function (value) {
            writeAction(function (a) {
                if (value === 'none') {
                    delete a.stageFormMode; delete a.formId; delete a.formTitle;
                    return;
                }
                a.stageFormMode = a.stageFormMode === 'optional' ? 'optional' : 'required';
                if (value === 'step') { delete a.formId; delete a.formTitle; }
                if (value === 'own' && !a.formId) { a.formId = ''; }
            }, true);
        }), source === 'step' && !p.stageFormId ? 'The step has no form any more: pick one under "Officer fills a form at this step", or change this.'
            : 'Step\'s form: the work every decision needs, filled before Approve / Forward. Own form: what only this decision needs, '
            + 'e.g. rejection reasons or hold details.', 'actionForm'));

        if (source === 'own') {
            const $form = selectInput([{ value: '', text: 'Loading…' }], action.formId, function (value) {
                writeAction(function (a) { a.formId = value || ''; }, true);
            });
            ctx.lookups.stageForms().then(function (res) {
                const items = lookupItems(res);
                $form.empty().append($('<option value=""></option>').text(items.length ? 'Select report form' : 'No report forms yet'));
                items.forEach(function (f) { $form.append($('<option></option>').val(f.value).text(f.text)); });
                if (action.formId && !items.some(function (f) { return f.value === action.formId; })) {
                    $form.append($('<option></option>').val(action.formId).text(action.formId + ' (not a report form any more)'));
                }
                $form.val(action.formId || '');
                $form.prop('disabled', !!ctx.readOnly);
            });
            $wrap.append(group('Report form', $form, 'Build it in the Form Builder and mark it as a report form in Workflows → Report forms.'));
            $wrap.append(group('Heading in the dialog', textInput(action.formTitle, function (value) {
                writeAction(function (a) { a.formTitle = value || undefined; });
            }, { placeholder: 'e.g. Reasons for rejection (default: the form name)' })));
            // Correcting an earlier step's report: open it with its latest answers (earlier versions stay in the history)
            $wrap.append(checkbox('Start from the latest answers saved for this form (to correct an earlier report)', !!action.prefillForm, function (on) {
                writeAction(function (a) { a.prefillForm = on || undefined; });
            }, 'prefillForm'));
            $wrap.append(checkbox('Start from the application\u2019s answers (questions with the same names, e.g. one row per plot)', !!action.prefillFromApplication, function (on) {
                writeAction(function (a) {
                    a.prefillFromApplication = on || undefined;
                    if (!on) { delete a.prefillMappings; }
                }, true);
            }, 'prefillFromApplication'));
            if (action.prefillFromApplication && action.formId) {
                $wrap.append(prefillMappingsEditor(ctx, action.formId, action.prefillMappings, function (list) {
                    writeAction(function (a) { a.prefillMappings = list; });
                }));
            }
            if (action.formId) {
                $wrap.append(suggestionsEditor(ctx, action.formId, action.suggestions, function (list) {
                    writeAction(function (a) { a.suggestions = list; });
                }));
            }
            // A "stay" button that saves its form, then goes on to another button in the same dialog (two steps)
            if ((action.kind || 'wired') === 'stay') {
                const others = (p.actions || []).filter(function (a) {
                    return a.key && a.key !== action.key && a.kind !== 'openPage' && !a.thenAction;
                });
                $wrap.append(group('Then continue with (two-step dialog)', selectInput(
                    [{ value: '', text: 'Nothing — saving the form is all' }].concat(others.map(function (a) {
                        return { value: a.key, text: (a.label || a.key) + ' — opens as step 2, not shown on its own' };
                    })), action.thenAction || '', function (value) {
                        writeAction(function (a) { a.thenAction = value || undefined; });
                    }), 'E.g. "Submit verification": step 1 saves the plot-wise verification, step 2 is "Upload signed verification" '
                    + '(download first: this form, upload required, remarks). Clicked again, it opens at step 2.', 'thenAction'));
            }
        }
        if (source !== 'none') {
            $wrap.append(group('The form is', selectInput([
                { value: 'required', text: 'Required — must be filled to take this action' },
                { value: 'optional', text: 'Optional — saved if filled' }
            ], mode || 'required', function (value) {
                writeAction(function (a) { a.stageFormMode = value; });
            })));
        }
        return $wrap;
    }

    // ------------------------------------------------------------------ open page, custom code, visibility, status

    function pageUrlField(value, write) {
        return group('Page to open', textInput(value, write, { placeholder: '/Forms/Convert?applicationId={subjectId}&formid={formId}' }),
            'Your own page takes over from here. {subjectId}, {formId} and {actionKey} are filled in; the page can report back to record the action.', 'pageUrl');
    }

    /** Why remarks are always required for an action (return, hold, reject/cancel), or null. */
    function forcedRemarksReason(ctx, action) {
        if (action.kind === 'applicant' || action.kind === 'hold') {
            return 'Always required when returning to the applicant or putting on hold.';
        }
        if ((action.kind || 'wired') === 'wired' && ctx.targetOf) {
            const target = ctx.stepOf ? ctx.stepOf(action.key) : ctx.targetOf(action.key);
            const outcome = target && target.type === 'end' ? ((target.params || {}).outcome || 'Completed') : null;
            if (outcome === 'Rejected' || outcome === 'Cancelled') {
                return 'Always required: this action leads to an End that rejects or cancels the application.';
            }
        }
        return null;
    }

    /** Remarks: hidden, optional or required (older workflows: "remarks: true" means required). */
    function remarksField(ctx, action, writeAction) {
        if (action.kind === 'openPage') {
            return checkbox('Remarks required when the page reports back', action.remarks, function (on) {
                writeAction(function (a) { a.remarks = on || undefined; });
            });
        }
        const forced = forcedRemarksReason(ctx, action);
        const current = forced ? 'required' : (action.remarksMode || (action.remarks ? 'required' : 'optional'));
        const $select = selectInput([
            { value: 'optional', text: 'Optional' }, { value: 'required', text: 'Required' }, { value: 'hidden', text: 'Not asked' }
        ], current, function (value) {
            writeAction(function (a) { a.remarksMode = value; delete a.remarks; });
        });
        if (forced) {
            $select.prop('disabled', true);
        }
        return group('Remarks', $select, forced || 'E.g. optional for approval, required for anything that needs a reason.', 'remarks');
    }

    /**
     * Document the officer attaches with the action (e.g. verification report): not asked, optional or required.
     * Optionally a saved report offered above the upload box, to download, sign and upload back (document.reportFormId).
     */
    function documentField(ctx, document, writeAction) {
        document = document || {};
        const $wrap = $('<div></div>');
        $wrap.append(group('Document upload', selectInput([
            { value: 'hidden', text: 'Not asked' }, { value: 'optional', text: 'Optional' }, { value: 'required', text: 'Required' }
        ], document.mode || 'hidden', function (value) {
            writeAction(function (a) {
                if (value === 'hidden') {
                    delete a.document;
                } else {
                    a.document = a.document || {};
                    a.document.mode = value;
                }
            }, true);
        }), 'PDF, JPG or PNG up to 10 MB, kept with the action in the history.', 'document'));
        if (document.mode === 'optional' || document.mode === 'required') {
            $wrap.append(group('Document label', textInput(document.label, function (value) {
                writeAction(function (a) { a.document = a.document || { mode: 'optional' }; a.document.label = value || undefined; });
            }, { placeholder: 'e.g. Signed verification report' })));
            // The report to sign: its latest saved copy (this step's or an earlier one's) is downloaded in the dialog
            const $report = selectInput([{ value: '', text: 'Loading…' }], document.reportFormId, function (value) {
                writeAction(function (a) { a.document = a.document || { mode: 'optional' }; a.document.reportFormId = value || undefined; });
            });
            ctx.lookups.stageForms().then(function (res) {
                const items = lookupItems(res);
                $report.empty().append($('<option value=""></option>').text('None'));
                items.forEach(function (f) { $report.append($('<option></option>').val(f.value).text(f.text)); });
                if (document.reportFormId && !items.some(function (f) { return f.value === document.reportFormId; })) {
                    $report.append($('<option></option>').val(document.reportFormId).text(document.reportFormId + ' (not a report form any more)'));
                }
                $report.val(document.reportFormId || '');
                $report.prop('disabled', !!ctx.readOnly);
            });
            $wrap.append(group('Download first (to sign and upload)', $report,
                'Optional. The latest saved copy of this report on the application is offered as a PDF above the upload box, '
                + 'e.g. the plot-wise verification saved at an earlier button or step. The button stays disabled until it is saved.',
                'documentReport'));
        }
        return $wrap;
    }

    /**
     * Optional addresses of your own code for a dialog action (docs/workflow_custom_actions.md): a Web GET that returns
     * the dialog form, a Web POST the dialog posts to, and an API endpoint the workflow request goes to.
     */
    function customHandlingEditor(custom, write) {
        custom = custom || {};
        const $details = $('<details class="wf-custom-handling mb-2"></details>');
        $details.append($('<summary class="small fw-semibold"></summary>').text('Custom code (developers)'));
        const tipped = tip('customCode');
        if (tipped) {
            $details.children('summary').append(tipped.$button.addClass('ms-1'));
            $details.append(tipped.$box);
        }
        if (custom.formUrl || custom.submitUrl || custom.apiUrl) {
            $details.attr('open', 'open');
        }
        const field = function (name, label, placeholder, help) {
            $details.append(group(label, textInput(custom[name], function (value) {
                write(function (c) { c[name] = value ? value.trim() : undefined; });
            }, { placeholder: placeholder }), help));
        };
        field('formUrl', 'Dialog form (Web GET)', '/Inspection/ApproveForm',
            'Optional. Returns the dialog form instead of the built-in one; receives subjectId, actionKey, mode and formId.');
        field('submitUrl', 'Submit to (Web POST)', '/Inspection/Approve',
            'Optional. The built-in dialog posts here instead of WorkflowTasks/SubmitAction.');
        field('apiUrl', 'API endpoint (POST)', 'api/inspection/approve',
            'Optional. The workflow request goes here; the built-in workflow endpoint then refuses this action.');
        return $details;
    }

    /** Writes an action's custom addresses, dropping the object when all are empty. */
    function customWriter(writeTarget) {
        return function (mutate) {
            writeTarget(function (target) {
                target.custom = target.custom || {};
                mutate(target.custom);
                if (!target.custom.formUrl && !target.custom.submitUrl && !target.custom.apiUrl) {
                    delete target.custom;
                }
            });
        };
    }

    /** Writes an action's condition through a { when } holder so the case rule editor can be reused. */
    function conditionWriter(writeAction) {
        return function (mutate, rerender) {
            writeAction(function (a) {
                const holder = { when: a.condition || { all: [] } };
                mutate(holder);
                a.condition = groupRules(holder).length ? holder.when : undefined;
            }, rerender);
        };
    }

    /** "Show only when" rules for an action button (all must hold); title and help can be replaced for other uses. */
    function visibilityEditor(ctx, condition, write, title, help) {
        const holder = { when: condition || { all: [] } };
        const rules = groupRules(holder);
        const $rules = $('<div></div>');
        const render = function (fields) {
            // E.g. enabled when the report is submitted OR the officer is the district head
            if (rules.length > 1) {
                $rules.append(selectInput([
                    { value: 'all', text: 'All conditions (AND)' }, { value: 'any', text: 'Any condition (OR)' }
                ], holder.when.any ? 'any' : 'all', function (value) {
                    write(function (h) {
                        const all = groupRules(h);
                        h.when = value === 'any' ? { any: all } : { all: all };
                    }, true);
                }).addClass('mb-1'));
            }
            rules.forEach(function (_, i) { $rules.append(ruleRow(ctx, rules, i, write, fields)); });
            $rules.append(button('<i class="fa fa-plus me-1"></i>Condition', 'btn-link btn-sm p-0', function () {
                write(function (h) { groupRules(h).push({ field: '', op: 'eq', value: '' }); }, true);
            }));
            // Rendered after renderNode disabled the drawer, so read-only is applied here
            $rules.find('input, select, button').prop('disabled', !!ctx.readOnly);
        };
        ctx.lookups.fields().then(render, function () { render([]); });
        return group(title || 'Show only when (optional)', $rules,
            help || 'All (or any) conditions must hold, e.g. subject.formName = Form B. Leave empty to always show the button.', title ? 'doneWhen' : 'showWhen');
    }

    /**
     * Optional custom status (Admin → Workflows → Statuses) shown with the given workflow statuses.
     * Built-in statuses are the default, so only custom ones that fit are listed; a service's own status is used only
     * for applications of that type.
     */
    function statusField(ctx, value, workflowStatuses, write) {
        const $holder = $('<div></div>').append($('<div class="wf-empty"></div>').text('Loading…'));
        const $group = group('Application status shown (optional)', $holder, null, 'statusShown');
        ctx.lookups.statuses().then(function (res) {
            const all = res.data || [];
            const options = all.filter(function (s) {
                return !s.isSystem && workflowStatuses.indexOf(s.categoryKey) >= 0;
            });
            $holder.empty();
            // Nothing to choose: the built-in status is used, so say how to get your own name instead of an empty list
            if (!options.length && !value) {
                $holder.append($('<div class="wf-empty"></div>').text('Built-in status (' + workflowStatuses.map(statusName).join(' / ') + '). '
                    + 'To show your own name, e.g. "Pending with DSWO", add a status in Workflows → Statuses with "Shown for" = '
                    + workflowStatuses.map(statusName).join(' or ') + '.'));
                return;
            }
            const $select = selectInput([{ value: '', text: 'Built-in status (' + workflowStatuses.map(statusName).join(' / ') + ')' }], '', function (v) {
                write(v ? parseInt(v, 10) : undefined);
            });
            options.forEach(function (s) {
                $select.append($('<option></option>').val(s.id).text(s.name + (s.serviceName ? ' — ' + s.serviceName + ' only' : '')));
            });
            if (value && !options.some(function (s) { return s.id === value; })) {
                const chosen = all.filter(function (s) { return s.id === value; })[0];
                $select.append($('<option></option>').val(value).text((chosen ? chosen.name : '#' + value) + ' (does not fit this outcome)'));
            }
            $select.val(value ? String(value) : '');
            $select.prop('disabled', !!ctx.readOnly);
            $holder.append($select, $('<div class="form-text"></div>').text('Optional: the name applicants and officers see instead of the built-in one.'));
        }, function () {
            $holder.empty().append($('<div class="wf-empty"></div>').text('Statuses could not be loaded.'));
        });
        return $group;
    }

    /** Readable name of an engine status key, e.g. UnderReview → Under review. */
    function statusName(key) {
        const known = { ReturnedToApplicant: 'Returned for correction', ApprovedPaymentPending: 'Approved – payment pending', GenerationPending: 'Approved – certificate pending', PendingWithApplicant: 'Pending with applicant' };
        return known[key] || key.replace(/([a-z])([A-Z])/g, '$1 $2').replace(/ ([A-Z])/g, function (m) { return m.toLowerCase(); });
    }

    /** A collapsed "More options" box for settings most steps never need. */
    function moreOptions(title, open) {
        const $details = $('<details class="wf-more mb-2"></details>');
        $details.append($('<summary class="small fw-semibold"></summary>').text(title || 'More options'));
        if (open) {
            $details.attr('open', 'open');
        }
        return $details;
    }

    /**
     * One after-end action of an End step: either a status change (reject/cancel, remarks required) or a page of
     * your own that takes over (e.g. convert to another form), plus who may use it and when it is shown.
     */
    function endActionCard(ctx, action, index) {
        const writeAction = function (mutate, rerender) {
            ctx.update(function (node) { mutate(node.params.afterEndActions[index]); }, { rerender: !!rerender });
        };
        const opensPage = action.behaviour === 'openPage';
        const edits = action.behaviour === 'edit';
        const issues = action.behaviour === 'issue';
        const behaviour = M.END_ACTION_BEHAVIOURS.filter(function (b) { return b.value === (action.behaviour || 'status'); })[0];
        const card = collapsibleCard(ctx, 'end:' + action.key, action.label,
            action.behaviour === 'reopen' ? 'Reopens at a step' : issues ? 'Issues the licence / documents (key ' + action.key + ')'
                : edits ? 'Edits ' + (action.editableFields || []).length + ' question(s)'
                : opensPage ? '↗ ' + (action.pageUrl || 'page?') : 'Sets ' + (action.outcome || 'Rejected'),
            function () { ctx.update(function (node) { node.params.afterEndActions.splice(index, 1); }, { rerender: true }); },
            { index: index, count: (ctx.node.params.afterEndActions || []).length, list: 'afterEndActions' });
        const $card = card.$body;
        $card.append(group('Button label', textInput(action.label, function (value) {
            writeAction(function (a) { a.label = value; });
            card.$card.find('.wf-summary-title').first().text(value || '(no label)');
        }, { placeholder: 'Button label' })));
        $card.append($('<div class="wf-item-key mb-2"></div>').text('key: ' + action.key + (behaviour ? '' : ' · unknown behaviour')));

        $card.append(group('Behaviour', selectInput(M.END_ACTION_BEHAVIOURS, action.behaviour || 'status', function (value) {
            writeAction(function (a) {
                a.behaviour = value;
                a.style = value === 'openPage' || value === 'edit' || value === 'issue' ? 'primary' : value === 'reopen' ? 'warning' : 'danger';
                if (value !== 'edit') { delete a.editableFields; delete a.refreshDocuments; }
            }, true);
        })));

        if (action.behaviour === 'reopen') {
            const steps = ctx.nodes().filter(function (n) { return n.type === 'review' || n.type === 'generateDocument'; });
            $card.append(group('Goes back to', selectInput(
                [{ value: '', text: 'The step that finished it (same officer)' }].concat(steps.map(function (n) { return { value: n.id, text: n.name }; })),
                action.targetNodeId, function (value) { writeAction(function (a) { a.targetNodeId = value || undefined; }); }),
                'Undo of a reject (or approval): remarks are required and any approval is revoked.'));
        } else if (issues) {
            $card.append($('<p class="wf-empty"></p>').text('Records the licence, or issues a document, whose rule (Admin → Licences → Rules or Documents) '
                + 'is "When a workflow button is taken" with the key ' + action.key + '. Nothing else changes; the button is offered '
                + 'until it is used once. Remarks are optional.'));
            $card.append(statusField(ctx, action.statusCode, [ctx.node.params.outcome || 'Approved'], function (value) {
                writeAction(function (a) { a.statusCode = value; });
            }));
        } else if (edits) {
            $card.append(group('Questions that may be changed', fieldsPicker(ctx, action.editableFields, function (fields) {
                writeAction(function (a) { a.editableFields = fields.length ? fields : undefined; });
            }), 'The application\'s form opens with only these questions open; every other answer is kept as it was. Each change '
                + '(old → new) and the officer are recorded in the history.', 'editAfterEnd'));
            $card.append(checkbox('The issued licence and documents print the changed answers too (same number and validity)', !!action.refreshDocuments, function (on) {
                writeAction(function (a) { a.refreshDocuments = on || undefined; });
            }));
        } else if (opensPage) {
            $card.append(pageUrlField(action.pageUrl, function (value) { writeAction(function (a) { a.pageUrl = value || undefined; }); }));
            $card.append(checkbox('Remarks required when the page reports back', action.remarks, function (on) {
                writeAction(function (a) { a.remarks = on || undefined; });
            }));
            $card.append(statusField(ctx, action.statusCode, [ctx.node.params.outcome || 'Approved'], function (value) {
                writeAction(function (a) { a.statusCode = value; });
            }));
        } else {
            $card.append(group('Sets status to', selectInput(M.END_ACTION_OUTCOMES, action.outcome || 'Rejected', function (value) {
                writeAction(function (a) { a.outcome = value; }, true);
            }), 'Remarks are required and the approval is revoked.'));
            $card.append(statusField(ctx, action.statusCode, [action.outcome || 'Rejected'], function (value) {
                writeAction(function (a) { a.statusCode = value; });
            }));
        }

        // Lookups load after renderNode disabled the drawer, so read-only is applied to them here
        const $roles = $('<div></div>').append($('<div class="wf-empty"></div>').text('Loading roles…'));
        ctx.lookups.roles().then(function (res) {
            $roles.empty().append(checkList(lookupItems(res), action.roles, function (roles) {
                writeAction(function (a) { a.roles = roles; });
            }));
            $roles.find('input').prop('disabled', !!ctx.readOnly);
        });
        $card.append(group('Allowed roles', $roles, 'Users with any of these roles may use the action.'));

        const $permission = selectInput([{ value: '', text: 'Loading…' }], action.permission, function (value) {
            writeAction(function (a) { a.permission = value || undefined; });
        });
        ctx.lookups.permissions().then(function (res) {
            $permission.empty().append($('<option value=""></option>').text('No permission needed'));
            lookupItems(res).forEach(function (x) { $permission.append($('<option></option>').val(x.value).text(x.value)); });
            $permission.val(action.permission || '');
        });
        $card.append(group('Permission', $permission, 'Optional. Together with roles, users need both.'));

        if (!opensPage) {
            $card.append(group('Confirmation message', textInput(action.confirmMessage, function (value) {
                writeAction(function (a) { a.confirmMessage = value || undefined; });
            }, { placeholder: 'Optional' })));
            $card.append(documentField(ctx, action.document, writeAction));
            $card.append(customHandlingEditor(action.custom, customWriter(writeAction)));
        }
        $card.append(visibilityEditor(ctx, action.condition, conditionWriter(writeAction)));
        $card.append(fieldUpdatesEditor(ctx, action.setFields, function (mutate, rerender) {
            writeAction(function (a) { a.setFields = a.setFields || []; mutate(a.setFields); }, rerender);
        }, 'Also set fields when taken (optional)'));
        return card.$card;
    }

    /** Ready-made custom handling for "stay" buttons: waive charges of a fee, or take a waiver back. */
    const WAIVER_FORM = '/Payments/WaiverForm', WAIVER_SUBMIT = '/Payments/SubmitWaiver', WAIVER_API = 'api/payments/waivers/action';

    function waiverPresetOf(action) {
        const c = action.custom || {};
        if (!c.formUrl || c.formUrl.indexOf(WAIVER_FORM) !== 0) {
            return { mode: '', purpose: '' };
        }
        const query = c.formUrl.split('?')[1] || '';
        const values = {};
        query.split('&').forEach(function (pair) {
            const parts = pair.split('=');
            if (parts[0]) { values[decodeURIComponent(parts[0])] = decodeURIComponent(parts[1] || ''); }
        });
        return { mode: values.revoke === 'true' ? 'revoke' : 'waive', purpose: values.purpose || '' };
    }

    function waiverPresetField(action, writeAction) {
        const preset = waiverPresetOf(action);
        const $wrap = $('<div></div>');
        const apply = function (mode, purpose) {
            writeAction(function (a) {
                if (!mode) {
                    if (waiverPresetOf(a).mode) { delete a.custom; }
                    return;
                }
                const fee = (purpose || 'payment').trim().toLowerCase();
                a.custom = {
                    formUrl: WAIVER_FORM + '?purpose=' + encodeURIComponent(fee) + (mode === 'revoke' ? '&revoke=true' : ''),
                    submitUrl: WAIVER_SUBMIT,
                    apiUrl: WAIVER_API
                };
                if (mode === 'waive') { a.remarksMode = 'required'; delete a.remarks; }
            }, true);
        };
        $wrap.append(group('Ready-made', selectInput([
            { value: '', text: 'None: the button only records' },
            { value: 'waive', text: 'Waive charges of a fee (lines set as "can be waived")' },
            { value: 'revoke', text: 'Take back a waiver of a fee' }
        ], preset.mode, function (value) { apply(value, preset.purpose); }),
        'The dialog lists the fee\'s lines that can be waived (Payments → Fees); the remarks are the order reference. '
            + 'A challan for the old amount is cancelled. Who may press it is this step\'s (or the wait\'s officers\') rule.', 'waiverPreset'));
        if (preset.mode) {
            $wrap.append(group('Fee (payment purpose)', textInput(preset.purpose, function (value) {
                apply(preset.mode, value);
            }, { placeholder: 'licence-fee' }), 'The fee\'s purpose, e.g. the event key of the payment wait.'));
        }
        return $wrap;
    }

    function addActionButton(ctx, list, kind) {
        list = list || 'actions';
        return button('<i class="fa fa-plus me-1"></i>Add action', 'btn-outline-primary w-100', function () {
            ctx.update(function (node) {
                const actions = node.params[list] = node.params[list] || [];
                const keys = actions.map(function (a) { return a.key; });
                const key = M.uniqueKey('action', keys);
                expanded[cardKey(ctx, key)] = true;
                actions.push({ key: key, kind: kind || 'wired', label: kind === 'stay' ? 'Add note' : 'New action' });
            }, { rerender: true, structural: true });
        });
    }

    // ------------------------------------------------------------------ condition cases

    const OPERATORS = [
        { value: 'eq', text: '=' }, { value: 'neq', text: '≠' }, { value: 'gt', text: '>' }, { value: 'gte', text: '≥' },
        { value: 'lt', text: '<' }, { value: 'lte', text: '≤' }, { value: 'contains', text: 'contains' },
        { value: 'in', text: 'in list' }, { value: 'notIn', text: 'not in list' },
        { value: 'empty', text: 'is empty' }, { value: 'notEmpty', text: 'has a value' }
    ];

    /** Values a condition can test besides the form's answers. */
    const RULE_VALUES = [
        {
            label: 'Application', items: [
                { value: 'subject.formName', text: 'Form name' }, { value: 'subject.isConverted', text: 'Converted (yes / no)' },
                { value: 'subject.status', text: 'Application status' }, { value: 'subject.districtId', text: 'District (id)' },
                { value: 'subject.blockId', text: 'Block (id)' }, { value: 'subject.gpuId', text: 'GPU (id)' },
                { value: 'subject.applicantUserId', text: 'The applicant (user id), e.g. for employee-level rules' }
            ]
        },
        {
            // The applicant's primary posting (Workflows → Organisation): codes of the unit and designation
            label: 'Applicant\'s posting', items: [
                { value: 'applicant.unit', text: 'Department / section (code)' },
                { value: 'applicant.parentUnit', text: 'Unit above the applicant\'s (code)' },
                { value: 'applicant.designation', text: 'Designation (code)' },
                { value: 'applicant.designationLevel', text: 'Designation level (number)' }
            ]
        },
        {
            label: 'Workflow', items: [
                { value: 'instance.isApproved', text: 'Approved (yes / no)' }, { value: 'instance.status', text: 'Workflow status' },
                { value: 'events.payment', text: 'Payment received (event "payment")' }
            ]
        }
    ];

    /** Question types whose answer is a list: rows (dynamic panel, matrices), chosen answers or files. */
    const LIST_QUESTIONS = ['paneldynamic', 'matrixdynamic', 'matrixdropdown', 'matrix', 'checkbox', 'tagbox', 'file', 'ranking', 'imagepicker'];
    const COLUMN_MEASURES = ['sum', 'min', 'max', 'avg', 'anyRow', 'everyRow'];
    const ROW_MEASURES = ['anyRow', 'everyRow'];

    /** The questions of each row; a simple matrix's columns are its answers, not questions. */
    function rowColumns(question) {
        return question && question.type !== 'matrix' ? question.columns || [] : [];
    }

    /** What a rule can compare of a list question, e.g. its number of rows or a column's total. */
    function measuresOf(question) {
        const columns = rowColumns(question);
        const rows = columns.length || question.type === 'matrix';
        const count = question.type === 'file' ? 'Number of files' : question.type === 'matrix' ? 'Number of rows answered'
            : rows ? 'Number of rows' : 'Number of answers chosen';
        const items = [{ value: '', text: rows ? 'The answer itself' : 'The answer itself (= means "includes")' }, { value: 'count', text: count }];
        if (columns.length) {
            items.push({ value: 'sum', text: 'Total of a column' }, { value: 'min', text: 'Smallest of a column' },
                { value: 'max', text: 'Largest of a column' }, { value: 'avg', text: 'Average of a column' },
                { value: 'anyRow', text: 'Any row: a column' }, { value: 'everyRow', text: 'Every row: a column' });
        } else if (question.type === 'matrix') {
            items.push({ value: 'anyRow', text: 'Any row\'s answer' }, { value: 'everyRow', text: 'Every row\'s answer' });
        }
        return items;
    }

    /** Answers a question offers (its choices, yes / no), or a simple matrix's columns. */
    function choicesOf(question) {
        if (!question) { return []; }
        if (question.type === 'matrix') {
            return (question.columns || []).map(function (c) { return { value: c.name, text: c.title || c.name }; });
        }
        return question.choices && question.choices.length ? question.choices
            : question.type === 'boolean' ? [{ value: 'true', text: 'Yes' }, { value: 'false', text: 'No' }] : [];
    }

    /**
     * The question (or matrix cell) a path stands for: data.<name>, a matrix row data.<name>.<row> or a cell
     * data.<name>.<row>.<column>; report form fields by their path.
     */
    function questionAt(fields, reportFields, path) {
        if (!path) { return null; }
        const report = (reportFields || []).filter(function (f) { return f.path === path; })[0];
        if (report) { return report; }
        const parts = path.split('.');
        if (parts[0] !== 'data' || parts.length < 2) { return null; }
        const question = fields.filter(function (f) { return f.name === parts[1]; })[0];
        if (!question || parts.length === 2) { return question || null; }
        if (question.type === 'matrix' && parts.length === 3) {
            return { name: path, type: 'radiogroup', choices: choicesOf(question) };
        }
        if (question.type === 'matrixdropdown' && parts.length === 4) {
            return (question.columns || []).filter(function (c) { return c.name === parts[3]; })[0] || null;
        }
        return null;
    }

    /** Single cells of matrices with fixed rows, e.g. "Fees › 2024 › Amount" = data.fees.2024.amount. */
    function matrixCellItems(fields) {
        const items = [];
        fields.forEach(function (f) {
            (f.rows || []).forEach(function (row) {
                const at = 'data.' + f.name + '.' + row.value;
                const title = (f.title || f.name) + ' › ' + (row.text || row.value);
                if (f.type === 'matrix') {
                    items.push({ value: at, text: title });
                } else {
                    (f.columns || []).forEach(function (c) { items.push({ value: at + '.' + c.name, text: title + ' › ' + (c.title || c.name) }); });
                }
            });
        });
        return items;
    }

    /** The answer box of a rule: the question's answers to choose from, else typed (a list for "in list"). */
    function ruleValueInput(op, value, choices, write, placeholder) {
        const listOp = op === 'in' || op === 'notIn';
        const noValue = op === 'empty' || op === 'notEmpty';
        if (choices.length && !listOp && !noValue) {
            // A saved value that is no longer a choice stays listed
            const items = [{ value: '', text: 'Choose answer' }].concat(choices.map(function (c) { return { value: String(c.value), text: c.text || String(c.value) }; }));
            const saved = value === undefined || value === null ? '' : String(value);
            if (saved && !items.some(function (i) { return i.value === saved; })) {
                items.push({ value: saved, text: saved });
            }
            return selectInput(items, saved, write);
        }
        const $value = textInput(Array.isArray(value) ? value.join(', ') : value, function (text) {
            write(listOp ? text.split(',').map(function (v) { return v.trim(); }).filter(function (v) { return v; }) : text);
        }, { placeholder: listOp ? (choices.length ? choices.slice(0, 3).map(function (c) { return c.value; }).join(', ') : 'a, b, c') : placeholder || 'value' });
        if (noValue) {
            $value.prop('disabled', true).val('');
        }
        return $value;
    }

    function ruleRow(ctx, rules, ruleIndex, writeCase, fields) {
        const rule = rules[ruleIndex];
        const $row = $('<div class="wf-rule-row"></div>');
        const writeRule = function (mutate, rerender) {
            writeCase(function (c) { mutate(groupRules(c)[ruleIndex]); }, rerender);
        };

        // Choosing another question redraws the row, so the answer box fits it (its choices, yes / no, its rows)
        const $field = pathPicker([{ label: 'Form questions', items: fields.map(questionItem) }].concat(RULE_VALUES), rule.field, function (value) {
            writeRule(function (r) { r.field = value; delete r.measure; delete r.column; delete r.where; }, true);
        }, 'data.fieldName');
        $field.addGroup('Matrix cells', matrixCellItems(fields));
        // Buttons of this step already taken since the application arrived (e.g. the signed copy uploaded)
        const stepButtons = (ctx.node.params && ctx.node.params.actions || []).filter(function (a) { return a.key; });
        if (stepButtons.length) {
            $field.addGroup('Buttons taken at this step', stepButtons.map(function (a) {
                return { value: 'actions.' + a.key, text: (a.label || a.key) + ' — taken (set "has a value")' };
            }));
        }
        $row.append($field);

        // The rest of the row depends on the question, and a report form's question is known once its fields load
        const fill = function (question) {
            $row.children().not($field).remove();
            const isList = !!question && (LIST_QUESTIONS.indexOf(question.type) >= 0 || rowColumns(question).length > 0);
            const measure = isList ? rule.measure || '' : '';
            const columns = rowColumns(question);
            const column = columns.filter(function (c) { return c.name === rule.column; })[0];

            const $op = selectInput(OPERATORS, rule.op || 'eq', function (value) {
                writeRule(function (r) { r.op = value; }, true);
            });
            // Counts and totals are numbers; a row test takes the column's (or simple matrix's) answers
            const valueChoices = !measure ? choicesOf(question)
                : ROW_MEASURES.indexOf(measure) >= 0 ? (question.type === 'matrix' ? choicesOf(question) : choicesOf(column)) : [];
            const $value = ruleValueInput(rule.op, rule.value, valueChoices, function (value) {
                writeRule(function (r) { r.value = value; });
            }, measure && ROW_MEASURES.indexOf(measure) < 0 ? 'number' : 'value');
            const $remove = button('<i class="fa fa-xmark"></i>', 'btn-light', function () {
                writeCase(function (c) { groupRules(c).splice(ruleIndex, 1); }, true);
            }).attr('title', 'Remove condition');
            $row.append($op, $value, $remove);

            if (isList) {
                $row.append(listMeasureEditor(rule, question, measure, columns, writeRule));
            }
            if (ctx.readOnly) {
                $row.find('input, select, button').prop('disabled', true);
            }
        };
        fill(questionAt(fields, null, rule.field));

        // Answers officers saved in the report forms of this workflow's steps (the latest ones)
        if (ctx.lookups.reportFields) {
            ctx.lookups.reportFields().then(function (reportFields) {
                $field.addGroup('Officers\' report forms', reportFields.map(function (f) { return { value: f.path, text: f.title }; }));
                if (rule.field && rule.field.indexOf('reports.') === 0) {
                    fill(questionAt(fields, reportFields, rule.field));
                }
            });
        }
        return $row;
    }

    /**
     * For a list question: what is compared (the answer, the number of rows, a column's total, any / every row's
     * column) and which rows count ("only rows where").
     */
    function listMeasureEditor(rule, question, measure, columns, writeRule) {
        const $more = $('<div class="wf-rule-more"></div>');
        const $line = $('<div class="d-flex gap-1 align-items-center"></div>');
        $line.append($('<span class="small text-muted text-nowrap"></span>').text('Compare'));
        $line.append(selectInput(measuresOf(question), measure, function (value) {
            writeRule(function (r) {
                if (value) { r.measure = value; } else { delete r.measure; }
                if (COLUMN_MEASURES.indexOf(value) < 0 || !columns.length) { delete r.column; }
                if (!value || ROW_MEASURES.indexOf(value) >= 0) { delete r.where; }
            }, true);
        }));
        if (columns.length && COLUMN_MEASURES.indexOf(measure) >= 0) {
            $line.append(selectInput([{ value: '', text: 'Choose column' }].concat(columns.map(function (c) {
                return { value: c.name, text: c.title || c.name };
            })), rule.column, function (value) {
                writeRule(function (r) { r.column = value || undefined; }, true);
            }));
        }
        $more.append($line);

        // Rows counted / totalled: all of them, or only those matching every filter
        if (columns.length && measure && ROW_MEASURES.indexOf(measure) < 0) {
            const filters = (rule.where && rule.where.all) || [];
            const writeFilters = function (mutate) {
                writeRule(function (r) {
                    r.where = r.where && r.where.all ? r.where : { all: [] };
                    mutate(r.where.all);
                    if (!r.where.all.length) { delete r.where; }
                }, true);
            };
            filters.forEach(function (filter, i) {
                const $filter = $('<div class="wf-rule-row mt-1"></div>');
                const filterColumn = columns.filter(function (c) { return c.name === filter.field; })[0];
                $filter.append(selectInput([{ value: '', text: 'Column' }].concat(columns.map(function (c) {
                    return { value: c.name, text: c.title || c.name };
                })), filter.field, function (value) {
                    writeFilters(function (all) { all[i].field = value; all[i].value = ''; });
                }));
                $filter.append(selectInput(OPERATORS, filter.op || 'eq', function (value) {
                    writeFilters(function (all) { all[i].op = value; });
                }));
                $filter.append(ruleValueInput(filter.op, filter.value, choicesOf(filterColumn), function (value) {
                    writeRule(function (r) { r.where.all[i].value = value; });
                }));
                $filter.append(button('<i class="fa fa-xmark"></i>', 'btn-light', function () {
                    writeFilters(function (all) { all.splice(i, 1); });
                }).attr('title', 'Remove row filter'));
                $more.append($filter);
            });
            $more.append(button('<i class="fa fa-plus me-1"></i>' + (filters.length ? 'Row filter' : 'Only rows where…'), 'btn-link btn-sm p-0', function () {
                writeFilters(function (all) { all.push({ field: '', op: 'eq', value: '' }); });
            }));
        }
        return $more;
    }

    function groupRules(conditionCase) {
        const when = conditionCase.when = conditionCase.when || {};
        if (when.any) { return when.any; }
        when.all = when.all || [];
        return when.all;
    }

    function caseCard(ctx, conditionCase, index, fields) {
        const writeCase = function (mutate, rerender) {
            ctx.update(function (node) { mutate(node.params.cases[index]); }, { rerender: !!rerender });
        };
        const $card = $('<div class="wf-item-card"></div>');
        const $head = $('<div class="wf-item-card-head"></div>');
        $head.append(textInput(conditionCase.label, function (value) { writeCase(function (c) { c.label = value; }); }, { placeholder: 'Case label' }));
        $head.append(button('<i class="fa fa-trash"></i>', 'btn-light text-danger', function () {
            ctx.update(function (node) { node.params.cases.splice(index, 1); }, { rerender: true, structural: true });
        }).attr('title', 'Remove case'));
        $card.append($head, $('<div class="wf-item-key mb-2"></div>').text('output: ' + conditionCase.key));

        const matchAny = !!(conditionCase.when && conditionCase.when.any);
        $card.append(group('Match', selectInput([
            { value: 'all', text: 'All conditions (AND)' }, { value: 'any', text: 'Any condition (OR)' }
        ], matchAny ? 'any' : 'all', function (value) {
            writeCase(function (c) {
                const rules = groupRules(c);
                c.when = value === 'any' ? { any: rules } : { all: rules };
            }, true);
        })));

        const rules = groupRules(conditionCase);
        rules.forEach(function (_, ruleIndex) { $card.append(ruleRow(ctx, rules, ruleIndex, writeCase, fields)); });
        $card.append(button('<i class="fa fa-plus me-1"></i>Condition', 'btn-link btn-sm p-0', function () {
            writeCase(function (c) { groupRules(c).push({ field: '', op: 'eq', value: '' }); }, true);
        }));
        return $card;
    }

    // ------------------------------------------------------------------ set fields of the application

    const FIELD_SOURCES = {
        boolean: [{ value: 'value', text: 'Yes / No' }],
        integer: [{ value: 'value', text: 'Number' }, { value: 'data', text: 'Copy a form answer' }],
        decimal: [{ value: 'value', text: 'Number' }, { value: 'data', text: 'Copy a form answer' }],
        date: [{ value: 'today', text: 'Today (+/−)' }, { value: 'value', text: 'Fixed date' }, { value: 'data', text: 'Copy a form answer' }],
        datetime: [{ value: 'now', text: 'Now (+/−)' }, { value: 'value', text: 'Fixed date & time' }, { value: 'data', text: 'Copy a form answer' }],
        text: [
            { value: 'value', text: 'Fixed text' }, { value: 'data', text: 'Copy a form answer' },
            { value: 'actorName', text: 'Name of the officer acting' }, { value: 'actor', text: 'User id of the officer acting' },
            { value: 'remarks', text: 'Remarks typed with the action' }, { value: 'number', text: 'Application number' }
        ]
    };
    const OFFSET_UNITS = [{ value: 'days', text: 'days' }, { value: 'months', text: 'months' }, { value: 'years', text: 'years' }, { value: 'hours', text: 'hours' }];

    /** Question types whose answer is one value a workflow can write; others (lists, files, matrices…) cannot be set. */
    const SETTABLE_QUESTIONS = ['text', 'comment', 'dropdown', 'radiogroup', 'boolean', 'rating', 'expression'];

    /**
     * A question of the workflow's "Form for field lists" as a settable field ("data.<name>"), typed from its question
     * type and input type so the value editor fits (date picker, number, yes / no, choices).
     */
    function formAnswerField(f) {
        const input = String(f.inputType || '').toLowerCase();
        const type = f.type === 'boolean' ? 'boolean'
            : input === 'date' ? 'date'
                : input === 'datetime-local' || input === 'datetime' ? 'datetime'
                    : input === 'number' || input === 'range' || f.type === 'rating' ? 'decimal' : 'text';
        const settable = SETTABLE_QUESTIONS.indexOf(f.type || 'text') >= 0;
        return {
            name: 'data.' + f.name,
            label: f.title || f.name,
            type: type,
            dbType: 'form answer',
            choices: f.choices && f.choices.length ? f.choices : null,
            isNullable: true,
            isReadOnly: !settable,
            readOnlyReason: settable ? null : 'a ' + (f.type || 'list') + ' answer cannot be set by a workflow',
            isFormAnswer: true
        };
    }

    /**
     * Fields to set (End step, actions, Update Fields step): answers of the workflow's "Form for field lists" first,
     * then columns of the application record (from the web application; auto-generated and managed ones are shown but
     * cannot be chosen, with the reason). write(mutateList, rerender) changes the list stored on the node or action.
     */
    function fieldUpdatesEditor(ctx, updates, write, title, help) {
        const $wrap = $('<div></div>').append($('<div class="wf-empty"></div>').text('Loading fields…'));
        const none = function () { return []; };
        Promise.all([
            ctx.fieldFormId() ? ctx.lookups.fields().catch(none) : Promise.resolve([]),
            ctx.lookups.subjectFields().then(function (res) { return res.data || []; }, none)
        ]).then(function (res) {
            const answers = res[0].map(formAnswerField);
            const columns = res[1];
            const fields = answers.concat(columns);
            $wrap.empty();
            if (!ctx.fieldFormId()) {
                $wrap.append(noFieldForm(ctx).addClass('mb-1'));
            }
            if (!fields.length) {
                $wrap.append($('<div class="wf-empty"></div>').text('No fields to set.'));
                return;
            }
            const byName = {};
            fields.forEach(function (f) { byName[f.name.toLowerCase()] = f; });

            (updates || []).forEach(function (update, index) {
                $wrap.append(fieldUpdateRow(ctx, { answers: answers, columns: columns }, byName[String(update.field || '').toLowerCase()], update, index, write));
            });
            $wrap.append(button('<i class="fa fa-plus me-1"></i>Field', 'btn-link btn-sm p-0', function () {
                write(function (list) { list.push({ field: '', source: 'value' }); }, true);
            }));
            $wrap.find('input, select, button').prop('disabled', !!ctx.readOnly);
        });
        return group(title || 'Also set fields (optional)', $wrap,
            help || 'Saved with the status, in the same transaction. Dates: today/now plus or minus a period.', 'setFields');
    }

    /** groups: { answers, columns } — form answers and application record columns, listed as two option groups. */
    function fieldUpdateRow(ctx, groups, field, update, index, write) {
        const fields = groups.answers.concat(groups.columns);
        const set = function (mutate, rerender) { write(function (list) { mutate(list[index]); }, rerender); };
        const $row = $('<div class="wf-field-row"></div>');

        const $field = $('<select class="form-select form-select-sm"></select>').append($('<option value=""></option>').text('Choose field'));
        const addGroup = function (label, list, describe) {
            if (!list.length) { return; }
            const $group = $('<optgroup></optgroup>').attr('label', label);
            list.forEach(function (f) {
                $group.append($('<option></option>').val(f.name).text(describe(f) + (f.isReadOnly ? ' — cannot be set: ' + f.readOnlyReason : ''))
                    .prop('disabled', f.isReadOnly));
            });
            $field.append($group);
        };
        addGroup('Form answers', groups.answers, function (f) { return f.label + ' (' + f.name.substring(5) + ')'; });
        addGroup('Application record (system fields)', groups.columns, function (f) {
            return f.label + (f.label !== f.name ? ' (' + f.name + ')' : '') + ' · ' + (f.dbType || f.type);
        });
        $field.val(update.field || '');
        $field.on('change', function () {
            const chosen = fields.filter(function (f) { return f.name === $field.val(); })[0];
            set(function (u) {
                u.field = $field.val();
                u.source = chosen ? (FIELD_SOURCES[chosen.type] || FIELD_SOURCES.text)[0].value : 'value';
                delete u.value; delete u.offset; delete u.unit;
                if (chosen && chosen.type === 'boolean') { u.value = true; }
            }, true);
        });

        const $remove = button('<i class="fa fa-xmark"></i>', 'btn-light', function () {
            write(function (list) { list.splice(index, 1); }, true);
        }).attr('title', 'Remove');

        const $head = $('<div class="d-flex gap-1"></div>').append($field.addClass('flex-grow-1'), $remove);
        $row.append($head);
        if (!field) {
            if (update.field) {
                $row.append($('<div class="small text-danger"></div>').text(/^data\./i.test(update.field)
                    ? '"' + update.field.substring(5) + '" is not a question of the Form for field lists.'
                    : '"' + update.field + '" is not a field of this application.'));
            }
            return $row;
        }

        const sources = (FIELD_SOURCES[field.type] || FIELD_SOURCES.text).slice();
        if (field.isNullable) { sources.push({ value: 'empty', text: 'Clear (empty)' }); }
        const source = update.source || sources[0].value;
        const $value = $('<div class="d-flex gap-1 mt-1"></div>');
        $value.append(selectInput(sources, source, function (value) {
            set(function (u) { u.source = value; delete u.value; delete u.offset; delete u.unit; if (field.type === 'boolean' && value === 'value') { u.value = true; } }, true);
        }));

        if (source === 'value') {
            if (field.type === 'boolean') {
                $value.append(selectInput([{ value: 'true', text: 'Yes' }, { value: 'false', text: 'No' }], update.value === false ? 'false' : 'true',
                    function (v) { set(function (u) { u.value = v === 'true'; }); }));
            } else if (field.choices && field.choices.length) {
                $value.append(selectInput([{ value: '', text: 'Choose' }].concat(field.choices), update.value,
                    function (v) { set(function (u) { u.value = v; }); }));
            } else {
                const type = field.type === 'integer' || field.type === 'decimal' ? 'number'
                    : field.type === 'date' ? 'date' : field.type === 'datetime' ? 'datetime-local' : 'text';
                const $input = textInput(update.value, function (v) {
                    set(function (u) { u.value = type === 'number' ? (v === null ? undefined : v) : v; });
                }, { type: type, placeholder: field.maxLength ? 'max ' + field.maxLength + ' characters' : '' });
                if (field.maxLength) { $input.attr('maxlength', field.maxLength); }
                $value.append($input);
            }
        } else if (source === 'data') {
            $value.append(pathPicker([{ label: 'Form answers', items: groups.answers.map(function (f) { return { value: f.name, text: f.label + ' (' + f.name.substring(5) + ')' }; }) }],
                update.value, function (v) { set(function (u) { u.value = v; }); }, 'data.fieldName'));
        } else if (source === 'today' || source === 'now') {
            $value.append(textInput(update.offset, function (v) { set(function (u) { u.offset = v || undefined; u.unit = u.unit || 'days'; }); },
                { type: 'number', placeholder: '+0' }).addClass('wf-offset-input'));
            $value.append(selectInput(OFFSET_UNITS, update.unit || (source === 'today' ? 'days' : 'hours'),
                function (v) { set(function (u) { u.unit = v; }); }));
        }
        return $row.append($value);
    }

    /** write() for a list stored on the node (e.g. node.params.setFields). */
    function nodeFieldsWriter(ctx, key) {
        return function (mutate, rerender) {
            ctx.update(function (node) {
                node.params[key] = node.params[key] || [];
                mutate(node.params[key]);
            }, { rerender: !!rerender });
        };
    }

    // ------------------------------------------------------------------ per-type forms

    const RENDERERS = {
        applicationSubmitted: function (ctx, $body) {
            $body.append(nameField(ctx), $('<p class="wf-empty"></p>').text('The workflow starts here when an application is finally submitted. Connect "next" to the first step.'));
        },

        review: function (ctx, $body) {
            const p = ctx.node.params;
            const write = function (mutate, rerender) {
                ctx.update(function (node) { node.params.assign = node.params.assign || {}; mutate(node.params.assign); }, { rerender: !!rerender });
            };
            $body.append(nameField(ctx), assignmentSection(ctx, p.assign, write));

            // ---- picking up and putting back
            const $pull = $('<div class="wf-section"></div>').append(sectionTitle('Picking up applications'));
            $pull.append(checkbox('Officers must pull an application before acting (status becomes "In progress")', p.requirePull, function (checked) {
                ctx.update(function (node) {
                    node.params.requirePull = checked || undefined;
                    if (!checked) { delete node.params.allowRelease; }
                }, { rerender: true });
            }, 'requirePull'));
            if (p.requirePull) {
                $pull.append(group('Pull button text', textInput(p.pullLabel, function (value) {
                    ctx.update(function (node) { node.params.pullLabel = value || undefined; });
                }, { placeholder: 'Pull application' })));
                $pull.append(checkbox('The officer may release a pulled application back to the pool', p.allowRelease, function (checked) {
                    ctx.update(function (node) { node.params.allowRelease = checked || undefined; }, { rerender: true });
                }, 'allowRelease'));
                if (p.allowRelease) {
                    $pull.append(group('Release button text', textInput(p.releaseLabel, function (value) {
                        ctx.update(function (node) { node.params.releaseLabel = value || undefined; });
                    }, { placeholder: 'Release application' }), 'Status goes back to Under review and any eligible officer can pull it.'));
                }
            }
            $pull.append(checkbox('Officers of this step verify fees paid offline (bank receipts)', p.verifiesOfflinePayments, function (checked) {
                ctx.update(function (node) {
                    node.params.verifiesOfflinePayments = checked || undefined;
                    if (!checked) { delete node.params.offlinePaymentPurpose; }
                }, { rerender: true });
            }, 'verifiesOfflinePayments'));
            if (p.verifiesOfflinePayments) {
                $pull.append(group('Only this fee (optional)', textInput(p.offlinePaymentPurpose, function (value) {
                    ctx.update(function (node) { node.params.offlinePaymentPurpose = value || undefined; });
                }, { placeholder: 'Any fee, e.g. payment or renewal-fee' }), 'The purpose of the fee stage (Admin → Payments → Fee stages). Empty: every receipt waiting.'));
            }
            $pull.append(documentCheckFields(ctx, p.documentChecks));
            $pull.append(feeAssessmentFields(ctx, p.feeAssessment));
            $pull.append(reassignFields(ctx, p.reassign, function (mutate, rerender) {
                ctx.update(function (node) {
                    node.params.reassign = node.params.reassign || { by: 'role' };
                    mutate(node.params.reassign);
                    if (node.params.reassign.by === 'none') { delete node.params.reassign; }
                }, { rerender: !!rerender });
            }));
            $pull.append(takeBackFields(ctx, p.takeBack, function (mutate, rerender) {
                ctx.update(function (node) {
                    node.params.takeBack = node.params.takeBack || { by: 'role' };
                    mutate(node.params.takeBack);
                    if (node.params.takeBack.by === 'none') { delete node.params.takeBack; }
                }, { rerender: !!rerender });
            }));
            $body.append($pull);

            // ---- the application form
            const $form = $('<div class="wf-section"></div>').append(sectionTitle('Application form'));
            $form.append(group('Officer can', selectInput([
                { value: 'readOnly', text: 'View the form (read-only)' }, { value: 'editable', text: 'Edit fields of the form' }
            ], p.formAccess || 'readOnly', function (value) {
                ctx.update(function (node) {
                    node.params.formAccess = value;
                    if (value !== 'editable') { delete node.params.editableFields; }
                }, { rerender: true });
            }), null, 'formAccess'));
            if (p.formAccess === 'editable') {
                $form.append(group('Fields the officer may edit', fieldsPicker(ctx, p.editableFields, function (fields) {
                    ctx.update(function (node) { node.params.editableFields = fields.length ? fields : undefined; });
                }), 'Leave all unticked to let the officer edit the whole form.', 'editableFields'));
            }
            $form.append(slaField(p.slaHours, function (value) { ctx.update(function (node) { node.params.slaHours = value || undefined; }); }));
            $body.append($form);

            // ---- the officer's own form at this step (e.g. inspection report)
            const $stage = $('<div class="wf-section"></div>').append(sectionTitle('Officer fills a form at this step'));
            const $stageForm = selectInput([{ value: '', text: 'Loading…' }], p.stageFormId, function (value) {
                ctx.update(function (node) {
                    node.params.stageFormId = value || undefined;
                    if (!value) {
                        delete node.params.stageFormTitle;
                        // Actions that used the step's form now have none; actions with their own form keep it
                        (node.params.actions || []).forEach(function (a) { if (!a.formId) { delete a.stageFormMode; } });
                    }
                }, { rerender: true });
            });
            // Only report forms (Workflows → Report forms), each with the roles mapped to fill it
            ctx.lookups.stageForms().then(function (res) {
                const items = lookupItems(res);
                $stageForm.empty().append($('<option value=""></option>').text(items.length ? 'None' : 'None — no report forms yet'));
                items.forEach(function (f) { $stageForm.append($('<option></option>').val(f.value).text(f.text)); });
                if (p.stageFormId && !items.some(function (f) { return f.value === p.stageFormId; })) {
                    $stageForm.append($('<option></option>').val(p.stageFormId).text(p.stageFormId + ' (not a report form any more)'));
                }
                $stageForm.val(p.stageFormId || '');
                $stageForm.prop('disabled', !!ctx.readOnly);
            });
            $stage.append(group('Form', $stageForm, 'Shown below the application with the buttons under it, to the officers of this step. '
                + 'Make a form in the Form Builder, then mark it as a report form in Workflows → Report forms. '
                + 'A form only one decision needs (e.g. rejection reasons) goes on that action instead ("Form with this action").', 'stageForm'));
            if (p.stageFormId) {
                $stage.append(group('Heading', textInput(p.stageFormTitle, function (value) {
                    ctx.update(function (node) { node.params.stageFormTitle = value || undefined; });
                }, { placeholder: 'e.g. Inspection report (default: the form name)' })));
                $stage.append(checkbox('Start from the application\u2019s answers (questions with the same names, e.g. one row per plot) until it is first saved', !!p.stageFormFromApplication, function (on) {
                    ctx.update(function (node) {
                        node.params.stageFormFromApplication = on || undefined;
                        if (!on) { delete node.params.stageFormMappings; }
                    }, { rerender: true });
                }, 'prefillFromApplication'));
                if (p.stageFormFromApplication) {
                    $stage.append(prefillMappingsEditor(ctx, p.stageFormId, p.stageFormMappings, function (list) {
                        ctx.update(function (node) { node.params.stageFormMappings = list; });
                    }));
                }
                $stage.append(suggestionsEditor(ctx, p.stageFormId, p.stageFormSuggestions, function (list) {
                    ctx.update(function (node) { node.params.stageFormSuggestions = list; });
                }));
                const asked = (p.actions || []).filter(function (a) { return !a.formId && (a.stageFormMode === 'optional' || a.stageFormMode === 'required'); });
                $stage.append($('<div class="form-text"></div>').text(asked.length
                    ? 'Saved with: ' + asked.map(function (a) { return a.label + (a.stageFormMode === 'required' ? ' (required)' : ' (optional)'); }).join(', ') + '. Change it on each action below.'
                    : 'No action asks for it yet: open an action below and set "Form with this action" (e.g. required for Approve).'));
            }
            $body.append($stage);

            // ---- actions
            const $actions = $('<div class="wf-section"></div>').append(sectionTitle('Actions (buttons for the officer)'));
            $actions.append($('<div class="form-text mb-2"></div>').text('Click an action to edit it. Solid arrows decide where the application goes; dashed ones are optional extras (notify, set fields).'));
            (p.actions || []).forEach(function (action, index) { $actions.append(actionCard(ctx, action, index)); });
            $actions.append(addActionButton(ctx));
            $body.append($actions);

            // In progress only applies when officers pull applications
            $body.append($('<div class="wf-section"></div>').append(sectionTitle('Status'),
                statusField(ctx, p.statusCode, p.requirePull ? ['UnderReview', 'InProgress'] : ['UnderReview'], function (value) {
                    ctx.update(function (node) { node.params.statusCode = value; });
                })));
        },

        generateDocument: function (ctx, $body) {
            const p = ctx.node.params;
            const write = function (mutate, rerender) {
                ctx.update(function (node) { node.params.assign = node.params.assign || {}; mutate(node.params.assign); }, { rerender: !!rerender });
            };
            $body.append(nameField(ctx));
            $body.append(group('Document', textInput(p.documentLabel, function (value) {
                ctx.update(function (node) { node.params.documentLabel = value; });
            }, { placeholder: 'e.g. Trade Licence' }), 'Generated by the service\'s existing generation screen; this step waits until it reports the document generated.', 'documentLabel'));
            $body.append(assignmentSection(ctx, p.assign, write));
            $body.append(slaField(p.slaHours, function (value) { ctx.update(function (node) { node.params.slaHours = value || undefined; }); }));
            $body.append(customHandlingEditor(p.custom, customWriter(function (mutate) {
                ctx.update(function (node) { mutate(node.params); });
            })));
        },

        applicantAction: function (ctx, $body) {
            const p = ctx.node.params;
            $body.append(nameField(ctx));
            $body.append($('<p class="wf-empty"></p>').text('A fixed applicant stage every application passes, e.g. upload documents or acknowledge after approval. ' +
                'Connect a step (or a review\'s wired button) into it. For corrections a reviewer asks for, use the review\'s "Return to applicant" button instead: it needs no step and comes back to that reviewer.'));
            $body.append(group('Applicant must', selectInput([
                { value: 'correction', text: 'Correct the application (button "Resubmit")' },
                { value: 'provide', text: 'Provide information: fill in the "Filled later" fields chosen below (button "Submit")' },
                { value: 'upload', text: 'Upload documents (button "Submit documents")' },
                { value: 'acknowledge', text: 'Acknowledge (button "Acknowledge", form not opened)' }
            ], p.kind || 'correction', function (value) { ctx.update(function (node) { node.params.kind = value; }, { rerender: true }); }), null, 'applicantMust'));
            $body.append(group('Shown as', selectInput([
                { value: 'ReturnedToApplicant', text: 'Returned for correction' }, { value: 'OnHold', text: 'On hold' },
                { value: 'PendingWithApplicant', text: 'Pending with applicant (a step of the process, not a correction)' }
            ], p.status || 'ReturnedToApplicant', function (value) { ctx.update(function (node) { node.params.status = value; }, { rerender: true }); }),
                'Connect "resubmitted" back to the step that should check it again. Officers of the step before can take it back while the applicant has it.', 'shownAs'));
            $body.append(statusField(ctx, p.statusCode, [p.status || 'ReturnedToApplicant'], function (value) {
                ctx.update(function (node) { node.params.statusCode = value; });
            }));
            $body.append(group('Instructions', textInput(p.instructions, function (value) {
                ctx.update(function (node) { node.params.instructions = value; });
            }, { multiline: true })));
            $body.append(group('Deadline (days)', textInput(p.deadlineDays, function (value) {
                ctx.update(function (node) { node.params.deadlineDays = value || undefined; }, { rerender: true });
            }, { type: 'number', min: 0, placeholder: 'No deadline' }), null, 'deadlineDays'));
            if (Number(p.deadlineDays) > 0) {
                $body.append(group('When the deadline passes', selectInput([
                    { value: 'remind', text: 'Keep waiting and send reminders' },
                    { value: 'expire', text: 'Follow the "deadline passed" connection' }
                ], p.onDeadline || 'remind', function (value) {
                    ctx.update(function (node) { node.params.onDeadline = value; }, { rerender: true });
                }), 'E.g. connect "deadline passed" to a Rejected end or a notification. Checked by the background worker.'));
            }
            const provide = p.kind === 'provide';
            $body.append(group(provide ? 'Fields to fill in' : 'Editable fields', fieldsPicker(ctx, p.editableFields, function (fields) {
                ctx.update(function (node) { node.params.editableFields = fields; });
            }), provide
                ? 'Mark these questions (or their panel / page) "Filled later" in the form builder: they are hidden when applying and appear here.'
                : 'Leave empty to let the applicant edit the whole form.', 'editableFields'));
        },

        waitForEvent: function (ctx, $body) {
            const p = ctx.node.params;
            $body.append(nameField(ctx));
            $body.append($('<p class="wf-empty"></p>').text('Waits until your web application reports the event (e.g. payment received). Put it anywhere: after submission, between reviews or after approval. If the event was already reported for this application, or the rule below holds, it passes straight through.'));

            $body.append(group('Event key', textInput(p.eventKey, function (value) {
                ctx.update(function (node) { node.params.eventKey = value; });
            }, { placeholder: 'payment' }), 'Your application reports it with this key (Workflow API: instances/event). Conditions can check it as events.<key>.', 'eventKey'));
            $body.append(group('What is awaited', textInput(p.label, function (value) {
                ctx.update(function (node) { node.params.label = value; });
            }, { placeholder: 'Licence fee' })));
            $body.append(checkbox('The applicant does it (shows as their action, with reminders)', p.applicantActs !== false, function (on) {
                ctx.update(function (node) { node.params.applicantActs = on; });
            }));
            $body.append(group('Message shown while waiting', textInput(p.instructions, function (value) {
                ctx.update(function (node) { node.params.instructions = value || undefined; });
            }, { multiline: true })));

            $body.append(group('Status while waiting', selectInput(M.WAIT_STATUSES, p.waitStatus || 'UnderReview', function (value) {
                ctx.update(function (node) { node.params.waitStatus = value; }, { rerender: true });
            }), null, 'waitStatus'));
            $body.append(statusField(ctx, p.statusCode, [p.waitStatus || 'UnderReview'], function (value) {
                ctx.update(function (node) { node.params.statusCode = value; });
            }));

            const doneWriter = function (mutate, rerender) {
                ctx.update(function (node) {
                    const holder = { when: node.params.doneWhen || { all: [] } };
                    mutate(holder);
                    node.params.doneWhen = groupRules(holder).length ? holder.when : undefined;
                }, { rerender: !!rerender });
            };
            $body.append(visibilityEditor(ctx, p.doneWhen, doneWriter, 'Already done when (optional)',
                'Checked on arrival, e.g. subject.paymentStatus = Paid when the applicant paid before submitting. Leave empty to rely on the reported event only.'));

            $body.append(group('Remind after (hours)', textInput(p.deadlineHours, function (value) {
                ctx.update(function (node) { node.params.deadlineHours = value || undefined; });
            }, { type: 'number', min: 0, placeholder: 'No reminders' })));

            // A fee paid at the bank: who accepts or returns the receipt at Bank Receipts while the application waits here
            const $bank = $('<div class="wf-section"></div>').append(sectionTitle('Fee paid at the bank'));
            $body.append($bank);
            $bank.append(group('Bank receipts verified by (roles)', rolesList(ctx, p.receiptVerifierRoles || [], function (roles) {
                ctx.update(function (node) { node.params.receiptVerifierRoles = roles.length ? roles : undefined; }, { rerender: true });
            }), 'For a fee (event key = the fee\'s purpose) whose fee stage accepts offline payment. These officers accept or return the receipt at '
                + 'Bank Receipts; accepting it pays the fee and the application moves on. An online payment passes straight through. '
                + 'Empty: only Payments → Transactions verifies it.', 'receiptVerifierRoles'));
            if ((p.receiptVerifierRoles || []).length) {
                const $level = $('<select class="form-select form-select-sm"></select>');
                ctx.lookups.jurisdictionLevels().then(function (levels) {
                    $level.append($('<option value=""></option>').text('Any (no jurisdiction)'));
                    levels.forEach(function (l) { $level.append($('<option></option>').val(l.code).text(l.path)); });
                    $level.val(p.receiptVerifierLevel || '').prop('disabled', !!ctx.readOnly);
                });
                $level.on('change', function () {
                    const v = $level.val();
                    ctx.update(function (node) { node.params.receiptVerifierLevel = v || undefined; });
                });
                $bank.append(group('Verifier covers the application at', $level, 'e.g. Processing Office: the accounts officer of the application\'s office.'));
            }
            const officerSteps = ctx.nodes().filter(function (n) { return n.type === 'review' || n.type === 'generateDocument'; });
            $bank.append(group('Also verified by the officer of', selectInput(
                [{ value: '', text: 'No step (only the roles above)' }].concat(officerSteps.map(function (n) { return { value: n.id, text: n.name }; })),
                p.receiptVerifierStepId, function (value) {
                    ctx.update(function (node) { node.params.receiptVerifierStepId = value || undefined; });
                }), 'The officer who last acted at that step (e.g. who handled the application) verifies the receipt at Bank Receipts, '
                + 'besides the roles above. Leave the roles empty to make it theirs alone.', 'receiptVerifierStep'));

            // Officers' buttons while waiting: record only (a note, a waiver, a revised assessment); the wait goes on
            const $officers = $('<div class="wf-section"></div>').append(sectionTitle('Officer buttons while waiting (optional)'));
            (p.officerActions || []).forEach(function (action, index) {
                $officers.append(actionCard(ctx, action, index, { stayOnly: true, list: 'officerActions' }));
            });
            $officers.append(addActionButton(ctx, 'officerActions', 'stay'));
            if ((p.officerActions || []).length) {
                $officers.append(group('Offered to (roles)', rolesList(ctx, p.officerRoles || [], function (roles) {
                    ctx.update(function (node) { node.params.officerRoles = roles.length ? roles : undefined; });
                }), 'E.g. the inspector and the BO, to waive charges while the fee is unpaid.', 'officerActions'));
                const $officerLevel = $('<select class="form-select form-select-sm"></select>');
                ctx.lookups.jurisdictionLevels().then(function (levels) {
                    $officerLevel.append($('<option value=""></option>').text('Any (no jurisdiction)'));
                    levels.forEach(function (l) { $officerLevel.append($('<option></option>').val(l.code).text(l.path)); });
                    $officerLevel.val(p.officerLevel || '').prop('disabled', !!ctx.readOnly);
                });
                $officerLevel.on('change', function () {
                    const v = $officerLevel.val();
                    ctx.update(function (node) { node.params.officerLevel = v || undefined; });
                });
                $officers.append(group('Officer covers the application at', $officerLevel));
            }
            $body.append($officers);
        },

        waitPeriod: function (ctx, $body) {
            const p = ctx.node.params;
            $body.append(nameField(ctx));
            $body.append($('<p class="wf-empty"></p>').text('Waits a number of days, e.g. a 20-day objection period or a one-month notice, then follows "period over" by itself. '
                + 'Add an action below (e.g. "Record objection") to let officers end it early; each action needs its arrow.'));

            $body.append(group('Days', textInput(p.days, function (value) {
                ctx.update(function (node) { node.params.days = value ? Number(value) : undefined; });
            }, { type: 'number', min: 1, placeholder: '20' }), null, 'days'));
            $body.append(group('Count from', selectInput([
                { value: 'arrival', text: 'When the application reaches this step' },
                { value: 'fields', text: 'A date in the application or a report form (the latest one, if you pick several)' }
            ], p.countFrom || 'arrival', function (value) {
                ctx.update(function (node) {
                    node.params.countFrom = value;
                    if (value !== 'fields') { node.params.dateFields = []; }
                }, { rerender: true });
            }), null, 'countFrom'));
            if (p.countFrom === 'fields') {
                $body.append(group('Date fields', dateFieldsPicker(ctx, p.dateFields, function (fields) {
                    ctx.update(function (node) { node.params.dateFields = fields; });
                }), 'E.g. notice issued and notice published: the period counts from the later one. It waits until every date picked is filled in '
                    + '(e.g. by the officer of the step before, through its editable fields).'));
            }

            $body.append(group('Message shown while waiting', textInput(p.instructions, function (value) {
                ctx.update(function (node) { node.params.instructions = value || undefined; });
            }, { multiline: true, placeholder: 'e.g. Objections may be filed during this period.' }), 'The end date is added to it.'));
            $body.append(group('Status while waiting', selectInput(M.WAIT_STATUSES, p.waitStatus || 'UnderReview', function (value) {
                ctx.update(function (node) { node.params.waitStatus = value; }, { rerender: true });
            }), null, 'waitStatus'));
            $body.append(statusField(ctx, p.statusCode, [p.waitStatus || 'UnderReview'], function (value) {
                ctx.update(function (node) { node.params.statusCode = value; });
            }));

            const $actions = $('<div class="wf-section"></div>').append(sectionTitle('End early (optional buttons for officers)'));
            (p.actions || []).forEach(function (action, index) { $actions.append(actionCard(ctx, action, index, { wiredOnly: true })); });
            $actions.append(addActionButton(ctx));
            $body.append($actions);
            if ((p.actions || []).length) {
                $body.append(assignmentSection(ctx, p.assign, function (mutate, rerender) {
                    ctx.update(function (node) { node.params.assign = node.params.assign || {}; mutate(node.params.assign); }, { rerender: !!rerender });
                }));
            }
        },

        condition: function (ctx, $body) {
            const p = ctx.node.params;
            $body.append(nameField(ctx));
            const $cases = $('<div class="wf-section"></div>').append(sectionTitle('Cases (checked in order)'));
            $body.append($cases);
            const render = function (fields) {
                (p.cases || []).forEach(function (c, index) { $cases.append(caseCard(ctx, c, index, fields)); });
                $cases.append(button('<i class="fa fa-plus me-1"></i>Add case', 'btn-outline-primary w-100', function () {
                    ctx.update(function (node) {
                        const cases = node.params.cases = node.params.cases || [];
                        const key = M.uniqueKey('case_' + (cases.length + 1), cases.map(function (c) { return c.key; }));
                        cases.push({ key: key, label: 'Case ' + (cases.length + 1), when: { all: [{ field: '', op: 'eq', value: '' }] } });
                    }, { rerender: true, structural: true });
                }));
                $cases.append($('<div class="form-text mt-2"></div>').text('If no case matches, the "otherwise" output is used.'));
            };
            if (ctx.fieldFormId()) {
                ctx.lookups.fields().then(render, function () { render([]); });
            } else {
                render([]);
            }
        },

        updateFields: function (ctx, $body) {
            $body.append(nameField(ctx));
            $body.append($('<p class="wf-empty"></p>').text('Sets fields of the application, then continues through "next". Place it anywhere, e.g. just before an End step.'));
            $body.append(fieldUpdatesEditor(ctx, ctx.node.params.setFields, nodeFieldsWriter(ctx, 'setFields'), 'Fields to set'));
        },

        notify: function (ctx, $body) {
            const p = ctx.node.params;
            const extra = p.messages || [];
            $body.append(nameField(ctx));
            if (extra.length) {
                $body.append($('<p class="wf-empty"></p>').text('Each message goes to its own people, by its own channels, with its own texts and DLT template.'));
            }
            const messages = [p].concat(extra);
            messages.forEach(function (m, index) {
                // The first message is the step's own settings; the others are params.messages
                const write = function (mutate, rerender) {
                    ctx.update(function (node) {
                        const params = node.params;
                        if (index === 0) {
                            // The older single choice becomes the list
                            if (!params.to || !params.to.length) { params.to = M.notifyRecipients(params).slice(); }
                            delete params.recipients;
                            mutate(params);
                        } else {
                            mutate(params.messages[index - 1]);
                        }
                    }, rerender ? { rerender: true } : undefined);
                };
                const $editor = notifyMessageEditor(ctx, m, write, { first: index === 0 });
                if (messages.length === 1) {
                    $body.append($editor);
                    return;
                }
                const $section = $('<div class="wf-section"></div>').append(sectionTitle('Message ' + (index + 1)));
                if (index > 0) {
                    $section.append(button('<i class="fa fa-trash"></i> Remove this message', 'btn-link text-danger p-0 mb-2', function () {
                        ctx.update(function (node) {
                            node.params.messages.splice(index - 1, 1);
                            if (!node.params.messages.length) { delete node.params.messages; }
                        }, { rerender: true });
                    }));
                }
                $body.append($section.append($editor));
            });
            $body.append(button('<i class="fa fa-plus"></i> Add a message (other people, another DLT template)', 'btn-outline-secondary mt-1', function () {
                ctx.update(function (node) {
                    node.params.messages = (node.params.messages || []).concat([{ to: [] }]);
                }, { rerender: true });
            }));
            $body.append($('<div class="form-text"></div>').text('E.g. message 1 to the applicant with the applicant’s DLT template, message 2 to the earlier '
                + 'and next officers with the officers’ template.'));
        },

        end: function (ctx, $body) {
            const p = ctx.node.params;
            const outcome = p.outcome || 'Approved';
            $body.append(nameField(ctx));
            $body.append(group('Outcome', selectInput(M.OUTCOMES, outcome, function (value) {
                ctx.update(function (node) { node.params.outcome = value; }, { rerender: true });
            }), M.OUTCOME_HELP[outcome] + ' Only final statuses can end a workflow; the others (under review, returned, payment pending…) are set by the steps on the way.', 'endOutcome'));
            $body.append(statusField(ctx, p.statusCode, [outcome], function (value) {
                ctx.update(function (node) { node.params.statusCode = value; });
            }));
            $body.append($('<p class="wf-empty"></p>').text('Its dashed "after finishing" arrow is optional: connect Notify or Update Fields steps to run once the application finishes here.'));
            $body.append(fieldUpdatesEditor(ctx, p.setFields, nodeFieldsWriter(ctx, 'setFields'), 'Also set fields when finishing here (optional)',
                'e.g. IsApproved = Yes, ApprovedOn = today, ValidTill = today + 1 year.'));

            const $section = $('<div class="wf-section"></div>').append(sectionTitle('Actions after the end (optional)'));
            $section.append($('<p class="wf-empty"></p>').text('Buttons still offered on applications that finished here: change the status (e.g. reject or cancel, with remarks; approval is revoked), reopen it at a step (undo a reject), issue the licence or a document (e.g. Generate licence), edit some answers, or open your own page that takes over (e.g. convert to another form).'));
            (p.afterEndActions || []).forEach(function (action, index) { $section.append(endActionCard(ctx, action, index)); });
            $section.append(button('<i class="fa fa-plus me-1"></i>Add after-end action', 'btn-outline-primary w-100', function () {
                ctx.update(function (node) {
                    const actions = node.params.afterEndActions = node.params.afterEndActions || [];
                    const nextOutcome = actions.some(function (a) { return a.outcome === 'Rejected'; }) ? 'Cancelled' : 'Rejected';
                    const label = nextOutcome === 'Rejected' ? 'Reject' : 'Cancel';
                    const key = M.uniqueKey(label, actions.map(function (a) { return a.key; }));
                    expanded[cardKey(ctx, 'end:' + key)] = true;
                    actions.push({ key: key, label: label, outcome: nextOutcome, style: 'danger', roles: [] });
                }, { rerender: true });
            }));
            $body.append($section);
        }
    };

    const NOTIFY_FILL_INS = '{number}, {service}, {applicant}, {name} (the person told), {actor} (who acted), {action} (the button), '
        + '{remarks}, {date}, {link}, {appointment.date}, {appointment.time}, {appointment.title}, {appointment.officer}, '
        + 'and any answer or report value, e.g. {data.plotNo} or {reports.<form id>.visitDate}.';

    /**
     * One message of a Notify step or of a workflow notification: who is told, how, and what it says (its own SMS text
     * and DLT template). write(mutate, rerender) changes the message. options.first: the step's own message (older
     * single recipient choice); options.events: a workflow notification on events (who had it before, who has it now).
     */
    function notifyMessageEditor(ctx, m, write, options) {
        options = options || {};
        const $wrap = $('<div></div>');
        const to = options.first ? M.notifyRecipients(m) : (m.to || []);
        const recipients = options.events
            ? [
                { value: 'applicant', text: 'The applicant' },
                { value: 'actor', text: 'The person who did it (the officer, supervisor or applicant)' },
                { value: 'nextOfficer', text: 'The officer who has it now (e.g. it was reassigned, transferred or taken back to)' },
                { value: 'previousOfficer', text: 'The officer who had it before (reassigned or taken back from; who transferred or sent it back; on withdrawal, who had it)' },
                { value: 'stepOfficer', text: 'The officer of a step' },
                { value: 'role', text: 'Users with role(s)' },
                { value: 'user', text: 'A specific user' }
            ]
            : [
                { value: 'applicant', text: 'The applicant' },
                { value: 'actor', text: 'The officer who took the action (e.g. who forwarded it)' },
                { value: 'nextOfficer', text: 'The next officer (the one picked or assigned at the step after this; else that step’s officers)' },
                { value: 'stepOfficer', text: 'The officer of an earlier step' },
                { value: 'role', text: 'Users with role(s)' },
                { value: 'user', text: 'A specific user' }
            ];
        $wrap.append(group('Send to', checkList(recipients, to, function (values) {
            write(function (msg) {
                msg.to = values;
                if (values.indexOf('role') < 0) { delete msg.roles; delete msg.permission; delete msg.jurisdictionLevel; delete msg.jurisdictionLevelName; delete msg.zoneLevel; }
                if (values.indexOf('user') < 0) { delete msg.userId; delete msg.userName; }
                if (values.indexOf('stepOfficer') < 0) { delete msg.stepNodeId; }
                if (values.indexOf('applicant') < 0) {
                    delete msg.applicantMobileField; delete msg.applicantEmailField; delete msg.applicantNameField; delete msg.applicantContact;
                }
            }, true);
        }), 'Tick any number. Officer to officer: e.g. "the officer who took the action" and "the next officer". '
            + 'Nobody is told twice by one message, and the person who acted only when ticked. People needing another text or DLT template: add a message.', 'notifyTo'));

        if (to.indexOf('applicant') >= 0) {
            $wrap.append(group('Applicant’s contact', applicantContactEditor(ctx, m, write),
                'For forms filled on behalf of a citizen (VLE, officer): the questions holding the applicant’s mobile and email are texted '
                + 'and emailed. None chosen: the contact of the account that filed the application. The Sikkim GO app message goes to that account.'));
        }
        if (to.indexOf('stepOfficer') >= 0) {
            const steps = ctx.nodes().filter(function (n) { return n.type === 'review' || n.type === 'generateDocument'; });
            $wrap.append(group(options.events ? 'Step' : 'Earlier step', selectInput([{ value: '', text: 'Choose the step…' }].concat(steps.map(function (n) {
                return { value: n.id, text: n.name };
            })), m.stepNodeId || '', function (value) {
                write(function (msg) { msg.stepNodeId = value || undefined; });
            }), 'The officer who last acted at that step on this application (else who has it there now).'));
        }
        if (to.indexOf('role') >= 0) {
            $wrap.append(group('Roles', rolesList(ctx, m.roles, function (roles) {
                write(function (msg) { msg.roles = roles; });
            })));
            $wrap.append(group('Also require permission (optional)', permissionSelect(ctx, m.permission, function (value) {
                write(function (msg) { msg.permission = value || undefined; });
            })));
            $wrap.append(group('Jurisdiction', jurisdictionSelect(ctx, m, function (mutate) { write(mutate); }),
                'Only users covering the application at this level, e.g. the District officers of the application’s district. None: everyone with the role.'));
        }
        if (to.indexOf('user') >= 0) {
            $wrap.append(group('User', userPicker(ctx, m, function (mutate, rerender) { write(mutate, rerender); })));
        }
        const channels = m.channels || [];
        $wrap.append(group('Send by', checkList([
            { value: 'email', text: 'Email' },
            { value: 'sms', text: 'SMS' },
            { value: 'app', text: 'Sikkim GO app and portal' }
        ], channels, function (values) {
            write(function (msg) {
                if (values.length) { msg.channels = values; } else { delete msg.channels; }
                if (values.length && values.indexOf('sms') < 0) { delete msg.smsText; delete msg.smsTemplateId; }
            }, true);
        }), 'None ticked: every channel that is switched on for the site. A ticked channel still needs switching on there (email, SMS gateway, Sikkim GO).', 'notifyChannels'));

        const emailOrApp = !channels.length || channels.indexOf('email') >= 0 || channels.indexOf('app') >= 0;
        if (emailOrApp) {
            $wrap.append(group('Subject', textInput(m.subject, function (value) { write(function (msg) { msg.subject = value; }); })));
            $wrap.append(group('Message', textInput(m.message, function (value) {
                write(function (msg) { msg.message = value; });
            }, { multiline: true }), 'The email and Sikkim GO message. Fill-ins: ' + NOTIFY_FILL_INS));
        }
        if (!channels.length || channels.indexOf('sms') >= 0) {
            $wrap.append(group('SMS text (DLT)', textInput(m.smsText, function (value) {
                write(function (msg) { msg.smsText = value || undefined; });
            }, { multiline: true, placeholder: 'e.g. Dear Applicant, your application {number} is {action}. Reason: {remarks}. Govt of Sikkim' }),
            'Word for word as registered on DLT, with the same fill-ins where the template has its variables (each is cut to 30 characters). '
            + 'Empty: the site’s SMS text for Notify steps, if any. A {link} must be whitelisted on DLT.', 'notifySms'));
            $wrap.append(group('DLT template id', textInput(m.smsTemplateId, function (value) {
                write(function (msg) { msg.smsTemplateId = value || undefined; });
            }), 'The template id DLT gave this text.'));
        }
        return $wrap;
    }

    const WORKFLOW_EVENTS = [
        { value: 'returned', text: 'Returned to the applicant (any step’s return button)' },
        { value: 'held', text: 'Put on hold' },
        { value: 'sentBack', text: 'Sent back to the officer who sent it' },
        { value: 'transferred', text: 'Transferred to another officer' },
        { value: 'consulted', text: 'Marked to an officer for remarks' },
        { value: 'replied', text: 'Remarks sent back by the officer it was marked to' },
        { value: 'jurisdictionChanged', text: 'Jurisdiction changed (another district, office…)' },
        { value: 'pulled', text: 'Pulled by an officer' },
        { value: 'released', text: 'Released back to the pool' },
        { value: 'reassigned', text: 'Reassigned by a supervisor' },
        { value: 'takenBack', text: 'Taken back by a supervisor' },
        { value: 'recalled', text: 'Taken back from the applicant' },
        { value: 'resubmitted', text: 'Resubmitted by the applicant' },
        { value: 'withdrawn', text: 'Withdrawn by the applicant' }
    ];

    let openNotification = null; // the workflow notification kept open when the panel redraws

    /** The workflow's own notifications on events (graph.notifications), on the workflow panel. */
    function workflowNotificationsSection(ctx) {
        const $section = $('<div class="wf-section"></div>').append(sectionTitle('Notifications on events'));
        $section.append($('<div class="form-text mb-2"></div>').text('Messages sent whenever something happens at any step (or the steps chosen): '
            + 'actions with no arrow to a Notify step (reassign, take back, recall, pull, release, resubmit, withdraw), or every use of a kind of button '
            + '(every return to the applicant, transfer…). A button’s own dashed arrow to a Notify step also still sends; use one or the other.'));
        const list = ctx.notifications();
        const save = function (mutate, rerender) {
            const current = ctx.notifications();
            mutate(current);
            ctx.setNotifications(current, rerender);
        };
        const officerSteps = ctx.nodes().filter(function (n) { return n.type === 'review' || n.type === 'generateDocument' || n.type === 'applicantAction'; });

        list.forEach(function (rule, index) {
            const writeRule = function (mutate, rerender) {
                openNotification = index;
                save(function (all) { mutate(all[index]); }, rerender);
            };
            const events = rule.events || [];
            const summary = (rule.name || 'Notification ' + (index + 1)) + ' — '
                + (events.length ? events.map(function (e) {
                    const known = WORKFLOW_EVENTS.filter(function (x) { return x.value === e; })[0];
                    return known ? known.text.split(' (')[0].toLowerCase() : e;
                }).join(', ') : 'not set') + (rule.disabled ? ' (off)' : '');
            const $card = moreOptions(summary, openNotification === index);
            $card.on('toggle', function () { if (this.open) { openNotification = index; } });

            $card.append(group('Name (for you)', textInput(rule.name, function (value) {
                writeRule(function (r) { r.name = value || undefined; });
            }, { placeholder: 'e.g. Tell the officer when reassigned' })));
            $card.append(group('Send when', checkList(WORKFLOW_EVENTS, events, function (values) {
                writeRule(function (r) { r.events = values; }, true);
            })));
            $card.append(group('Only at these steps (optional)', checkList(officerSteps.map(function (n) { return { value: n.id, text: n.name }; }),
                rule.nodeIds || [], function (values) {
                    writeRule(function (r) { if (values.length) { r.nodeIds = values; } else { delete r.nodeIds; } });
                }, 'No steps yet.'), 'None ticked: at any step. The step acted on (for a resubmission or recall, the step that returned it).'));
            $card.append(checkbox('Switched off', rule.disabled, function (on) {
                writeRule(function (r) { r.disabled = on || undefined; }, true);
            }));

            const messages = rule.messages || [];
            messages.forEach(function (m, mi) {
                const $message = $('<div class="wf-section"></div>').append(sectionTitle('Message ' + (mi + 1)));
                if (messages.length > 1) {
                    $message.append(button('<i class="fa fa-trash"></i> Remove this message', 'btn-link text-danger p-0 mb-2', function () {
                        writeRule(function (r) { r.messages.splice(mi, 1); }, true);
                    }));
                }
                $message.append(notifyMessageEditor(ctx, m, function (mutate, rerender) {
                    writeRule(function (r) { mutate(r.messages[mi]); }, rerender);
                }, { events: true }));
                $card.append($message);
            });
            $card.append(button('<i class="fa fa-plus"></i> Add a message (other people, another DLT template)', 'btn-outline-secondary mt-1 me-2', function () {
                writeRule(function (r) { r.messages = (r.messages || []).concat([{ to: [] }]); }, true);
            }));
            $card.append(button('<i class="fa fa-trash"></i> Delete this notification', 'btn-outline-danger mt-1', function () {
                openNotification = null;
                save(function (all) { all.splice(index, 1); }, true);
            }));
            $section.append($card);
        });

        $section.append(button('<i class="fa fa-plus"></i> Add a notification', 'btn-outline-primary', function () {
            openNotification = list.length;
            save(function (all) { all.push({ events: [], messages: [{ to: [] }] }); }, true);
        }));
        if (ctx.readOnly) {
            $section.find('input, select, textarea, button').prop('disabled', true);
        }
        return $section;
    }

    function renderNode($body, ctx) {
        $body.empty();
        ctx.node.params = ctx.node.params || {};
        const renderer = RENDERERS[ctx.node.type];
        if (renderer) {
            renderer(ctx, $body);
        } else {
            $body.append(nameField(ctx), $('<p class="wf-empty"></p>').text('This step type has no settings form in the designer yet.'));
        }
        $body.append($('<div class="wf-item-key mt-3"></div>').text('Step id: ' + ctx.node.id));
        if (ctx.readOnly) {
            $body.find('input, select, textarea, button').prop('disabled', true);
        }
    }

    /** Workflow-level panel shown when no step is selected. */
    function renderWorkflow($body, ctx) {
        $body.empty();
        const meta = ctx.meta;

        $body.append(group('Workflow name', textInput(meta.name, function (value) { ctx.updateMeta({ name: value }); })));
        $body.append(group('Description', textInput(meta.description, function (value) { ctx.updateMeta({ description: value }); }, { multiline: true })));

        const $form = selectInput([{ value: '', text: 'Loading…' }], ctx.fieldFormId(), function (value) { ctx.setFieldFormId(value); });
        ctx.lookups.forms().then(function (res) {
            $form.empty().append($('<option value=""></option>').text('None'));
            lookupItems(res).forEach(function (f) { $form.append($('<option></option>').val(f.value).text(f.text)); });
            $form.val(ctx.fieldFormId() || '');
        });
        $body.append(group('Form for field lists', $form, 'Lists the fields in conditions, editable fields, fields to set and date pickers of every step. '
            + 'Defaults to the form of the service using this workflow.', 'fieldForm'));

        if (ctx.notifications) {
            $body.append(workflowNotificationsSection(ctx));
        }

        const counts = ctx.nodes().reduce(function (acc, n) { acc[n.type] = (acc[n.type] || 0) + 1; return acc; }, {});
        $body.append(sectionTitle('Overview'));
        $body.append($('<div class="small"></div>').text(ctx.nodes().length + ' steps · ' + (counts.review || 0) + ' officer reviews · ' + (counts.end || 0) + ' end steps'));
        $body.append($('<p class="wf-empty mt-2"></p>').text(ctx.readOnly
            ? 'Select a step to see its settings.'
            : 'Select a step to edit it. Delete removes the selected step or connection.'));

        if (ctx.timeline) {
            $body.append(sectionTitle('Application history'));
            const $list = $('<ul class="wf-timeline"></ul>');
            ctx.timeline.forEach(function (entry) {
                const when = new Date(entry.performedOn).toLocaleString();
                const what = entry.actionLabel || entry.eventType;
                const $item = $('<li></li>').append($('<div class="fw-semibold"></div>').text(what));
                $item.append($('<div class="wf-timeline-meta"></div>').text((entry.actorName || 'System') + ' · ' + when));
                if (entry.remarks) {
                    $item.append($('<div></div>').text('“' + entry.remarks + '”'));
                }
                $list.append($item);
            });
            $body.append($list);
        }

        if (ctx.readOnly) {
            $body.find('input, textarea').prop('disabled', true);
        }
    }

    window.WorkflowSettings = { renderNode: renderNode, renderWorkflow: renderWorkflow };
})(window, jQuery);
