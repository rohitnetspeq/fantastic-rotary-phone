/* Client-side knowledge of step types: outputs, labels, defaults and card summaries.
   Mirrors the server handlers (ATOGRegistration.Workflow/Services/Handlers) — the server validator stays authoritative. */
(function (window) {
    'use strict';

    const CATEGORY_CLASS = {
        Trigger: 'wf-cat-trigger',
        Officer: 'wf-cat-officer',
        Applicant: 'wf-cat-applicant',
        Logic: 'wf-cat-logic',
        Automation: 'wf-cat-automation',
        External: 'wf-cat-external',
        Flow: 'wf-cat-flow'
    };

    /* Every action has an arrow handle. "Forward / Approve / Reject" must be connected: the arrow decides where the
       application goes. For the others the engine decides where it goes (back to the sender, to the applicant, …);
       their arrow is optional and leads to Notify / Update Fields steps that also run (drawn dashed). */
    const ACTION_KINDS = [
        { value: 'wired', text: 'Forward / Approve / Reject — goes where its arrow points' },
        { value: 'sender', text: 'Return to sender (the step and officer that sent it)' },
        { value: 'applicant', text: 'Return to applicant for correction' },
        { value: 'hold', text: 'Put on hold (applicant makes changes and resubmits)' },
        { value: 'chooseStep', text: 'Send to a step the officer chooses' },
        { value: 'consult', text: 'Mark to another officer for remarks' },
        { value: 'transfer', text: 'Transfer to another officer' },
        { value: 'jurisdiction', text: 'Change jurisdiction (another location or district)' },
        { value: 'stay', text: 'Record only (note, report, waiver…) — the application stays here' },
        { value: 'openPage', text: 'Open a page of your own (it takes over)' },
        { value: 'edit', text: 'Edit some answers (authorised officers; every change recorded)' }
    ];

    /** Short text for an action's behaviour (collapsed action cards). */
    const ACTION_KIND_SHORT = {
        wired: 'Moves along its arrow',
        sender: 'Back to sender',
        applicant: 'Back to applicant',
        hold: 'On hold',
        chooseStep: 'Officer picks the step',
        consult: 'Mark to officer',
        transfer: 'Transfer',
        jurisdiction: 'Changes jurisdiction',
        stay: 'Records, stays here',
        openPage: 'Opens a page'
    };

    /** Action kinds whose arrow is optional (Notify / Update Fields only); mirrors ActionKinds.HasSideOutput. */
    const SIDE_OUTPUT_KINDS = ['sender', 'applicant', 'hold', 'chooseStep', 'consult', 'transfer', 'jurisdiction', 'stay'];

    const DYNAMIC_CHIPS = {
        sender: '↩ Sender',
        applicant: '↩ Applicant',
        chooseStep: '⇢ Choose step',
        consult: '✉ Mark to',
        transfer: '⇄ Transfer',
        jurisdiction: '⌖ Jurisdiction',
        hold: '⏸ Hold',
        openPage: '↗ Page'
    };

    const WAIT_STATUSES = [
        { value: 'UnderReview', text: 'Under review' },
        { value: 'Submitted', text: 'Submitted' },
        { value: 'InProgress', text: 'In progress' },
        { value: 'ApprovedPaymentPending', text: 'Approved – payment pending' },
        { value: 'GenerationPending', text: 'Approved – certificate pending' }
    ];
    const OUTCOMES = ['Approved', 'Completed', 'Rejected', 'Withdrawn'];
    const END_ACTION_OUTCOMES = [{ value: 'Rejected', text: 'Rejected' }, { value: 'Cancelled', text: 'Cancelled' }];
    const END_ACTION_BEHAVIOURS = [
        { value: 'status', text: 'Change the status (remarks popup)' },
        { value: 'reopen', text: 'Reopen at a step (undo: back to an officer)' },
        { value: 'issue', text: 'Issue the licence / documents (e.g. Generate licence; once)' },
        { value: 'edit', text: 'Edit some answers (authorised officers; every change recorded)' },
        { value: 'openPage', text: 'Open a page of your own (it takes over)' }
    ];

    /** What each End outcome means (the engine's final statuses; custom names come from Workflows → Statuses). */
    const OUTCOME_HELP = {
        Approved: 'Granted: the application is marked approved (certificates, validity dates).',
        Completed: 'Finished without a grant decision, e.g. information recorded or acknowledged.',
        Rejected: 'Refused: remarks are required on the action that leads here.',
        Withdrawn: 'Closed because the applicant withdrew (or a deadline passed).'
    };
    /** Zone levels of older workflows (assign.zoneLevel); new settings name a jurisdiction level (jurisdictionLevel). */
    const ZONE_NAMES = { 0: 'State', 1: 'District', 2: 'Block', 3: 'GPU' };

    function params(node) {
        return node.params || {};
    }

    function zoneName(level) {
        if (level === undefined || level === null) {
            return 'State';
        }
        return typeof level === 'number' ? ZONE_NAMES[level] || 'State' : level;
    }

    /** Output handles in display order (required ones and optional "also do" ones, see optionalOutputs). */
    /** Who a Notify step tells: its list, or the single choice of older workflows. */
    function notifyRecipients(p) {
        return (p.to && p.to.length) ? p.to : [p.recipients || 'applicant'];
    }

    const NOTIFY_SHORT = { applicant: 'applicant', actor: 'officer who acted', nextOfficer: 'next officer', stepOfficer: 'earlier step’s officer', previousOfficer: 'officer who had it' };

    function outputs(node) {
        const p = params(node);
        switch (node.type) {
            case 'applicationSubmitted':
            case 'notify':
            case 'updateFields':
                return ['next'];
            case 'review':
                return (p.actions || []).filter(function (a) {
                    const kind = a.kind || 'wired';
                    return kind === 'wired' || SIDE_OUTPUT_KINDS.indexOf(kind) >= 0;
                }).map(function (a) { return a.key; });
            case 'end':
                return ['finished'];
            case 'applicantAction':
                // "expired" only when the step expires after its deadline (otherwise reminders only)
                return p.onDeadline === 'expire' && Number(p.deadlineDays) > 0 ? ['resubmitted', 'expired'] : ['resubmitted'];
            case 'waitForEvent':
                // plus the officers' "stay" buttons (optional arrows)
                return ['done'].concat((p.officerActions || []).map(function (a) { return a.key; }));
            case 'waitPeriod':
                // "period over" plus each early action (all wired)
                return ['elapsed'].concat((p.actions || []).map(function (a) { return a.key; }));
            case 'generateDocument':
                return ['generated'];
            case 'condition':
                return (p.cases || []).map(function (c) { return c.key; }).concat(['default']);
            default:
                return [];
        }
    }

    /** Outputs that may stay unconnected; their arrows lead only to Notify / Update Fields steps (mirrors GetOptionalOutputs). */
    function optionalOutputs(node) {
        const p = params(node);
        if (node.type === 'end') {
            return ['finished'];
        }
        if (node.type === 'review') {
            return (p.actions || []).filter(function (a) { return SIDE_OUTPUT_KINDS.indexOf(a.kind) >= 0; }).map(function (a) { return a.key; });
        }
        if (node.type === 'waitForEvent') {
            return (p.officerActions || []).map(function (a) { return a.key; });
        }
        return [];
    }

    function outputLabel(node, key) {
        const p = params(node);
        if (node.type === 'waitForEvent' && key !== 'done') {
            const officer = (p.officerActions || []).find(function (a) { return a.key === key; });
            return officer ? officer.label || key : key;
        }
        if (node.type === 'review' || (node.type === 'waitPeriod' && key !== 'elapsed')) {
            const action = (p.actions || []).find(function (a) { return a.key === key; });
            return action ? action.label || key : key;
        }
        if (node.type === 'condition' && key !== 'default') {
            const c = (p.cases || []).find(function (x) { return x.key === key; });
            return c ? c.label || key : key;
        }
        const labels = { next: 'next', resubmitted: 'resubmitted', expired: 'deadline passed', elapsed: 'period over', paid: 'paid', generated: 'generated', default: 'otherwise', finished: 'after finishing' };
        return labels[key] || key;
    }

    function hasInput(type) {
        return type !== 'applicationSubmitted';
    }

    function assigneeSummary(assign) {
        if (!assign) {
            return 'Not assigned';
        }
        const zone = assign.jurisdictionLevel ? (assign.jurisdictionLevelName || assign.jurisdictionLevel) : zoneName(assign.zoneLevel);
        const org = { applicant: ' · applicant\'s unit', applicantParent: ' · unit above applicant\'s', fixed: ' · set units' }[assign.orgUnitFrom] || '';
        const where = (zone && zone !== 'State' ? ' · ' + zone : '') + org + ((assign.designationIds || []).length ? ' · designation' : '');
        switch (assign.by) {
            case 'permission': return (assign.permission || 'Permission?') + where;
            case 'user': return assign.userName || 'Specific user';
            case 'previousActor': return 'Officer of an earlier step';
            default: return ((assign.roles || []).join(', ') || 'Select role') + where;
        }
    }

    function summary(node) {
        const p = params(node);
        switch (node.type) {
            case 'applicationSubmitted': return 'Starts the workflow';
            case 'review': return assigneeSummary(p.assign);
            case 'generateDocument': return (p.documentLabel || 'Document') + ' · ' + assigneeSummary(p.assign);
            case 'applicantAction': return 'Applicant: ' + ({ upload: 'upload documents', acknowledge: 'acknowledge', provide: 'provide information' }[p.kind] || 'correct')
                + (Number(p.deadlineDays) > 0 ? ' · ' + p.deadlineDays + ' day(s)' + (p.onDeadline === 'expire' ? ', then expires' : '') : '');
            case 'waitPeriod': return 'Waits ' + (p.days || '?') + ' day(s) from ' + (p.countFrom === 'fields' ? 'date field(s)' : 'arrival')
                + ((p.actions || []).length ? ' · may end early' : '');
            case 'waitForEvent': return 'Waits for: ' + (p.label || p.eventKey || 'event') + (p.eventKey ? ' (' + p.eventKey + ')' : '');
            case 'condition': return (p.cases || []).length + ' case(s) + otherwise';
            case 'notify': return 'Notify ' + [p].concat(p.messages || []).map(function (m, i) {
                return (i === 0 ? notifyRecipients(m) : m.to || []).map(function (r) {
                    return r === 'role' ? (m.roles || []).join(', ') || 'role' : r === 'user' ? m.userName || 'a user' : NOTIFY_SHORT[r] || r;
                }).join(', ');
            }).filter(Boolean).join(' · ');
            case 'updateFields': return 'Sets ' + ((p.setFields || []).map(function (f) { return f.field; }).filter(Boolean).join(', ') || 'fields');
            case 'end': return 'Outcome: ' + (p.outcome || 'Completed');
            default: return node.type;
        }
    }

    function chips(node) {
        if (node.type === 'end') {
            return (params(node).afterEndActions || []).map(function (a) { return (a.behaviour === 'openPage' ? '↗ ' : '⟲ ') + (a.label || a.outcome); });
        }
        if (node.type !== 'review') {
            return [];
        }
        const result = (params(node).actions || [])
            .filter(function (a) { return DYNAMIC_CHIPS[a.kind]; })
            .map(function (a) { return DYNAMIC_CHIPS[a.kind]; });
        return params(node).requirePull ? ['⇣ pull first'].concat(result) : result;
    }

    function defaultParams(type) {
        switch (type) {
            case 'review':
                return {
                    assign: { by: 'role', roles: [], zoneLevel: 'State', strategy: 'pool', pick: 'leastLoaded' },
                    formAccess: 'readOnly',
                    actions: [
                        { key: 'forward', kind: 'wired', label: 'Approve & Forward', style: 'primary' },
                        { key: 'return_applicant', kind: 'applicant', label: 'Return to Applicant', remarks: true, style: 'warning' },
                        { key: 'reject', kind: 'wired', label: 'Reject', remarks: true, style: 'danger' }
                    ]
                };
            case 'applicantAction':
                return { kind: 'correction', editableFields: [] };
            case 'waitForEvent':
                return { eventKey: 'payment', label: 'Fee payment', applicantActs: true, waitStatus: 'UnderReview', instructions: 'Please pay the fee to continue.' };
            case 'waitPeriod':
                return { days: 20, countFrom: 'arrival', dateFields: [], waitStatus: 'UnderReview', actions: [] };
            case 'generateDocument':
                return { documentLabel: 'Certificate', assign: { by: 'role', roles: [], zoneLevel: 'State', strategy: 'pool', pick: 'leastLoaded' } };
            case 'condition':
                return { cases: [{ key: 'case_1', label: 'Case 1', when: { all: [{ field: '', op: 'eq', value: '' }] } }] };
            case 'notify':
                return { to: ['applicant'], roles: [], subject: '', message: '' };
            case 'updateFields':
                return { setFields: [] };
            case 'end':
                return { outcome: 'Approved' };
            default:
                return {};
        }
    }

    function defaultName(type, descriptor) {
        const names = {
            applicationSubmitted: 'Application Submitted',
            review: 'Verification',
            applicantAction: 'Applicant Action',
            waitForEvent: 'Wait for Payment',
            waitPeriod: 'Objection Period',
            generateDocument: 'Generate Certificate',
            condition: 'Condition',
            notify: 'Notify',
            updateFields: 'Update Fields',
            end: 'Approved'
        };
        return names[type] || (descriptor && descriptor.label) || type;
    }

    /** Lower-case slug, unique among the given keys. */
    function uniqueKey(text, existing) {
        let base = String(text || 'item').toLowerCase().replace(/[^a-z0-9]+/g, '_').replace(/^_+|_+$/g, '') || 'item';
        if (base === 'default') {
            base = 'case_default';
        }
        let key = base;
        let n = 2;
        while (existing.indexOf(key) >= 0) {
            key = base + '_' + n++;
        }
        return key;
    }

    function escapeHtml(value) {
        return String(value === undefined || value === null ? '' : value)
            .replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;')
            .replace(/"/g, '&quot;').replace(/'/g, '&#39;');
    }

    /**
     * Form fields marked "Filled later" that no step unlocks: an applicant step's fields, an officer step's editable
     * fields, or the fields a return / hold lets the officer pick (none listed = any field). Such fields never appear.
     */
    function filledLaterNotUnlocked(graph, fields) {
        const later = (fields || []).filter(function (f) { return f.filledLater; });
        if (!later.length) {
            return [];
        }
        const unlocked = {};
        let any = false;
        function add(names) { (names || []).forEach(function (n) { unlocked[n] = true; }); }
        (graph.nodes || []).forEach(function (node) {
            const p = node.params || {};
            if (node.type === 'applicantAction') {
                add(p.editableFields);
            } else if (node.type === 'review') {
                if (p.formAccess === 'editable') {
                    add(p.editableFields);
                }
                (p.actions || []).forEach(function (a) {
                    if (a.pickFields && (a.kind === 'applicant' || a.kind === 'hold')) {
                        if ((a.pickableFields || []).length) { add(a.pickableFields); } else { any = true; }
                    }
                });
            }
        });
        return any ? [] : later.filter(function (f) { return !unlocked[f.name]; });
    }

    window.WorkflowModel = {
        CATEGORY_CLASS: CATEGORY_CLASS,
        ACTION_KINDS: ACTION_KINDS,
        ACTION_KIND_SHORT: ACTION_KIND_SHORT,
        OUTCOME_HELP: OUTCOME_HELP,
        WAIT_STATUSES: WAIT_STATUSES,
        OUTCOMES: OUTCOMES,
        END_ACTION_OUTCOMES: END_ACTION_OUTCOMES,
        END_ACTION_BEHAVIOURS: END_ACTION_BEHAVIOURS,
        outputs: outputs,
        notifyRecipients: notifyRecipients,
        optionalOutputs: optionalOutputs,
        outputLabel: outputLabel,
        hasInput: hasInput,
        summary: summary,
        chips: chips,
        zoneName: zoneName,
        defaultParams: defaultParams,
        defaultName: defaultName,
        uniqueKey: uniqueKey,
        filledLaterNotUnlocked: filledLaterNotUnlocked,
        escapeHtml: escapeHtml
    };
})(window);
