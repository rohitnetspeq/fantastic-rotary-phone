/* Report forms officers fill in a workflow (SurveyJS):
   - the step's form (e.g. an inspection report), in a dialog opened from a row in the workflow panel, with the task's
     buttons in its footer: the work every decision needs, filled before Approve / Forward;
   - an action's own form (e.g. rejection reasons, hold details), rendered in the action's dialog when its button is
     clicked: what only that decision needs.
   Each action says whether its form is required, optional or not asked (stageFormMode); workflow-actions.js checks it
   and posts the answers as StageFormData. Answers are autosaved (~/js/shared/form-autosave.js) until the action is
   taken. Saved reports in the history open read-only in a dialog. Needs the SurveyJS scripts on the page. */
(function (window, $) {
    'use strict';

    let current = null; // the step's form: { survey, form, autosave }
    let dialog = null;  // the open action's own form: { survey, form, action, autosave }
    let actionForms = {}; // formId → form (schema) of the actions' own forms

    function autosave(survey, scope, $host) {
        return window.FormAutosave ? window.FormAutosave.attach(survey, scope, { $host: $host }) : null;
    }

    function surveyAvailable() {
        return !!(window.Survey && window.Survey.Model);
    }

    function parse(json, fallback) {
        if (!json) {
            return fallback;
        }
        try {
            return typeof json === 'string' ? JSON.parse(json) : json;
        } catch (e) {
            return fallback;
        }
    }

    function createSurvey(form, readOnly) {
        const schema = parse(form.schemaJson, {});
        const survey = window.MasterLazyChoices
            ? window.MasterLazyChoices.attach(new window.Survey.Model(window.MasterLazyChoices.prepare(schema)))
            : new window.Survey.Model(schema);
        survey.showCompleteButton = false;
        survey.showTitle = false;
        survey.data = parse(form.dataJson, {});
        if (readOnly) {
            // A saved multi-page report reads as one page; while filling, its pages keep their Previous / Next
            survey.mode = 'display';
            survey.questionsOnPageMode = 'singlePage';
        } else if (window.DynamicFileUpload && typeof window.DynamicFileUpload.register === 'function') {
            // Files are uploaded as they are chosen, like the application form; the answers keep their addresses
            window.DynamicFileUpload.register(survey);
        }
        if (typeof survey.applyTheme === 'function') {
            try { survey.applyTheme({ themeName: 'modern', colorPalette: 'light' }); } catch (e) { /* default theme */ }
        }
        return survey;
    }

    /** "Suggested values" note under a form: the questions filled for the officer, who may change them. */
    function suggestedNote(survey, fields) {
        if (!fields || !fields.length) {
            return null;
        }
        const titles = fields.map(function (name) {
            const question = survey.getQuestionByName && survey.getQuestionByName(name);
            return question ? (question.title || name) : name;
        });
        return $('<div class="small text-muted mb-2 wf-suggested-note"></div>')
            .append($('<i class="fa fa-wand-magic-sparkles me-1"></i>'),
                document.createTextNode('Suggested, check and change if needed: ' + titles.join(', ') + '.'));
    }

    function renderInto($host, survey) {
        if (typeof $host.Survey === 'function') {
            $host.Survey({ model: survey });
        } else if (typeof survey.render === 'function') {
            survey.render($host[0]);
        }
    }

    /**
     * The step's form in a dialog (#wfStageForm, full screen on phones), opened from a row in the panel ($launcherHost)
     * that shows how far it is filled. The task's buttons ($buttons) stay in the panel; copies in the dialog's footer
     * close it and press them, so the officer can fill the form and act without leaving it. The survey is rendered when
     * the dialog first opens (widgets measure themselves), but exists from the start so a button can check it.
     */
    function mount(form, $launcherHost, $buttons) {
        $('#wfStageForm').remove();
        $launcherHost.find('.wf-stage-form-launcher').remove();

        const title = form.title || 'Step form';
        const hint = requiredHint($buttons);
        const required = hint.indexOf('Required') === 0;

        const $modal = $('<div class="modal fade wf-form-modal" id="wfStageForm" tabindex="-1" aria-hidden="true">' +
            '<div class="modal-dialog modal-lg modal-dialog-centered modal-dialog-scrollable modal-fullscreen-sm-down"><div class="modal-content">' +
            '<div class="modal-header"><div class="d-flex align-items-center gap-2 min-w-0">' +
            '<span class="wf-form-modal-icon"><i class="fa fa-clipboard-check"></i></span>' +
            '<div class="min-w-0"><h5 class="modal-title fw-semibold text-truncate"></h5><div class="small text-muted wf-form-modal-hint"></div></div></div>' +
            '<button type="button" class="btn-close" data-bs-dismiss="modal" aria-label="Close"></button></div>' +
            '<div class="modal-body"><div class="wf-stage-form-survey"></div></div>' +
            '<div class="modal-footer"><div class="small text-muted me-auto wf-form-modal-saved"><i class="fa fa-cloud me-1"></i>Saved on this device as you type</div>' +
            '<button type="button" class="btn btn-light" data-bs-dismiss="modal">Close</button></div>' +
            '</div></div></div>').appendTo(document.body);
        $modal.find('.modal-title').text(title);
        $modal.find('.wf-form-modal-hint').text(hint);
        const $host = $modal.find('.wf-stage-form-survey');
        const $footer = $modal.find('.modal-footer');

        // The task's buttons, repeated in the footer
        $buttons.each(function () {
            const $original = $(this);
            if ($original.prop('disabled')) {
                return;
            }
            $('<button type="button" class="wf-stage-form-act"></button>')
                .attr('class', ($original.attr('class') || '').replace('wf-panel-action', '') + ' wf-stage-form-act')
                .html($original.html())
                .on('click', function () {
                    $modal.one('hidden.bs.modal', function () { $original.trigger('click'); });
                    window.bootstrap.Modal.getOrCreateInstance($modal[0]).hide();
                })
                .appendTo($footer);
        });

        const $launcher = $('<div class="wf-form-launcher wf-stage-form-launcher"></div>')
            .append($('<span class="wf-form-launcher-icon"><i class="fa fa-clipboard-check"></i></span>'))
            .append($('<div class="wf-form-launcher-text"></div>')
                .append($('<div class="fw-semibold text-truncate"></div>').text(title))
                .append($('<div class="small text-muted wf-form-launcher-meta"></div>')))
            .append($('<button type="button" class="btn btn-sm btn-primary-purple wf-form-launcher-open"></button>'))
            .appendTo($launcherHost);
        $launcher.find('.wf-form-launcher-open').on('click', function () { open(false); });

        if (!surveyAvailable()) {
            $host.append($('<div class="alert alert-warning small mb-0"></div>').text('This page cannot show the form. Open the application from the applications list.'));
            current = null;
            $launcher.find('.wf-form-launcher-meta').text('Cannot be shown on this page');
            $launcher.find('.wf-form-launcher-open').text('Open');
            return;
        }
        const survey = createSurvey(form, false);
        const $note = suggestedNote(survey, form.suggestedFields);
        if ($note) {
            $host.before($note);
        }
        const taskId = $buttons.first().data('task-id');
        current = { survey: survey, form: form, taskId: taskId, $modal: $modal, rendered: false, validateOnShow: false };

        function refreshLauncher() {
            const answered = Object.keys(survey.data || {}).length;
            const state = answered ? 'In progress · ' + answered + ' answered' : 'Not started';
            $launcher.find('.wf-form-launcher-meta').text(state + ' · ' + (required ? hint : 'Optional'));
            $launcher.toggleClass('is-started', answered > 0);
            $launcher.find('.wf-form-launcher-open').html(answered
                ? '<i class="fa fa-pen me-1"></i>Continue' : '<i class="fa fa-pen-to-square me-1"></i>Fill form');
        }
        survey.onValueChanged.add(refreshLauncher);

        $modal.on('shown.bs.modal', function () {
            if (!current.rendered) {
                renderInto($host, survey);
                current.rendered = true;
            }
            if (current.validateOnShow) {
                current.validateOnShow = false;
                survey.validate(true, true);
            }
        });
        $modal.on('hide.bs.modal', function () {
            if (current && current.autosave && typeof current.autosave.flush === 'function') {
                current.autosave.flush();
            }
        });

        // Drafts are restored into the model on attach, so the launcher and a button's check see them before the dialog opens
        current.autosave = taskId ? autosave(survey, 'task:' + taskId + ':' + form.formId, $host) : null;
        refreshLauncher();

        if (window.location.hash === '#wfStageForm') {
            history.replaceState(null, '', window.location.pathname + window.location.search);
            open(false);
        }
    }

    /** Opens the step's form dialog; with showErrors, the questions still to answer are marked. */
    function open(showErrors) {
        if (!current || !current.$modal) {
            return;
        }
        current.validateOnShow = !!showErrors;
        const modal = window.bootstrap.Modal.getOrCreateInstance(current.$modal[0]);
        if (current.$modal.hasClass('show')) {
            if (showErrors) {
                current.survey.validate(true, true);
            }
            return;
        }
        modal.show();
    }

    /** Which buttons need the form, as a short line under the dialog's title. */
    function requiredHint($buttons) {
        const names = [];
        $buttons.each(function () {
            const action = $(this).data('action') || {};
            if (action.stageFormMode === 'required') {
                names.push(action.label);
            }
        });
        return names.length ? 'Required for: ' + names.join(', ') : 'Optional · saved with the action you take';
    }

    function hasAnswers() {
        return !!current && Object.keys(current.survey.data || {}).length > 0;
    }

    /**
     * Before the dialog of an action opens: true when the action may go ahead. A required form must be complete
     * (SurveyJS validation, which shows the errors on the form); an optional one is checked only once started.
     */
    function check(action) {
        const mode = action && action.stageFormMode;
        if (!mode || mode === 'hidden' || action.formId) {
            return true; // an action's own form is checked in its dialog (checkDialog)
        }
        if (!current) {
            return mode !== 'required';
        }
        if (mode === 'optional' && !hasAnswers()) {
            return true;
        }
        const valid = current.survey.validate(true, true);
        if (!valid || (mode === 'required' && !hasAnswers())) {
            open(true);
            return false;
        }
        return true;
    }

    /** The answers to post with the action (its own form, or the step's), or null when not asked or nothing was filled. */
    function answers(action) {
        const mode = action && action.stageFormMode;
        if (!mode || mode === 'hidden') {
            return null;
        }
        if (action.formId) {
            return dialog && dialog.action.key === action.key && Object.keys(dialog.survey.data || {}).length
                ? JSON.stringify(dialog.survey.data) : null;
        }
        if (!current || !hasAnswers()) {
            return null;
        }
        return JSON.stringify(current.survey.data);
    }

    // ------------------------------------------------------------------ an action's own form, in its dialog

    /** The actions' own forms of the panel (WorkflowPanelDto.ActionForms). */
    function registerActionForms(list) {
        actionForms = {};
        (list || []).forEach(function (form) { actionForms[form.formId] = form; });
    }

    /**
     * Renders the action's own form into $host (a .wf-action-form-host in the dialog). Returns true when a form was
     * placed there. context: { taskId } for the autosave key.
     */
    function mountInDialog(action, $host, context) {
        if (dialog && dialog.autosave) {
            dialog.autosave.flush();
            dialog.autosave.stop();
        }
        dialog = null;
        if (!action || !action.formId || !$host || !$host.length) {
            return false;
        }
        const form = actionForms[action.formId];
        $host.empty().append($('<div class="fw-semibold mb-1"></div>').append($('<i class="fa fa-clipboard-check text-primary me-1"></i>'),
            document.createTextNode((form && form.title) || action.formTitle || 'Form')
            + (action.stageFormMode === 'required' ? '' : ' (optional)')));
        if (!form || !surveyAvailable()) {
            $host.append($('<div class="alert alert-warning small mb-0"></div>')
                .text('This form cannot be shown here. Open the application and take the action from its page.'));
            return true;
        }
        const $survey = $('<div class="wf-action-form-survey border rounded-2 p-2"></div>').appendTo($host);
        // Correcting an earlier report: the latest answers saved for it (the designer's "start from the latest answers")
        const survey = createSurvey(action.formDataJson ? $.extend({}, form, { dataJson: action.formDataJson }) : form, false);
        const $note = suggestedNote(survey, action.suggestedFields);
        if ($note) {
            $survey.before($note);
        }
        renderInto($survey, survey);
        dialog = { survey: survey, form: form, action: action };
        const taskId = context && context.taskId;
        dialog.autosave = taskId ? autosave(survey, 'task:' + taskId + ':' + action.key + ':' + form.formId, $survey) : null;
        return true;
    }

    /** On submitting the dialog: the action's own form is valid (and filled when required). */
    function checkDialog(action) {
        const mode = action && action.stageFormMode;
        if (!action || !action.formId || !mode || mode === 'hidden') {
            return true;
        }
        if (!dialog || dialog.action.key !== action.key) {
            // e.g. a custom dialog form without the standard fields (_pvWorkflowActionFields), so no place for it
            if (mode === 'required') {
                const message = 'The ' + (action.formTitle || 'form') + ' of "' + action.label + '" cannot be shown in this dialog.';
                window.toastr ? window.toastr.error(message) : window.alert(message);
            }
            return mode !== 'required';
        }
        const filled = Object.keys(dialog.survey.data || {}).length > 0;
        if (mode === 'optional' && !filled) {
            return true;
        }
        const valid = dialog.survey.validate(true, true);
        if (valid && !filled) {
            window.toastr ? window.toastr.error('Fill in the ' + (dialog.form.title || 'form') + '.') : window.alert('Fill in the form.');
        }
        return valid && filled;
    }

    /**
     * After the action was taken: its answers are saved with it, so their drafts go. The step's form draft stays when
     * this action did not send it (e.g. "mark for remarks" keeps the task with the officer).
     */
    function discardDrafts(action) {
        if (dialog && dialog.action.key === action.key && dialog.autosave) {
            dialog.autosave.discard();
        }
        if (current && current.autosave && action.stageFormMode && action.stageFormMode !== 'hidden' && !action.formId) {
            current.autosave.discard();
        }
    }

    function title() {
        return current ? current.form.title : 'form';
    }

    /** A saved report from the history, read-only in a dialog. */
    function view(form) {
        let $modal = $('#wfStageFormViewModal');
        if (!$modal.length) {
            $modal = $('<div class="modal fade" id="wfStageFormViewModal" tabindex="-1" aria-hidden="true">' +
                '<div class="modal-dialog modal-lg modal-dialog-scrollable"><div class="modal-content">' +
                '<div class="modal-header"><h5 class="modal-title fw-semibold"></h5>' +
                '<button type="button" class="btn-close" data-bs-dismiss="modal" aria-label="Close"></button></div>' +
                '<div class="modal-body"></div></div></div></div>').appendTo(document.body);
        }
        $modal.find('.modal-title').text(form.title || 'Report');
        const $body = $modal.find('.modal-body').empty();
        if (!surveyAvailable()) {
            $body.append($('<pre class="small mb-0"></pre>').text(JSON.stringify(parse(form.dataJson, {}), null, 2)));
        } else {
            const $host = $('<div></div>').appendTo($body);
            renderInto($host, createSurvey(form, true));
        }
        window.bootstrap.Modal.getOrCreateInstance($modal[0]).show();
    }

    function reportMeta(report) {
        const when = report.performedOn ? new Date(report.performedOn) : null;
        return [report.actionLabel, report.actorName, when && !isNaN(when) ? when.toLocaleString() : null]
            .filter(function (x) { return !!x; }).join(' · ');
    }

    function reportBody(report) {
        const $host = $('<div class="wf-report-survey"></div>');
        if (surveyAvailable()) {
            renderInto($host, createSurvey(report.form, true));
        } else {
            $host.append($('<pre class="small mb-0"></pre>').text(JSON.stringify(parse(report.form.dataJson, {}), null, 2)));
        }
        return $host;
    }

    /**
     * "Processing details": every saved report the user may see, read-only, in the order first filled, so the page
     * shows the application and everything recorded at later stages together. Earlier versions of a report (e.g.
     * several objection rounds) open on demand.
     */
    /** Print / Download PDF of a saved report (its form's print settings allow it; urls: the panel's, without the entry). */
    function printLinks(report, urls) {
        const print = report.form && report.form.print;
        if (!urls || !urls.print || !report.entryId || (print && print.enabled === false)) {
            return null;
        }
        const entry = '&entryId=' + encodeURIComponent(report.entryId);
        return $('<span class="small ms-2 text-nowrap"></span>').append(
            $('<a target="_blank" rel="noopener"></a>').attr('href', urls.print + entry).append($('<i class="fa fa-print me-1"></i>'), document.createTextNode('Print')),
            $('<span class="text-muted mx-1"></span>').text('·'),
            $('<a></a>').attr('href', urls.pdf + entry).append($('<i class="fa fa-file-pdf me-1"></i>'), document.createTextNode('Download PDF')));
    }

    function mountReports(reports, $after, urls) {
        $('#wfReports').remove();
        if (!reports || !reports.length) {
            return;
        }
        const $card = $('<div id="wfReports" class="card border-0 shadow-sm mt-3 wf-reports"></div>');
        $card.append($('<div class="card-header bg-white d-flex align-items-center gap-2"></div>')
            .append($('<i class="fa fa-layer-group text-primary"></i>'), $('<span class="fw-semibold"></span>').text('Processing details')));
        const $body = $('<div class="card-body p-2 p-md-3"></div>').appendTo($card);

        reports.forEach(function (report, i) {
            const $section = $('<section class="wf-report"></section>').toggleClass('border-top pt-3 mt-3', i > 0);
            $section.append($('<div class="fw-semibold"></div>').append($('<i class="fa fa-clipboard-check me-1 text-primary"></i>'),
                document.createTextNode(report.form.title || 'Report')));
            $section.append($('<div class="small text-muted mb-2"></div>').text(reportMeta(report)).append(printLinks(report, urls)));
            $section.append(reportBody(report));

            const earlier = report.earlier || [];
            if (earlier.length) {
                const $details = $('<details class="mt-2 small"></details>')
                    .append($('<summary></summary>').text('Earlier versions (' + earlier.length + ')'));
                $details.one('toggle', function () {
                    earlier.forEach(function (old) {
                        $details.append($('<div class="border-start ps-2 mt-2"></div>')
                            .append($('<div class="text-muted mb-1"></div>').text(reportMeta(old)).append(printLinks(old, urls)), reportBody(old)));
                    });
                });
                $section.append($details);
            }
            $body.append($section);
        });
        $card.insertAfter($after);
    }

    window.WorkflowStageForm = {
        mount: mount, open: open, check: check, answers: answers, title: title, view: view, mountReports: mountReports,
        registerActionForms: registerActionForms, mountInDialog: mountInDialog, checkDialog: checkDialog, discardDrafts: discardDrafts
    };
})(window, jQuery);
