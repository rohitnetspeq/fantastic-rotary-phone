using Microsoft.EntityFrameworkCore;
using ATOGRegistration.Workflow.Data;
using ATOGRegistration.Workflow.Interfaces;
using ATOGRegistration.Workflow.Models.Constants;
using ATOGRegistration.Workflow.Models.Dtos;
using ATOGRegistration.Workflow.Models.Dtos.Migration;
using ATOGRegistration.Workflow.Models.Dtos.Runtime;
using ATOGRegistration.Workflow.Models.Enums;
using ATOGRegistration.Workflow.Tests.Infrastructure;
using static ATOGRegistration.Workflow.Tests.Infrastructure.TestWorkflows;

namespace ATOGRegistration.Workflow.Tests
{
    public class WorkflowMigrationTests : IDisposable
    {
        private readonly WorkflowTestHost _host = new();
        private Guid _serviceId;

        public WorkflowMigrationTests()
        {
            AddStandardUsers(_host.Directory);

            // s1/s2 pending (s2 in a block with no inspector), r1 returned, a1 approved, d1 draft
            _host.Subjects.Add("s1", Applicant, blockId: 1);
            _host.Subjects.Add("s2", Applicant, blockId: 9);
            _host.Subjects.Add("r1", Applicant, blockId: 1);
            _host.Subjects.Add("a1", Applicant, blockId: 1);
            _host.Subjects.Add("d1", Applicant, blockId: 1);
            _host.Migration.Add("s1", "Submitted", lastActorId: Inspector2);
            _host.Migration.Add("s2", "Submitted");
            _host.Migration.Add("r1", "Returned", lastActorId: Inspector1);
            _host.Migration.Add("a1", "Approved", lastActorId: Hq1);
            _host.Migration.Add("d1", "Draft");
        }

        public void Dispose() => _host.Dispose();

        private async Task PublishAsync() => _serviceId = (await _host.PublishServiceWithIdAsync(ThreeLevelLicence)).Id;

        private MigrationRequest Request(int batchSize = 50, string? after = null) => new()
        {
            ServiceId = _serviceId,
            BatchSize = batchSize,
            AfterSubjectId = after,
            Mappings =
            {
                new() { Status = "Submitted", Mode = MigrationModes.Place, NodeId = "lvl1" },
                new() { Status = "Returned", Mode = MigrationModes.Applicant, NodeId = "lvl1" },
                new() { Status = "Approved", Mode = MigrationModes.Place, NodeId = "done" },
                new() { Status = "Draft", Mode = MigrationModes.Skip }
            }
        };

        private async Task<T> WithMigration<T>(Func<IWorkflowMigrationService, Task<WorkflowResult<T>>> call)
        {
            using var scope = _host.Scope();
            var result = await call(_host.Get<IWorkflowMigrationService>(scope));
            Assert.True(result.Success, result.Message);
            return result.Data!;
        }

        private async Task<int> InstanceCountAsync()
        {
            using var scope = _host.Scope();
            return await _host.Get<WorkflowDbContext>(scope).utblWfInstances.CountAsync();
        }

        [Fact]
        public async Task Overview_lists_legacy_statuses_and_steps_records_can_be_placed_at()
        {
            await PublishAsync();

            var overview = await WithMigration(m => m.GetOverviewAsync(_serviceId));

            Assert.Equal(2, overview.Statuses.Single(s => s.Value == "Submitted").Count);
            Assert.Null(overview.Statuses.Single(s => s.Value == "Draft").Equivalent);
            Assert.Equal(new[] { "lvl1", "lvl2", "lvl3", "pay", "gen", "done", "rejected" }, overview.Targets.Select(t => t.NodeId));
            Assert.True(overview.Targets.Single(t => t.NodeId == "lvl1").CanReceiveResubmission);
            Assert.False(overview.Targets.Single(t => t.NodeId == "pay").CanReceiveResubmission);
            Assert.Equal(WfStatus.Rejected, overview.Targets.Single(t => t.NodeId == "rejected").Outcome);
        }

        [Fact]
        public async Task Dry_run_counts_records_and_warns_without_changing_anything()
        {
            await PublishAsync();
            using (var scope = _host.Scope())
            {
                // Already started on the engine: counted, not migrated again
                _host.Subjects.Add("s0", Applicant);
                _host.Migration.Add("s0", "Submitted");
                Assert.True((await _host.Get<IWorkflowEngine>(scope).StartAsync("TEST_SERVICE", "s0", WorkflowTestHost.Actor(Applicant))).Success);
            }

            var report = await WithMigration(m => m.DryRunAsync(Request()));

            var submitted = report.Rows.Single(r => r.Status == "Submitted");
            Assert.Equal((3, 1, 2, 1), (submitted.Total, submitted.AlreadyOnWorkflow, submitted.ToMigrate, submitted.Warnings));
            Assert.Equal(1, report.Rows.Single(r => r.Status == "Draft").Skipped);
            Assert.Equal("Returned to applicant, resubmits to Block Verification", report.Rows.Single(r => r.Status == "Returned").Target);
            Assert.Equal(4, report.ToMigrate);
            Assert.Equal(0, report.ErrorCount);
            var warning = Assert.Single(report.Issues);
            Assert.Equal("s2", warning.SubjectId);
            Assert.True(report.CanExecute);
            Assert.Equal(1, await InstanceCountAsync());
        }

        [Fact]
        public async Task Invalid_mapping_blocks_execution()
        {
            await PublishAsync();
            var request = Request();
            request.Mappings[0].NodeId = "trigger";
            request.Mappings[1].NodeId = "pay";

            var report = await WithMigration(m => m.DryRunAsync(request));
            Assert.False(report.CanExecute);
            Assert.Equal(2, report.Issues.Count(i => i.SubjectId == null && i.Severity == MigrationIssueSeverity.Error));

            using var scope = _host.Scope();
            var executed = await _host.Get<IWorkflowMigrationService>(scope).ExecuteBatchAsync(request, WorkflowTestHost.Admin);
            Assert.False(executed.Success);
            Assert.Equal(WorkflowErrorCode.Validation, executed.ErrorCode);
            Assert.Equal(0, await InstanceCountAsync());
        }

        [Fact]
        public async Task Execute_runs_in_resumable_batches_and_is_safe_to_rerun()
        {
            await PublishAsync();

            var first = await WithMigration(m => m.ExecuteBatchAsync(Request(batchSize: 3), WorkflowTestHost.Admin));
            Assert.Equal(3, first.Migrated);
            Assert.False(first.Done);

            var second = await WithMigration(m => m.ExecuteBatchAsync(Request(batchSize: 3, after: first.NextAfterSubjectId), WorkflowTestHost.Admin));
            Assert.Equal(1, second.Migrated);
            Assert.True(second.Done);
            Assert.Equal(4, await InstanceCountAsync());

            var again = await WithMigration(m => m.ExecuteBatchAsync(Request(), WorkflowTestHost.Admin));
            Assert.Equal((0, 4, true), (again.Migrated, again.AlreadyOnWorkflow, again.Done));
        }

        [Fact]
        public async Task Migrated_records_land_in_the_right_state_without_notifications()
        {
            await PublishAsync();
            await WithMigration(m => m.ExecuteBatchAsync(Request(), WorkflowTestHost.Admin));

            // Pending: pool task at Block Verification, preferred to the last inspector
            var s1 = await _host.InstanceAsync("s1");
            Assert.Equal((WfStatus.UnderReview, "lvl1"), (s1.Status, s1.CurrentNodeId));
            Assert.Equal(Inspector2, (await _host.SingleOpenTaskAsync("s1")).AssignedToId);

            // Approved: finished, approved without a recorded approver
            var a1 = await _host.InstanceAsync("a1");
            Assert.Equal(WfStatus.Completed, a1.Status);
            Assert.NotNull(a1.CompletedOn);
            Assert.True(a1.IsApproved);
            Assert.Null(a1.ApprovedById);

            // Returned: waiting for the applicant; resubmission goes back to the officer who returned it
            var r1 = await _host.InstanceAsync("r1");
            Assert.Equal(WfStatus.ReturnedToApplicant, r1.Status);
            var applicantTask = await _host.SingleOpenTaskAsync("r1");
            Assert.Equal((WfTaskType.Applicant, Applicant), (applicantTask.TaskType, applicantTask.AssignedToId));

            using (var scope = _host.Scope())
            {
                var resubmitted = await _host.Get<IWorkflowEngine>(scope).ExecuteActionAsync(
                    new ExecuteActionRequest { TaskId = applicantTask.Id, ActionKey = ActionKinds.Resubmit }, WorkflowTestHost.Actor(Applicant));
                Assert.True(resubmitted.Success, resubmitted.Message);
            }
            var back = await _host.SingleOpenTaskAsync("r1");
            Assert.Equal(("lvl1", Inspector1), (back.NodeId, back.AssignedToId));

            using (var scope = _host.Scope())
            {
                var db = _host.Get<WorkflowDbContext>(scope);
                var migratedIds = new Guid?[] { s1.Id, a1.Id };
                Assert.False(await db.utblWfOutbox.AnyAsync(o => migratedIds.Contains(o.InstanceId)));
                Assert.Equal(4, await db.utblWfAuditLogs.CountAsync(a => a.EventType == AuditEvents.Migrated && a.Remarks!.StartsWith("Legacy status:")));
            }

            Assert.All(_host.Subjects.StatusChanges.Where(c => c.SubjectId != "r1" || c.Status == WfStatus.ReturnedToApplicant),
                c => Assert.True(c.IsMigration));
        }

        [Fact]
        public async Task Import_at_payment_step_marks_the_record_approved()
        {
            await PublishAsync();
            using var scope = _host.Scope();

            var result = await _host.Get<IWorkflowEngine>(scope).ImportAsync(new ImportSubjectRequest
            {
                ServiceId = _serviceId,
                SubjectId = "a1",
                Mode = MigrationModes.Place,
                NodeId = "pay"
            }, WorkflowTestHost.Admin);

            Assert.True(result.Success, result.Message);
            Assert.Equal(WfStatus.ApprovedPaymentPending, result.Data!.Status);
            Assert.True(result.Data.IsApproved);
            Assert.Equal(WfTaskType.External, (await _host.SingleOpenTaskAsync("a1")).TaskType);

            var again = await _host.Get<IWorkflowEngine>(scope).ImportAsync(new ImportSubjectRequest
            {
                ServiceId = _serviceId,
                SubjectId = "a1",
                NodeId = "pay"
            }, WorkflowTestHost.Admin);
            Assert.Equal(WorkflowErrorCode.Conflict, again.ErrorCode);
        }
    }
}
