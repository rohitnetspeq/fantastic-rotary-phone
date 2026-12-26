/* Fee line dialog shared by Payments → Fees and Licences → Renewal fees. Loads the server-rendered _pvFeeForm
   (unobtrusive validation, ModelState on save), shows the inputs of the chosen kind (.pay-fee-k<N>), edits the
   price list / slabs into the hidden TableJson, and lets the questions be picked instead of typed: dropdowns of the
   form's questions (the service's linked form, or one chosen in "Questions from"), the columns of a row list,
   renewal values, a condition builder for "Applies when" and "Fill from the question's choices".
   FeeLineDialog.describe(line) is the amount column of the lists. */
(function (window, $) {
    'use strict';

    const BASE = '/Admin/PaymentSettings/';
    const KINDS = { 1: 'Fixed', 2: 'Rate ×', 3: 'From form', 4: 'Price list', 5: 'Slabs', 6: 'Percent', 7: 'Formula' };
    const APPLIES = { 0: '', 1: 'New only', 2: 'Renewals only' };
    const fieldCache = {};

    function money(amount) {
        return '₹' + Number(amount || 0).toLocaleString('en-IN', { minimumFractionDigits: 2, maximumFractionDigits: 2 });
    }

    function toast(type, message) {
        if (window.toastr) {
            window.toastr[type](message);
        } else {
            window.alert(message);
        }
    }

    /**
     * The questions of the service's linked form, or of <formId> when given:
     * { formId, fields: [{ name, title, type, inputType, choices: [{ value, text }], columns: [...] }] }.
     */
    function loadFields(serviceCode, formId) {
        const key = serviceCode + '|' + (formId || '');
        if (!fieldCache[key]) {
            fieldCache[key] = new Promise(function (resolve) {
                $.ajax({ url: BASE + 'FormFields', data: { serviceCode: serviceCode, formId: formId || '' }, cache: false })
                    .done(function (res) {
                        resolve({ formId: (res && res.formId) || null, fields: res && res.success && Array.isArray(res.data) ? res.data : [] });
                    })
                    .fail(function () { resolve({ formId: null, fields: [] }); });
            });
        }
        return fieldCache[key];
    }

    let formsPromise = null;
    let stageFormsPromise = null;

    /** Report forms officers fill at a step: [{ value, text }]. */
    function loadStageForms() {
        if (!stageFormsPromise) {
            stageFormsPromise = new Promise(function (resolve) {
                $.ajax({ url: BASE + 'StageForms', cache: false })
                    .done(function (res) { resolve(res && res.success && Array.isArray(res.data) ? res.data : []); })
                    .fail(function () { resolve([]); });
            });
        }
        return stageFormsPromise;
    }

    /** Application forms: [{ value, text }]. */
    function loadForms() {
        if (!formsPromise) {
            formsPromise = new Promise(function (resolve) {
                $.ajax({ url: BASE + 'Forms', cache: false })
                    .done(function (res) { resolve(res && res.success && Array.isArray(res.data) ? res.data : []); })
                    .fail(function () { resolve([]); });
            });
        }
        return formsPromise;
    }

    /** The form chosen earlier for a service without a linked form (this browser only). */
    function rememberedForm(serviceCode, value) {
        const key = 'payFeeForm:' + serviceCode;
        try {
            if (value !== undefined) {
                window.localStorage.setItem(key, value);
            }
            return window.localStorage.getItem(key) || '';
        } catch (err) {
            return '';
        }
    }

    function parseTable(json) {
        try {
            const rows = JSON.parse(json || '[]');
            return Array.isArray(rows) ? rows : [];
        } catch (err) {
            return [];
        }
    }

    function numberOrNull(value) {
        return value === '' || value === null || value === undefined ? null : Number(value);
    }

    // ------------------------------------------------------------------ table editors

    function priceRow(row) {
        return $('<tr></tr>')
            .append($('<td></td>').append($('<input class="form-control form-control-sm pay-price-value" maxlength="200" aria-label="Answer" />').val(row.value || '')))
            .append($('<td></td>').append($('<input type="number" min="0" step="0.01" class="form-control form-control-sm pay-price-amount" aria-label="Price" />').val(row.amount != null ? row.amount : '')))
            .append($('<td></td>').append('<button type="button" class="btn btn-sm btn-outline-danger pay-row-remove" aria-label="Remove"><i class="fa fa-times"></i></button>'));
    }

    function slabRow(row) {
        return $('<tr></tr>')
            .append($('<td></td>').append($('<input type="number" min="0" step="0.01" class="form-control form-control-sm pay-slab-upto" aria-label="Up to" />').val(row.upTo != null ? row.upTo : '')))
            .append($('<td></td>').append($('<input type="number" min="0" step="0.01" class="form-control form-control-sm pay-slab-amount" aria-label="Amount" />').val(row.amount != null ? row.amount : '')))
            .append($('<td class="text-center"></td>').append($('<input type="checkbox" class="form-check-input pay-slab-perunit" aria-label="Per unit" />').prop('checked', !!row.perUnit)))
            .append($('<td></td>').append('<button type="button" class="btn btn-sm btn-outline-danger pay-row-remove" aria-label="Remove"><i class="fa fa-times"></i></button>'));
    }

    /** Writes the visible table of the kind into TableJson; false (with a message) when a row is incomplete. */
    function collectTable($form) {
        const kind = $form.find('.pay-fee-kind').val();
        let rows = [];
        let problem = null;
        if (kind === '4') {
            $form.find('.pay-fee-prices tbody tr').each(function () {
                const value = $(this).find('.pay-price-value').val().trim();
                const amount = $(this).find('.pay-price-amount').val();
                if (!value && amount === '') {
                    return;
                }
                if (!value || amount === '') {
                    problem = 'Every price needs both the answer and the amount.';
                }
                rows.push({ value: value, amount: Number(amount) });
            });
            if (!rows.length) {
                problem = problem || 'Add at least one answer and its price.';
            }
        } else if (kind === '5') {
            $form.find('.pay-fee-slabs tbody tr').each(function () {
                const amount = $(this).find('.pay-slab-amount').val();
                const upTo = $(this).find('.pay-slab-upto').val();
                if (amount === '' && upTo === '') {
                    return;
                }
                if (amount === '') {
                    problem = 'Every slab needs its amount.';
                }
                rows.push({ upTo: numberOrNull(upTo), amount: Number(amount), perUnit: $(this).find('.pay-slab-perunit').is(':checked') });
            });
            if (!rows.length) {
                problem = problem || 'Add at least one slab.';
            }
        } else {
            rows = null;
        }
        if (problem) {
            toast('error', problem);
            return false;
        }
        $form.find('.pay-fee-table-json').val(rows ? JSON.stringify(rows) : '');
        return true;
    }

    // ------------------------------------------------------------------ dialog

    function applyKind($form) {
        const kind = $form.find('.pay-fee-kind').val();
        $form.find('[class*="pay-fee-k"]').each(function () {
            const classes = this.className.split(/\s+/).filter(function (c) { return /^pay-fee-k\d$/.test(c); });
            if (classes.length) {
                $(this).toggleClass('d-none', classes.indexOf('pay-fee-k' + kind) < 0);
            }
        });
        $form.find('.pay-fee-kind-help').text(KIND_HELP[kind] || '');
        $form.find('[data-kind-label-1], [data-kind-label-6]').each(function () {
            const $label = $(this);
            const text = $label.attr('data-kind-label-' + kind);
            if (text) {
                $label.text(text);
            }
        });
    }

    // Shown under "How the amount is worked out"
    const KIND_HELP = {
        '1': 'The same amount on every application, e.g. ₹500.',
        '2': 'A rate times a number the applicant entered, e.g. ₹10 × the plot area.',
        '3': 'The amount is a number entered in the form (e.g. a fee assessed by an officer).',
        '4': 'A price for each answer of a choice question, e.g. Hotel ₹5,000, Homestay ₹1,000.',
        '5': 'Bands of a number in the form, e.g. up to 100 sq ft ₹500, above that ₹1,000.',
        '6': 'A percentage of the lines above (or of a formula), e.g. 18% GST or a 10% late fee.',
        '7': 'Any calculation on the form answers; use the buttons below to build it.'
    };

    const LIST_TYPES = ['paneldynamic', 'matrixdynamic', 'matrixdropdown'];
    const RENEWAL = [
        ['renewal.daysLate', 'Days late'], ['renewal.monthsLate', 'Months late (begun)'], ['renewal.yearsLate', 'Years late (begun)'],
        ['renewal.inGrace', 'In the grace period'], ['renewal.afterGrace', 'After the grace period'], ['renewal.graceDays', 'Grace period (days)']
    ];

    function isList(f) {
        return LIST_TYPES.indexOf(String(f.type || '').toLowerCase()) >= 0;
    }

    function isNumber(f) {
        const type = String(f.type || '').toLowerCase();
        return ['number', 'range'].indexOf(String(f.inputType || '').toLowerCase()) >= 0
            || ['rating', 'expression', 'slider'].indexOf(type) >= 0;
    }

    function hasChoices(f) {
        return !!(f.choices && f.choices.length) || ['boolean'].indexOf(String(f.type || '').toLowerCase()) >= 0;
    }

    function choicesOf(f) {
        if (f.choices && f.choices.length) {
            return f.choices;
        }
        return String(f.type || '').toLowerCase() === 'boolean' ? [{ value: 'true', text: 'Yes' }, { value: 'false', text: 'No' }] : [];
    }

    /**
     * Everything a line can read: the form's questions (data.x; a report form's when the line reads one), the
     * application's questions too for such a line (application.x), the columns of the row list chosen for the line
     * (row.x), and the renewal values. Each: { path, label, field, group }.
     */
    function catalog(fields, rowsPath, applicationFields) {
        const entries = [];
        fields.forEach(function (f) {
            entries.push({ path: 'data.' + f.name, label: (f.title || f.name), field: f, group: 'Form questions' });
        });
        (applicationFields || []).forEach(function (f) {
            entries.push({ path: 'application.' + f.name, label: (f.title || f.name), field: f, group: 'Application form' });
        });
        const list = fields.filter(function (f) { return 'data.' + f.name === rowsPath; })[0];
        if (list && list.columns) {
            list.columns.forEach(function (c) {
                entries.push({ path: 'row.' + c.name, label: (c.title || c.name), field: c, group: 'Each row of ' + (list.title || list.name) });
            });
        }
        RENEWAL.forEach(function (r) {
            entries.push({ path: r[0], label: r[1], field: { name: r[0], type: r[0] === 'renewal.inGrace' || r[0] === 'renewal.afterGrace' ? 'boolean' : 'number', inputType: 'number' }, group: 'Renewal (renewals only)' });
        });
        return entries;
    }

    function optionText(e) {
        const f = e.field || {};
        const type = f.inputType && f.inputType !== 'text' ? f.inputType : f.type;
        return e.label + (e.path.indexOf('renewal.') === 0 ? '' : '  ·  ' + e.path.replace(/^(data|row|application)\./, '')) + (type && e.group !== 'Renewal (renewals only)' ? '  (' + type + ')' : '');
    }

    /** Fills a question dropdown: suited questions first (choices for price lists, numbers for rates and slabs). */
    function fillPathSelect($select, entries, kind, forRows) {
        const $input = $select.siblings('.pay-fee-path-input');
        const current = ($input.val() || '').trim();
        $select.empty();

        let groups;
        if (forRows) {
            $select.append($('<option></option>').val('').text('None: worked out once'));
            groups = [['Lists in the form', entries.filter(function (e) { return e.group === 'Form questions' && isList(e.field); })]];
        } else {
            $select.append($('<option></option>').val('').text('Choose a question…'));
            const suited = kind === '4' ? function (e) { return hasChoices(e.field); }
                : function (e) { return isNumber(e.field); };
            const usable = entries.filter(function (e) { return !isList(e.field); });
            const row = usable.filter(function (e) { return e.path.indexOf('row.') === 0; });
            const data = usable.filter(function (e) { return e.path.indexOf('data.') === 0; });
            groups = [
                [row.length ? row[0].group : '', row],
                [kind === '4' ? 'Questions with choices' : 'Number questions', data.filter(suited)],
                ['Other questions', data.filter(function (e) { return !suited(e); })],
                ['Renewal (renewals only)', kind === '4' ? [] : usable.filter(function (e) { return e.path.indexOf('renewal.') === 0; })]
            ];
        }
        groups.forEach(function (g) {
            if (!g[1].length) {
                return;
            }
            const $group = $('<optgroup></optgroup>').attr('label', g[0]);
            g[1].forEach(function (e) { $group.append($('<option></option>').val(e.path).text(optionText(e))); });
            $select.append($group);
        });
        $select.append($('<option></option>').val('__other').text('Other: type a path…'));

        const known = current === '' || $select.find('option').filter(function () { return this.value === current; }).length > 0;
        $select.val(known ? current : '__other');
        $input.toggleClass('d-none', known);
    }

    /** An answer as formula text: numbers and yes/no as they are, anything else quoted. */
    function literal(value, field) {
        const text = String(value).trim();
        if (/^(true|false)$/i.test(text)) {
            return text.toLowerCase();
        }
        if (text !== '' && !isNaN(Number(text)) && (isNumber(field || {}) || !hasChoices(field || {}))) {
            return text;
        }
        return "'" + text.replace(/\\/g, '\\\\').replace(/'/g, "\\'") + "'";
    }

    function prepare($form, serviceCode) {
        const $kind = $form.find('.pay-fee-kind');
        const rows = parseTable($form.find('.pay-fee-table-json').val());
        const $prices = $form.find('.pay-fee-prices tbody');
        const $slabs = $form.find('.pay-fee-slabs tbody');
        (($kind.val() === '4' && rows.length) ? rows : [{}]).forEach(function (r) { $prices.append(priceRow(r)); });
        (($kind.val() === '5' && rows.length) ? rows : [{}]).forEach(function (r) { $slabs.append(slabRow(r)); });

        applyKind($form);
        $form.find('.pay-fee-when-open').on('click', function () { $(this).addClass('d-none'); });
        $form.on('click', '.pay-row-remove', function () { $(this).closest('tr').remove(); });
        $form.find('.pay-fee-add-price').on('click', function () { $prices.append(priceRow({})); });
        $form.find('.pay-fee-add-slab').on('click', function () { $slabs.append(slabRow({})); });

        // "Insert question…" goes into the formula or condition last typed in
        let $target = $kind.val() === '7' ? $form.find('textarea[name="Formula"]') : $form.find('textarea[name="AppliesWhen"]');
        $form.find('.pay-fee-expr').on('focus', function () { $target = $(this); });
        $kind.on('change', function () {
            $target = $kind.val() === '7' ? $form.find('textarea[name="Formula"]') : $form.find('textarea[name="AppliesWhen"]');
        });
        /** Inserts at the cursor of the formula / condition last clicked in; caret: where the cursor goes in the text. */
        function insert(text, caret) {
            const el = $target.is(':visible') ? $target[0] : $form.find('textarea[name="AppliesWhen"]')[0];
            const start = el.selectionStart != null ? el.selectionStart : el.value.length;
            const end = el.selectionEnd != null ? el.selectionEnd : el.value.length;
            el.value = el.value.slice(0, start) + text + el.value.slice(end);
            el.focus();
            el.selectionStart = el.selectionEnd = start + (caret != null ? caret : text.length);
            $(el).trigger('change');
        }
        // Toolbar buttons keep the cursor where it was (no focus on the button)
        $form.find('.pay-fee-token').on('mousedown', function (e) { e.preventDefault(); }).on('click', function () {
            const caret = $(this).data('caret');
            insert($(this).attr('data-insert'), caret === undefined ? null : Number(caret));
        });
        $form.find('.pay-fee-insert').on('change', function () {
            const path = $(this).val();
            $(this).val('');
            if (path) {
                insert(path);
            }
        });

        // Numbers (amount, rate, percentage, minimum, maximum): fixed, or from the form → the hidden *Formula input
        const $nums = $form.find('.pay-num');
        function numParts($num) {
            return {
                mode: $num.find('.pay-num-mode'), value: $num.find('.pay-num-value'), pick: $num.find('.pay-num-pick'),
                formula: $num.find('.pay-num-formula'), custom: $num.nextAll('.pay-num-custom').first()
            };
        }
        function showNum($num) {
            const n = numParts($num);
            const fromForm = n.mode.val() === 'form';
            n.value.toggleClass('d-none', fromForm);
            n.pick.toggleClass('d-none', !fromForm);
            n.custom.toggleClass('d-none', !fromForm || n.pick.val() !== '__custom');
        }
        function fillNumPicks() {
            const numbers = entries.filter(function (e) { return isNumber(e.field) && !isList(e.field); });
            const others = entries.filter(function (e) { return !isNumber(e.field) && !isList(e.field) && e.path.indexOf('renewal.') !== 0; });
            $nums.each(function () {
                const n = numParts($(this));
                const current = (n.formula.val() || '').trim();
                n.pick.empty().append($('<option></option>').val('').text('Choose a question…'));
                [['Number questions', numbers.filter(function (e) { return e.path.indexOf('renewal.') !== 0; })],
                    ['Other questions', others], ['Renewal (renewals only)', numbers.filter(function (e) { return e.path.indexOf('renewal.') === 0; })]]
                    .forEach(function (g) {
                        if (!g[1].length) {
                            return;
                        }
                        const $group = $('<optgroup></optgroup>').attr('label', g[0]);
                        g[1].forEach(function (e) { $group.append($('<option></option>').val(e.path).text(optionText(e))); });
                        n.pick.append($group);
                    });
                n.pick.append($('<option></option>').val('__custom').text('A formula…'));
                const known = current === '' || n.pick.find('option').filter(function () { return this.value === current; }).length > 0;
                n.pick.val(known ? current : '__custom');
                if (!known) {
                    n.custom.val(current);
                }
                showNum($(this));
            });
        }
        $nums.each(function () {
            const $num = $(this);
            const n = numParts($num);
            n.mode.val((n.formula.val() || '').trim() ? 'form' : 'number');
            n.mode.on('change', function () {
                if (n.mode.val() === 'form') {
                    // The fixed number is not used: the amount must still post a number, bounds post none
                    n.value.val(n.value.attr('name') === 'Amount' ? '0' : '');
                    n.formula.val(n.pick.val() === '__custom' ? n.custom.val().trim() : n.pick.val() || '');
                } else {
                    n.formula.val('');
                }
                showNum($num);
            });
            n.pick.on('change', function () {
                n.formula.val(n.pick.val() === '__custom' ? n.custom.val().trim() : n.pick.val() || '');
                showNum($num);
                if (n.pick.val() === '__custom') {
                    n.custom.trigger('focus');
                }
            });
            n.custom.on('input change', function () { n.formula.val(n.custom.val().trim()); });
            showNum($num);
        });

        // Question dropdowns write the path into their (hidden) input; "Other" shows the input to type one
        $form.find('.pay-fee-path-select').on('change', function () {
            const $input = $(this).siblings('.pay-fee-path-input');
            const value = $(this).val();
            $input.toggleClass('d-none', value !== '__other');
            if (value === '__other') {
                $input.trigger('focus');
            } else {
                $input.val(value).trigger('change');
            }
        });

        let fields = [];
        let applicationFields = [];
        let entries = [];

        function entryOf(path) {
            return entries.filter(function (e) { return e.path === path; })[0] || null;
        }

        // Under each formula / condition: the same text with the questions' titles, to check it without the paths
        $form.find('.pay-fee-expr').each(function () {
            $('<div class="form-text pay-fee-readable"></div>').insertAfter(this);
        });
        function showReadable() {
            $form.find('.pay-fee-expr').each(function () {
                const text = ($(this).val() || '').trim();
                let named = false;
                const readable = text.replace(/\b(?:data|row|renewal|fee|application)\.[A-Za-z0-9_.]+/g, function (path) {
                    const entry = entryOf(path);
                    if (entry) {
                        named = true;
                        return '«' + entry.label + '»';
                    }
                    return path;
                });
                $(this).nextAll('.pay-fee-readable').first().text(named ? 'Reads as: ' + readable : '');
            });
        }
        $form.find('.pay-fee-expr').on('input change', showReadable);

        function refresh() {
            const rowsPath = ($form.find('input[name="RowsPath"]').val() || '').trim();
            entries = catalog(fields, rowsPath, applicationFields);
            fillPathSelect($form.find('#payFeeRowsSelect'), entries, $kind.val(), true);
            fillPathSelect($form.find('#payFeeFieldSelect'), entries, $kind.val(), false);
            $form.find('.pay-fee-path-hint').text(rowsPath
                ? 'Per row: choose a column of the row (row.…) or a question of the form.'
                : fields.length ? '' : 'No questions: choose the form under More options → "Questions listed from", or type a path with "Other".');

            const $insert = $form.find('.pay-fee-insert');
            const $when = $form.find('.pay-when-field');
            $insert.find('option:not(:first), optgroup').remove();
            $when.find('option:not(:first), optgroup').remove();
            const byGroup = {};
            entries.forEach(function (e) {
                if (!isList(e.field)) {
                    (byGroup[e.group] = byGroup[e.group] || []).push(e);
                }
            });
            Object.keys(byGroup).forEach(function (group) {
                const $a = $('<optgroup></optgroup>').attr('label', group);
                const $b = $('<optgroup></optgroup>').attr('label', group);
                byGroup[group].forEach(function (e) {
                    $a.append($('<option></option>').val(e.path).text(optionText(e)));
                    $b.append($('<option></option>').val(e.path).text(optionText(e)));
                });
                $insert.append($a);
                $when.append($b);
            });
            $insert.append($('<optgroup label="Other"></optgroup>').append($('<option value="subtotal">Subtotal of the lines above</option>')));
            fillNumPicks();
            showWhenChoices();
            showReadable();
        }

        $kind.on('change', function () { applyKind($form); refresh(); });
        $form.find('input[name="RowsPath"]').on('change', refresh);

        // Condition builder: question, comparison and answer → "… and …" in Applies when
        function showWhenChoices() {
            const entry = entryOf($form.find('.pay-when-field').val());
            const choices = entry ? choicesOf(entry.field) : [];
            const $choice = $form.find('.pay-when-choice').empty();
            choices.forEach(function (c) { $choice.append($('<option></option>').val(c.value).text(c.text || c.value)); });
            $choice.toggleClass('d-none', !choices.length);
            $form.find('.pay-when-value').toggleClass('d-none', choices.length > 0);
        }
        $form.find('.pay-when-field').on('change', showWhenChoices);
        $form.find('.pay-when-add').on('click', function () {
            const path = $form.find('.pay-when-field').val();
            if (!path) {
                toast('error', 'Choose the question the condition is on.');
                return;
            }
            const entry = entryOf(path);
            const $choice = $form.find('.pay-when-choice');
            const value = $choice.hasClass('d-none') ? $form.find('.pay-when-value').val() : $choice.val();
            if (String(value || '').trim() === '') {
                toast('error', 'Enter the answer to compare with.');
                return;
            }
            const op = $form.find('.pay-when-op').val();
            const condition = op === 'contains'
                ? 'contains(' + path + ', ' + literal(value, entry && entry.field) + ')'
                : path + ' ' + op + ' ' + literal(value, entry && entry.field);
            const $when = $form.find('textarea[name="AppliesWhen"]');
            const existing = ($when.val() || '').trim();
            $when.val(existing ? existing + ' and ' + condition : condition).trigger('change');
            $form.find('.pay-when-value').val('');
        });

        // Questions come from the service's form, or a form chosen here (remembered for the service in this browser);
        // a line that reads a report form takes that form's questions, with the application's as application.x
        const $source = $form.find('.pay-fee-source');
        const $from = $form.find('.pay-fee-from');
        const $fromId = $form.find('.pay-fee-from-id');
        function load(formId) {
            const reportId = ($fromId.val() || '').trim();
            $form.find('.pay-fee-from-note').toggleClass('d-none', !reportId);
            return Promise.all([loadFields(serviceCode, formId), reportId ? loadFields(serviceCode, reportId) : Promise.resolve(null)]).then(function (results) {
                fields = results[1] ? results[1].fields : results[0].fields;
                applicationFields = results[1] ? results[0].fields : [];
                refresh();
                return results[0];
            });
        }
        loadStageForms().then(function (reports) {
            const current = ($fromId.val() || '').trim();
            reports.forEach(function (f) { $from.append($('<option></option>').val(f.value).text('Report: ' + f.text)); });
            if (current && !reports.some(function (f) { return f.value === current; })) {
                $from.append($('<option></option>').val(current).text('Report form ' + current + ' (not found)'));
            }
            $from.val(current);
        });
        $from.on('change', function () {
            $fromId.val($from.val() || '');
            load($source.val());
        });
        Promise.all([load(rememberedForm(serviceCode)), loadForms()]).then(function (results) {
            const linked = results[0];
            const forms = results[1];
            $source.empty().append($('<option></option>').val('').text(forms.length ? 'Choose a form…' : 'No forms'));
            forms.forEach(function (f) { $source.append($('<option></option>').val(f.value).text(f.text)); });
            $source.val(linked.formId || '');
            $form.find('.pay-fee-source-note').text(linked.formId ? '' : 'This service has no linked form: choose the one its applications use, to list its questions.');
            if (!linked.formId) {
                $form.find('#payFeeMore').addClass('show');
            }
        });
        $source.on('change', function () {
            const formId = $source.val();
            rememberedForm(serviceCode, formId);
            $form.find('.pay-fee-source-note').text('');
            load(formId);
        });

        $form.find('.pay-fee-fill-choices').on('click', function () {
            const entry = entryOf(($form.find('input[name="FieldPath"]').val() || '').trim());
            const choices = entry ? choicesOf(entry.field) : [];
            if (!choices.length) {
                toast('error', 'Choose a question with choices (dropdown, radio, checkboxes, yes/no) first.');
                return;
            }
            const existing = {};
            $prices.find('tr').each(function () {
                const value = $(this).find('.pay-price-value').val().trim();
                if (value) {
                    existing[value.toLowerCase()] = true;
                } else {
                    $(this).remove();
                }
            });
            choices.forEach(function (c) {
                if (!existing[String(c.value).toLowerCase()]) {
                    $prices.append(priceRow({ value: c.value }));
                }
            });
        });

        $form.data('beforeSave', function () {
            let missing = false;
            $nums.filter(':visible').each(function () {
                const n = numParts($(this));
                if (n.mode.val() === 'form' && !(n.formula.val() || '').trim()) {
                    missing = true;
                }
            });
            if (missing) {
                toast('error', 'Choose the question (or write the formula) each "From the form" value comes from.');
                return false;
            }
            return collectTable($form);
        });
    }

    /**
     * Opens the dialog. options: { modal (bootstrap.Modal), $container, serviceCode, id, appliesTo, purpose, onSaved }.
     */
    function open(options) {
        const query = { serviceCode: options.serviceCode };
        if (options.id) {
            query.id = options.id;
        } else {
            if (options.appliesTo != null) {
                query.appliesTo = options.appliesTo;
            }
            if (options.purpose) {
                query.purpose = options.purpose;
            }
        }

        function show(html) {
            options.$container.html(html);
            const $form = options.$container.find('form');
            $.validator.unobtrusive.parse($form);
            prepare($form, options.serviceCode);
            $form.on('submit', function (e) {
                e.preventDefault();
                const beforeSave = $form.data('beforeSave');
                if (!$form.valid() || (beforeSave && !beforeSave())) {
                    return;
                }
                const $button = $form.find('[type="submit"]').prop('disabled', true);
                $.post($form.attr('action'), $form.serialize()).done(function (result) {
                    if (result && result.success === true) {
                        options.modal.hide();
                        toast('success', result.message || 'Saved.');
                        if (options.onSaved) {
                            options.onSaved();
                        }
                    } else if (result && result.success === false) {
                        toast('error', result.message);
                    } else {
                        show(result);
                    }
                }).fail(function () {
                    toast('error', 'The fee line could not be saved.');
                }).always(function () { $button.prop('disabled', false); });
            });
        }

        $.get(BASE + 'FeeForm?' + $.param(query)).done(function (response) {
            if (response && response.success === false) {
                toast('error', response.message);
                return;
            }
            show(response);
            options.modal.show();
        }).fail(function () { toast('error', 'The fee line could not be loaded.'); });
    }

    /** The amount column of a fee line list, as a jQuery fragment. */
    function describe(f) {
        let text;
        switch (f.kind) {
            case 1: text = f.amountFormula || money(f.amount); break;
            case 2: text = (f.amountFormula || money(f.amount)) + ' × ' + f.fieldPath; break;
            case 3: text = f.fieldPath; break;
            case 4: text = f.fieldPath + ': ' + parseTable(f.tableJson).map(function (p) { return p.value + ' ' + money(p.amount); }).join(', '); break;
            case 5: text = f.fieldPath + ': ' + parseTable(f.tableJson).map(function (s) {
                return (s.upTo == null ? 'above' : '≤ ' + s.upTo) + ' ' + money(s.amount) + (s.perUnit ? '/unit' : '');
            }).join(', '); break;
            case 6: text = (f.amountFormula ? '(' + f.amountFormula + ')' : f.amount) + '% of ' + (f.formula || 'the lines above'); break;
            default: text = f.formula || '';
        }
        const $cell = $('<div></div>')
            .append($('<span class="badge bg-light text-dark me-1"></span>').text(KINDS[f.kind] || '?'))
            .append($('<span class="small"></span>').text(text));
        if (f.rowsPath) {
            $cell.append($('<div class="small text-muted"></div>').text('for each row of ' + f.rowsPath));
        }
        if (f.appliesWhen) {
            $cell.append($('<div class="small text-muted font-monospace"></div>').text('when ' + f.appliesWhen));
        }
        if (APPLIES[f.appliesTo]) {
            $cell.append($('<span class="badge bg-info-subtle text-dark mt-1"></span>').text(APPLIES[f.appliesTo]));
        }
        if (f.code) {
            $cell.append($('<span class="badge bg-light text-muted mt-1 ms-1 font-monospace"></span>').text('fee.' + f.code));
        }
        return $cell;
    }

    /** The bounds column: fixed amounts, or where in the form they come from. */
    function bounds(f) {
        const min = f.minFormula || (f.minAmount != null ? money(f.minAmount) : '');
        const max = f.maxFormula || (f.maxAmount != null ? money(f.maxAmount) : '');
        return [min ? 'min ' + min : '', max ? 'max ' + max : ''].filter(Boolean).join(', ');
    }

    window.FeeLineDialog = { open: open, describe: describe, bounds: bounds, money: money };
})(window, jQuery);
