/* Migration wizard: map each legacy status to a workflow step, dry run, then migrate in resumable batches. */
(function (window, $) {
    'use strict';

    const Api = window.WorkflowApi;
    const BATCH_SIZE = 50;
    const MAX_LISTED_ERRORS = 200;

    // The API sends enums as numbers; accept names too
    const WF_STATUS = {
        Submitted: 1, UnderReview: 2, ReturnedToApplicant: 3, Approved: 4, ApprovedPaymentPending: 5,
        PaymentCompleted: 6, GenerationPending: 7, Completed: 8, Rejected: 9, Withdrawn: 10, Cancelled: 11
    };
    const OUTCOME_LABEL = { 4: 'Approved', 8: 'Completed', 9: 'Rejected', 10: 'Withdrawn' };
    const WAITING_TYPES = { review: 'review', applicantAction: 'applicant action', waitForEvent: 'wait for event', generateDocument: 'generation' };
    const ASSIGNED_TYPES = ['review', 'generateDocument'];

    function statusNumber(value) {
        if (value === null || value === undefined || value === '') {
            return null;
        }
        return typeof value === 'number' ? value : (WF_STATUS[value] || parseInt(value, 10) || null);
    }

    $(function () {
        const $page = $('#wfMigratePage');
        if (!$page.length) {
            return;
        }

        const serviceId = String($page.data('service-id'));
        const state = {
            workflowCode: null,     // which of the service's workflows (null: the default)
            overview: null,
            report: null,
            reportKey: null,
            run: null
        };

        function toast(type, message) {
            if (window.toastr) {
                window.toastr[type](message);
            } else {
                window.alert(message);
            }
        }

        function showError(message) {
            $('#wfMigrateError').text(message).removeClass('d-none');
        }

        // ------------------------------------------------------------------ mapping

        function targetsOfType(predicate) {
            return state.overview.targets.filter(predicate);
        }

        function buildSelect(status) {
            const $select = $('<select class="form-select form-select-sm wf-map-target"></select>').attr('data-status', status.value);
            $select.append($('<option value="skip"></option>').text('Stay on current process'));

            const waiting = targetsOfType(function (t) { return WAITING_TYPES[t.type]; });
            if (waiting.length) {
                const $group = $('<optgroup label="Waiting at a step"></optgroup>');
                waiting.forEach(function (t) {
                    $group.append($('<option></option>').val('place:' + t.nodeId).text(t.name + ' (' + WAITING_TYPES[t.type] + ')'));
                });
                $select.append($group);
            }

            const resubmit = targetsOfType(function (t) { return t.canReceiveResubmission; });
            if (resubmit.length) {
                const $group = $('<optgroup label="Returned to applicant, resubmits to"></optgroup>');
                resubmit.forEach(function (t) {
                    $group.append($('<option></option>').val('applicant:' + t.nodeId).text('Applicant → ' + t.name));
                });
                $select.append($group);
            }

            const ends = targetsOfType(function (t) { return t.type === 'end'; });
            if (ends.length) {
                const $group = $('<optgroup label="Finished"></optgroup>');
                ends.forEach(function (t) {
                    const outcome = OUTCOME_LABEL[statusNumber(t.outcome)];
                    const suffix = outcome && outcome.toLowerCase() !== String(t.name).toLowerCase() ? ' (' + outcome + ')' : '';
                    $group.append($('<option></option>').val('place:' + t.nodeId).text(t.name + suffix));
                });
                $select.append($group);
            }

            $select.val(suggest(status));
            return $select;
        }

        /// Pre-selects the obvious step for the status's closest workflow equivalent
        function suggest(status) {
            const targets = state.overview.targets;
            const first = function (predicate) { return targets.find(predicate); };
            const endWith = function () {
                const outcomes = Array.prototype.slice.call(arguments);
                for (let i = 0; i < outcomes.length; i++) {
                    const end = first(function (t) { return t.type === 'end' && statusNumber(t.outcome) === outcomes[i]; });
                    if (end) {
                        return 'place:' + end.nodeId;
                    }
                }
                return 'skip';
            };
            const firstOfType = function (type) {
                const t = first(function (x) { return x.type === type; });
                return t ? 'place:' + t.nodeId : 'skip';
            };

            switch (statusNumber(status.equivalent)) {
                case WF_STATUS.Submitted:
                case WF_STATUS.UnderReview:
                    return firstOfType('review');
                case WF_STATUS.ReturnedToApplicant: {
                    const review = first(function (t) { return t.canReceiveResubmission; });
                    return review ? 'applicant:' + review.nodeId : 'skip';
                }
                case WF_STATUS.ApprovedPaymentPending:
                    return firstOfType('waitForEvent');
                case WF_STATUS.GenerationPending:
                case WF_STATUS.PaymentCompleted:
                    return firstOfType('generateDocument');
                case WF_STATUS.Approved:
                    return endWith(WF_STATUS.Approved, WF_STATUS.Completed);
                case WF_STATUS.Completed:
                    return endWith(WF_STATUS.Completed, WF_STATUS.Approved);
                case WF_STATUS.Rejected:
                    return endWith(WF_STATUS.Rejected);
                case WF_STATUS.Withdrawn:
                    return endWith(WF_STATUS.Withdrawn);
                default:
                    return 'skip';
            }
        }

        function updateAssignmentCell($row) {
            const value = $row.find('.wf-map-target').val();
            const parts = value.split(':');
            const target = state.overview.targets.find(function (t) { return t.nodeId === parts[1]; });
            const assigned = parts[0] === 'applicant' || (parts[0] === 'place' && target && ASSIGNED_TYPES.indexOf(target.type) >= 0);
            $row.find('.wf-map-keep-wrap').toggleClass('d-none', !assigned);
            $row.find('.wf-map-keep-none').toggleClass('d-none', assigned);
        }

        function renderMapping() {
            const o = state.overview;
            const engine = o.useWorkflowEngine ? 'engine on' : 'engine off';
            $('#wfMigrateSubtitle').text(o.serviceName + ' · ' + o.workflowName + ' v' + o.workflowVersion + ' · ' + engine);
            $('#wfAlreadyOnWorkflow').text(o.alreadyOnWorkflow + ' application(s) of this type are already on a workflow.');

            const $body = $('#wfMappingTable tbody').empty();
            if (!o.statuses.length) {
                $body.append('<tr><td colspan="4" class="text-center text-muted py-4">This application type has no existing applications.</td></tr>');
                $('#btnDryRun').prop('disabled', true);
            }

            o.statuses.forEach(function (status, index) {
                const keepId = 'wfKeep' + index;
                const $row = $('<tr></tr>').attr('data-status', status.value);
                $row.append($('<td class="fw-medium"></td>').text(status.label));
                $row.append($('<td class="text-end"></td>').text(status.count));
                $row.append($('<td></td>').append(buildSelect(status)));
                $row.append($('<td></td>')
                    .append($('<div class="form-check wf-map-keep-wrap mb-0"></div>')
                        .append($('<input type="checkbox" class="form-check-input wf-map-keep" checked />').attr('id', keepId))
                        .append($('<label class="form-check-label small"></label>').attr('for', keepId)
                            .text('Back to the officer who last worked on it, if still eligible')))
                    .append('<span class="small text-muted wf-map-keep-none">—</span>'));
                $body.append($row);
                updateAssignmentCell($row);
            });
        }

        function mappings() {
            return $('#wfMappingTable tbody tr[data-status]').map(function () {
                const $row = $(this);
                const parts = $row.find('.wf-map-target').val().split(':');
                return {
                    status: String($row.data('status')),
                    mode: parts[0],
                    nodeId: parts[1] || null,
                    keepLastOfficer: $row.find('.wf-map-keep').is(':checked')
                };
            }).get();
        }

        function request(extra) {
            return $.extend({ serviceId: serviceId, workflowCode: state.workflowCode, mappings: mappings() }, extra || {});
        }

        function labelOf(status) {
            const s = state.overview.statuses.find(function (x) { return String(x.value) === String(status); });
            return s ? s.label : status;
        }

        // Changing the mapping invalidates the dry run
        $('#wfMappingTable').on('change', '.wf-map-target, .wf-map-keep', function () {
            updateAssignmentCell($(this).closest('tr'));
            if (state.reportKey !== null && state.reportKey !== JSON.stringify(mappings())) {
                state.report = null;
                state.reportKey = null;
                $('#wfReportCard, #wfExecuteCard').addClass('d-none');
            }
        });

        // ------------------------------------------------------------------ dry run

        function issueTable(issues) {
            const $table = $('<table class="table table-sm mb-0"><thead><tr><th>Application</th><th>Status</th><th>Problem</th></tr></thead><tbody></tbody></table>');
            issues.forEach(function (i) {
                const error = statusNumber(i.severity) === 0 || i.severity === 'Error';
                $table.find('tbody').append($('<tr></tr>')
                    .append($('<td></td>').text(i.subjectNumber || (i.subjectId ? i.subjectId : 'Mapping')))
                    .append($('<td></td>').text(i.status ? labelOf(i.status) : ''))
                    .append($('<td></td>')
                        .append($('<span class="badge me-2"></span>').addClass(error ? 'bg-danger' : 'bg-warning text-dark').text(error ? 'Error' : 'Warning'))
                        .append($('<span></span>').text(i.message))));
            });
            return $('<div class="table-responsive wf-issue-list"></div>').append($table);
        }

        function renderReport(report) {
            const $body = $('#wfReportTable tbody').empty();
            report.rows.forEach(function (r) {
                $body.append($('<tr></tr>')
                    .append($('<td class="fw-medium"></td>').text(r.label))
                    .append($('<td></td>').text(r.target))
                    .append($('<td class="text-end"></td>').text(r.total))
                    .append($('<td class="text-end"></td>').text(r.alreadyOnWorkflow))
                    .append($('<td class="text-end"></td>').text(r.otherWorkflow || 0))
                    .append($('<td class="text-end fw-semibold"></td>').text(r.toMigrate))
                    .append($('<td class="text-end"></td>').text(r.skipped))
                    .append($('<td class="text-end"></td>').toggleClass('wf-text-warning fw-semibold', r.warnings > 0).text(r.warnings))
                    .append($('<td class="text-end"></td>').toggleClass('text-danger fw-semibold', r.errors > 0).text(r.errors)));
            });

            const $issues = $('#wfReportIssues').empty();
            if (!report.issues.length) {
                $issues.append('<div class="text-success small"><i class="fa fa-check me-1"></i>No problems found.</div>');
            } else {
                const shown = report.issues.length < report.errorCount + report.warningCount
                    ? ' (first ' + report.issues.length + ' shown)' : '';
                $issues.append($('<div class="small mb-2"></div>').text(
                    report.errorCount + ' error(s), ' + report.warningCount + ' warning(s)' + shown +
                    '. Applications with errors are not migrated; warnings are migrated and wait in the pool.'));
                $issues.append(issueTable(report.issues));
            }
            $('#wfReportCard').removeClass('d-none');

            const $execute = $('#wfExecuteCard');
            if (!report.canExecute) {
                $execute.addClass('d-none');
                if (report.toMigrate === 0 && report.errorCount === 0) {
                    $issues.prepend('<div class="alert alert-info small py-2">Nothing to migrate with this mapping.</div>');
                }
                return;
            }

            $('#wfExecuteHint').text(report.toMigrate + ' application(s) will be moved in batches of ' + BATCH_SIZE +
                '. Each application is moved on its own, so a failure affects only that application. You can pause and resume; ' +
                'running it again skips applications already migrated. No notifications are sent.');
            $('#btnExecute span').text('Migrate ' + report.toMigrate + ' application(s)');
            $('#btnExecute').prop('disabled', false).removeClass('d-none');
            $('#wfProgress, #wfDone').addClass('d-none');
            $('#wfProgressText, #wfExecuteErrors').empty();
            $execute.removeClass('d-none');
        }

        $('#btnDryRun').on('click', function () {
            const $button = $(this).prop('disabled', true);
            const key = JSON.stringify(mappings());
            Api.migrationDryRun(request()).then(function (res) {
                state.report = res.data;
                state.reportKey = key;
                state.run = null;
                renderReport(res.data);
            }).catch(function (message) {
                toast('error', message);
            }).then(function () {
                $button.prop('disabled', false);
            });
        });

        // ------------------------------------------------------------------ execute

        function setRunning(running) {
            $('#wfMappingTable select, #wfMappingTable input, #btnDryRun').prop('disabled', running);
            $('#btnExecute').toggleClass('d-none', running);
            $('#btnPause').toggleClass('d-none', !running).prop('disabled', false);
        }

        function renderProgress() {
            const run = state.run;
            const total = Math.max(state.report.toMigrate, 1);
            const percent = Math.min(100, Math.round((run.migrated + run.failed) * 100 / total));
            $('#wfProgress').removeClass('d-none').find('.progress-bar').css('width', percent + '%').text(percent + '%');
            $('#wfProgressText').text(run.migrated + ' migrated · ' + run.failed + ' failed · ' + run.already + ' already on a workflow' +
                (run.other ? ' · ' + run.other + ' follow another workflow' : ''));
        }

        function renderRunErrors() {
            const errors = state.run.errors;
            const $box = $('#wfExecuteErrors').empty();
            if (errors.length) {
                $box.append($('<div class="small text-danger mb-2"></div>').text(errors.length + ' application(s) could not be migrated. Fix them and run the migration again; migrated ones are skipped.'));
                $box.append(issueTable(errors.slice(0, MAX_LISTED_ERRORS)));
            }
        }

        function finish() {
            setRunning(false);
            $('#btnExecute').addClass('d-none');
            $('#wfMappingTable select, #wfMappingTable input, #btnDryRun').prop('disabled', false);

            const run = state.run;
            const $done = $('#wfDone').empty().removeClass('d-none alert-warning').addClass('alert-success');
            $done.append($('<div class="fw-semibold"></div>').text('Migration finished: ' + run.migrated + ' application(s) moved onto the workflow.'));
            if (run.failed) {
                $done.removeClass('alert-success').addClass('alert-warning');
            }
            if (!state.overview.useWorkflowEngine) {
                $done.append($('<div class="small mt-1"></div>').text(
                    'Migrated applications are now handled by the workflow. New submissions still use the current process until the engine is turned on for this application type.'));
                $done.append($('<button type="button" class="btn btn-sm btn-success mt-2" id="btnEnableEngine"><i class="fa fa-toggle-on me-1"></i>Turn on the workflow engine</button>'));
            }
        }

        async function runBatches() {
            const run = state.run;
            setRunning(true);
            try {
                while (!run.paused) {
                    const res = await Api.migrationExecute(request({ afterSubjectId: run.after, batchSize: BATCH_SIZE }));
                    const batch = res.data;
                    run.migrated += batch.migrated;
                    run.failed += batch.failed;
                    run.already += batch.alreadyOnWorkflow;
                    run.other += batch.otherWorkflow || 0;
                    run.errors = run.errors.concat(batch.errors || []);
                    run.after = batch.nextAfterSubjectId;
                    renderProgress();
                    renderRunErrors();
                    if (batch.done) {
                        run.done = true;
                        break;
                    }
                }
            } catch (message) {
                run.paused = true;
                toast('error', message + ' Press Resume to continue from where it stopped.');
            }

            if (run.done) {
                finish();
                return;
            }
            setRunning(false);
            $('#btnExecute span').text('Resume');
        }

        $('#btnExecute').on('click', function () {
            if (!state.report || !state.report.canExecute) {
                return;
            }
            if (state.run) {
                state.run.paused = false;
                runBatches();
                return;
            }
            AppDialog.confirm({
                title: 'Move applications',
                message: 'Move ' + state.report.toMigrate + ' application(s) onto the workflow? This cannot be undone from this page.',
                confirmText: 'Move',
                variant: 'danger'
            }).then(function (ok) {
                if (!ok || state.run) {
                    return;
                }
                state.run = { after: null, migrated: 0, failed: 0, already: 0, other: 0, errors: [], paused: false, done: false };
                runBatches();
            });
        });

        $('#btnPause').on('click', function () {
            if (state.run) {
                state.run.paused = true;
                $(this).prop('disabled', true);
            }
        });

        $('#wfDone').on('click', '#btnEnableEngine', function () {
            const $button = $(this).prop('disabled', true);
            Api.services().then(function (res) {
                const service = (res.data || []).find(function (s) { return String(s.id) === serviceId; });
                if (!service) {
                    throw 'The application type was not found.';
                }
                return Api.updateService(serviceId, {
                    code: service.code,
                    name: service.name,
                    description: service.description,
                    formId: service.formId,
                    workflowCode: service.workflowCode,
                    applicantType: service.applicantType,
                    routingMapJson: service.routingMapJson,
                    useWorkflowEngine: true,
                    isActive: service.isActive
                });
            }).then(function () {
                state.overview.useWorkflowEngine = true;
                $button.replaceWith($('<div class="small fw-semibold mt-2"></div>').text('The workflow engine is on: new submissions use the workflow.'));
                toast('success', 'Workflow engine turned on.');
            }).catch(function (message) {
                $button.prop('disabled', false);
                toast('error', message);
            });
        });

        // ------------------------------------------------------------------ load

        /** Services with district workflows are migrated once per workflow; each run only takes its districts' applications. */
        function renderWorkflowPicker() {
            const workflows = state.overview.workflows || [];
            $('#wfWorkflowPicker').toggleClass('d-none', workflows.length < 2);
            if (workflows.length < 2) {
                return;
            }
            const $select = $('#wfMigrateWorkflow').empty();
            workflows.forEach(function (w) {
                const scope = w.isDefault ? 'default, districts without their own workflow' : w.districtIds.length + ' district(s)';
                $select.append($('<option></option>').val(w.code).text(w.name + ' (' + scope + ')'));
            });
            $select.val(state.overview.workflowCode);
            $('#wfMigrateWorkflowHint').text('This application type uses a different workflow in some districts. Migrate once per workflow; ' +
                'each run only moves applications from its districts.');
        }

        function loadOverview() {
            $('#wfReportCard, #wfExecuteCard').addClass('d-none');
            state.report = null;
            state.reportKey = null;
            state.run = null;
            return Api.migrationOverview(serviceId, state.workflowCode).then(function (res) {
                state.overview = res.data;
                state.workflowCode = res.data.workflowCode;
                renderWorkflowPicker();
                renderMapping();
                $('#wfMigrateBody').removeClass('d-none');
            }).catch(function (message) {
                $('#wfMigrateSubtitle').text('');
                showError(message);
            });
        }

        $('#wfMigrateWorkflow').on('change', function () {
            if (state.run && !state.run.done && !state.run.paused) {
                $(this).val(state.workflowCode);
                return;
            }
            state.workflowCode = $(this).val();
            loadOverview();
        });

        loadOverview();
    });
})(window, jQuery);
