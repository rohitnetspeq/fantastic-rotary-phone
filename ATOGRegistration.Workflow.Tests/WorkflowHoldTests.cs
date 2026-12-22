using ATOGRegistration.Workflow.Interfaces;
using ATOGRegistration.Workflow.Models.Constants;
using ATOGRegistration.Workflow.Models.Dtos;
using ATOGRegistration.Workflow.Models.Dtos.Runtime;
using ATOGRegistration.Workflow.Models.Dtos.Statuses;
using ATOGRegistration.Workflow.Models.Enums;
using ATOGRegistration.Workflow.Services.Background;
using ATOGRegistration.Workflow.Tests.Infrastructure;
using static ATOGRegistration.Workflow.Tests.Infrastructure.TestWorkflows;

namespace ATOGRegistration.Workflow.Tests
{
    /// <summary>"On hold" works like a return to the applicant: they make the changes and resubmit.</summary>
    public class WorkflowHoldTests : IDisposable
    {
        private const string SubjectId = "app-1";

        private readonly WorkflowTestHost _host = new();

        public WorkflowHoldTests()
        {
            AddStandardUsers(_host.Directory);
            _host.Subjects.Add(SubjectId, Applicant, blockId: 1);
        }

        public void Dispose() => _host.Dispose();

        /// <summary>Block Verification gets a hold button (officer picks fields), optionally showing a custom status.</summary>
        private static string HoldWorkflow(int? statusCode) => ThreeLevelLicence.Replace(
            "{ \"key\": \"fwd\",   \"kind\": \"wired\",     \"label\": \"Verify & Forward\" },",
            "{ \"key\": \"fwd\",   \"kind\": \"wired\",     \"label\": \"Verify & Forward\" }, " +
            "{ \"key\": \"hold\", \"kind\": \"hold\", \"label\": \"Put on hold\", \"pickFields\": true" +
            (statusCode == null ? "" : $", \"statusCode\": {statusCode}") + " },");

        private async Task StartAsync(int? statusCode = null)
        {
            var service = await _host.PublishServiceAsync(HoldWorkflow(statusCode));
            using var scope = _host.Scope();
            Assert.True((await _host.Get<IWorkflowEngine>(scope).StartAsync(service, SubjectId, WorkflowTestHost.Actor(Applicant))).Success);
        }

        private async Task<WorkflowResult<ActionOutcomeDto>> ActAsync(string userId, string actionKey, string? remarks = null, List<string>? fields = null)
        {
            var task = await _host.SingleOpenTaskAsync(SubjectId);
            using var scope = _host.Scope();
            return await _host.Get<IWorkflowEngine>(scope).ExecuteActionAsync(
                new ExecuteActionRequest { TaskId = task.Id, ActionKey = actionKey, Remarks = remarks, ReturnedFields = fields }, WorkflowTestHost.Actor(userId));
        }

        [Fact]
        public async Task Hold_sends_the_application_to_the_applicant_who_resubmits_to_the_same_officer()
        {
            int onHoldStatus;
            using (var scope = _host.Scope())
            {
                var saved = await _host.Get<IWorkflowStatusCatalog>(scope).SaveAsync(
                    new SaveWorkflowStatusRequest { Name = "Awaiting documents", Category = WfStatus.OnHold, Color = "purple" }, "admin");
                onHoldStatus = saved.Data!.Id;
            }
            await StartAsync(onHoldStatus);

            // A reason is required
            Assert.Equal(WorkflowErrorCode.Validation, (await ActAsync(Inspector1, "hold")).ErrorCode);

            var held = await ActAsync(Inspector1, "hold", "Upload the medical report", new List<string> { "medicalReport" });
            Assert.True(held.Success, held.Message);
            Assert.Equal((WfStatus.OnHold, "On hold"), (held.Data!.Status, held.Data.CurrentNodeName));

            var change = _host.Subjects.StatusChanges[^1];
            Assert.Equal((WfStatus.OnHold, onHoldStatus, "Awaiting documents"), (change.Status, change.StatusId, change.StatusName));
            Assert.Equal(new[] { "medicalReport" }, _host.Subjects.EditableFields[SubjectId]);

            // With the applicant now: they resubmit, officers have nothing to do
            var task = await _host.SingleOpenTaskAsync(SubjectId);
            Assert.Equal((WfTaskType.Applicant, Applicant), (task.TaskType, task.AssignedToId));
            using (var scope = _host.Scope())
            {
                var queries = _host.Get<IWorkflowQueryService>(scope);
                Assert.Null((await queries.GetActionableTaskAsync(SubjectId, Inspector1)).Data);
                var mine = (await queries.GetActionableTaskAsync(SubjectId, Applicant)).Data!;
                Assert.Equal(new[] { ActionKinds.Resubmit }, mine.Actions.Select(a => a.Key));
                Assert.Equal(new[] { "medicalReport" }, mine.EditableFields);
            }

            // Resubmitted: back to the officer who held it, under review again
            var resubmitted = await ActAsync(Applicant, ActionKinds.Resubmit);
            Assert.True(resubmitted.Success, resubmitted.Message);
            Assert.Equal((WfStatus.UnderReview, "Block Verification"), (resubmitted.Data!.Status, resubmitted.Data.CurrentNodeName));
            Assert.Equal((int)WfStatus.UnderReview, _host.Subjects.StatusChanges[^1].StatusId);

            task = await _host.SingleOpenTaskAsync(SubjectId);
            Assert.Equal((WfTaskType.Official, Inspector1), (task.TaskType, task.AssignedToId));
        }

        [Fact]
        public async Task Hold_without_a_custom_status_shows_the_built_in_on_hold_status()
        {
            await StartAsync();
            Assert.True((await ActAsync(Inspector1, "hold", "Site visit pending")).Success);

            var change = _host.Subjects.StatusChanges[^1];
            Assert.Equal(((int)WfStatus.OnHold, "On hold"), (change.StatusId, change.StatusName));

            using (var scope = _host.Scope())
                await _host.Get<WorkflowOutboxProcessor>(scope).ProcessAsync();
            var told = _host.Notifier.Sent.Single(n => n.EventType == OutboxEvents.StatusChanged);
            Assert.Contains("put on hold", told.Title);
        }
    }
}
