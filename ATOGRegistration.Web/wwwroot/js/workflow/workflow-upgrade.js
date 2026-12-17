/* Version upgrade page: moves applications on older versions of a workflow to its latest published version.
   Groups (version + current step) are mapped to steps of the new version, checked, then moved in batches. */
(function (window, $) {
    'use strict';

    const Api = window.WorkflowApi;
    const BATCH_SIZE = 50;

    $(function () {
        const $page = $('#wfUpgradePage');
        if (!$page.length) {
            return;
        }

        const code = String($page.data('code') || '');
        let overview = null;
        let running = false;

        function toast(type, message) {
            if (window.toastr) {
                window.toastr[type](message);
            } else {
                window.alert(message);
            }
        }

        function showError(message) {
            $('#wfUpgradeError').removeClass('d-none').text(message);
        }

        function groupKey(g) {
            return g.fromDefinitionId + '|' + g.nodeId + '|' + g.isFinished;
        }

        /** Finished applications go to End steps; ones in progress to steps that wait for someone. */
        function targetsFor(group) {
            return overview.targets.filter(function (t) { return group.isFinished ? t.type === 'end' : t.type !== 'end'; });
        }

        function render() {
            $('#wfUpgradeSubtitle').text(overview.name + ' (' + overview.code + ') · ' + overview.total +
                ' application(s) on older versions · latest published: v' + overview.targetVersion);

            const $body = $('#wfUpgradeTable tbody').empty();
            if (!overview.groups.length) {
                $body.append($('<tr></tr>').append($('<td colspan="4" class="text-center text-muted py-4"></td>')
                    .text('Every application is already on version ' + overview.targetVersion + '.')));
                $('#btnUpgradeCheck').prop('disabled', true);
                return;
            }

            overview.groups.forEach(function (g) {
                const $select = $('<select class="form-select form-select-sm wf-upgrade-target"></select>').attr('data-key', groupKey(g))
                    .append($('<option value=""></option>').text('Choose a step…'));
                targetsFor(g).forEach(function (t) { $select.append($('<option></option>').val(t.nodeId).text(t.name)); });
                $select.val(g.suggestedNodeId || '');

                const $step = $('<td></td>').append($('<div class="fw-medium"></div>').text(g.nodeName));
                $step.append($('<div class="small text-muted"></div>').text(g.isFinished ? 'Finished' : 'In progress'));
                if (!g.suggestedNodeId) {
                    $step.append($('<div class="small text-warning"></div>').text('Not in the new version: choose a step'));
                }

                $body.append($('<tr></tr>')
                    .append($('<td></td>').text('v' + g.fromVersion))
                    .append($step)
                    .append($('<td class="text-end"></td>').text(g.count))
                    .append($('<td></td>').append($select)));
            });
        }

        function request(batchSize) {
            return {
                code: code,
                batchSize: batchSize,
                mappings: overview.groups.map(function (g) {
                    return {
                        fromDefinitionId: g.fromDefinitionId,
                        nodeId: g.nodeId,
                        isFinished: g.isFinished,
                        targetNodeId: $('.wf-upgrade-target[data-key="' + groupKey(g) + '"]').val() || ''
                    };
                })
            };
        }

        function check() {
            $('#wfUpgradeCheckText').text('Checking…');
            Api.upgradeExecute(request(0)).then(function (res) {
                $('#wfUpgradeCheckText').text('All groups have a valid step. ' + res.data.remaining + ' application(s) will move.');
                $('#wfUpgradeRunCard').removeClass('d-none');
                $('#wfUpgradeProgressText').text('');
            }).catch(function (message) {
                $('#wfUpgradeCheckText').text('');
                $('#wfUpgradeRunCard').addClass('d-none');
                toast('error', message);
            });
        }

        function setProgress(total, remaining) {
            const done = Math.max(total - remaining, 0);
            const percent = total ? Math.round(done * 100 / total) : 100;
            $('#wfUpgradeProgress').removeClass('d-none').find('.progress-bar').css('width', percent + '%').text(percent + '%');
            $('#wfUpgradeProgressText').text(done + ' of ' + total + ' moved');
        }

        function run() {
            if (running) {
                return;
            }
            AppDialog.confirm({
                title: 'Move to version ' + overview.targetVersion,
                message: 'Move ' + overview.total + ' application(s) to version ' + overview.targetVersion + '?',
                confirmText: 'Move'
            }).then(function (ok) {
                if (ok && !running) {
                    runConfirmed();
                }
            });
        }

        function runConfirmed() {
            running = true;
            $('#btnUpgradeRun, #btnUpgradeCheck, .wf-upgrade-target').prop('disabled', true);
            $('#wfUpgradeIssues').empty();
            const total = overview.total;
            let failed = 0;

            const next = function () {
                Api.upgradeExecute(request(BATCH_SIZE)).then(function (res) {
                    const r = res.data;
                    failed += r.failed;
                    (r.issues || []).forEach(function (issue) {
                        $('#wfUpgradeIssues').append($('<div class="small text-danger"></div>').text(issue));
                    });
                    setProgress(total, r.remaining);

                    // Stop when done, or when a whole batch failed (retrying would fail the same way)
                    if (r.remaining > 0 && r.upgraded > 0) {
                        next();
                        return;
                    }
                    running = false;
                    $('#wfUpgradeDone').removeClass('d-none').text(r.remaining === 0
                        ? 'All applications are on version ' + overview.targetVersion + '.'
                        : (total - r.remaining) + ' moved, ' + r.remaining + ' could not be moved (see above).');
                    $('#btnUpgradeRun').addClass('d-none');
                }).catch(function (message) {
                    running = false;
                    $('#btnUpgradeRun, #btnUpgradeCheck, .wf-upgrade-target').prop('disabled', false);
                    toast('error', message);
                });
            };
            next();
        }

        $('#btnUpgradeCheck').on('click', check);
        $('#btnUpgradeRun').on('click', run);
        $('#wfUpgradeTable').on('change', '.wf-upgrade-target', function () {
            $('#wfUpgradeRunCard').addClass('d-none'); // mappings changed: check again
            $('#wfUpgradeCheckText').text('');
        });

        Api.upgradeOverview(code).then(function (res) {
            overview = res.data;
            $('#wfUpgradeBody').removeClass('d-none');
            render();
        }).catch(showError);
    });
})(window, jQuery);
