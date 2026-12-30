using Microsoft.EntityFrameworkCore;
using ATOGRegistration.Workflow.Data;
using ATOGRegistration.Workflow.Interfaces;
using ATOGRegistration.Workflow.Models.Constants;
using ATOGRegistration.Workflow.Models.Dtos;
using ATOGRegistration.Workflow.Models.Dtos.Definitions;
using ATOGRegistration.Workflow.Models.Dtos.Runtime;
using ATOGRegistration.Workflow.Models.Enums;
using ATOGRegistration.Workflow.Tests.Infrastructure;
using static ATOGRegistration.Workflow.Tests.Infrastructure.TestWorkflows;

namespace ATOGRegistration.Workflow.Tests
{
    /// <summary>
    /// Optional "also do" arrows (from actions the engine routes, and from End steps), releasing a pulled application,
    /// and the officer's step form saved with an action.
    /// </summary>
    public class WorkflowSideEffectAndReleaseTests : IDisposable
    {
        private const string SubjectId = "app-1";

        /// <summary>
        /// Inspection (pull + release, inspection report required for Approve) → Approved, whose "finished" arrow
        /// notifies the applicant. Returning to the applicant also notifies them.
        /// </summary>
        private const string Definition = """
        {
          "code": "SIDE_WF",
          "nodes": [
            { "id": "trigger", "type": "applicationSubmitted", "name": "Submitted" },
            { "id": "inspect", "type": "review", "name": "Inspection",
              "params": {
                "assign": { "by": "role", "roles": ["Inspectors"], "zoneLevel": "Block", "strategy": "pool" },
                "requirePull": true, "allowRelease": true,
                "stageFormId": "inspection-report", "stageFormTitle": "Inspection report",
                "actions": [
                  { "key": "approve", "kind": "wired", "label": "Approve", "stageFormMode": "required" },
                  { "key": "toApp", "kind": "applicant", "label": "Return to Applicant" },
                  { "key": "reject", "kind": "wired", "label": "Reject" }
                ] } },
            { "id": "approved", "type": "end", "name": "Approved", "params": { "outcome": "Approved" } },
            { "id": "rejected", "type": "end", "name": "Rejected", "params": { "outcome": "Rejected" } },
            { "id": "tellReturned", "type": "notify", "name": "Tell applicant (returned)", "params": { "recipients": "applicant", "message": "Please correct your application." } },
            { "id": "tellApproved", "type": "notify", "name": "Tell applicant (approved)", "params": { "recipients": "applicant", "message": "Approved." } }
          ],
          "connections": [
            { "from": "trigger", "output": "next", "to": "inspect" },
            { "from": "inspect", "output": "approve", "to": "approved" },
            { "from": "inspect", "output": "reject", "to": "rejected" },
            { "from": "inspect", "output": "toApp", "to": "tellReturned" },
            { "from": "approved", "output": "finished", "to": "tellApproved" }
          ]
        }
        """;

        private readonly WorkflowTestHost _host = new();

        public WorkflowSideEffectAndReleaseTests()
        {
            AddStandardUsers(_host.Directory);
            _host.Subjects.Add(SubjectId, Applicant, blockId: 1);
        }

        public void Dispose() => _host.Dispose();

        private async Task StartAsync()
        {
            var service = await _host.PublishServiceAsync(Definition);
            using var scope = _host.Scope();
            var started = await _host.Get<IWorkflowEngine>(scope).StartAsync(service, SubjectId, WorkflowTestHost.Actor(Applicant));
            Assert.True(started.Success, started.Message);
        }

        private async Task<WorkflowResult<ActionOutcomeDto>> ActAsync(string userId, string actionKey, string? remarks = null, string? stageForm = null)
        {
            var task = await _host.SingleOpenTaskAsync(SubjectId);
            using var scope = _host.Scope();
            return await _host.Get<IWorkflowEngine>(scope).ExecuteActionAsync(
                new ExecuteActionRequest { TaskId = task.Id, ActionKey = actionKey, Remarks = remarks, StageFormData = stageForm },
                WorkflowTestHost.Actor(userId));
        }

        private async Task<TaskDetailDto?> ActionableAsync(string userId)
        {
            using var scope = _host.Scope();
            return (await _host.Get<IWorkflowQueryService>(scope).GetActionableTaskAsync(SubjectId, userId)).Data;
        }

        private async Task<List<string>> NotificationsAsync()
        {
            using var scope = _host.Scope();
            return await _host.Get<WorkflowDbContext>(scope).utblWfOutbox.AsNoTracking()
                .Where(o => o.EventType == OutboxEvents.Notify)
                .OrderBy(o => o.Id)
                .Select(o => o.PayloadJson)
                .ToListAsync();
        }

        private async Task<IReadOnlyList<TimelineEntryDto>> TimelineAsync()
        {
            using var scope = _host.Scope();
            return await _host.Get<IWorkflowQueryService>(scope).GetTimelineAsync(SubjectId);
        }

        [Fact]
        public void Also_do_steps_may_end_without_a_next_arrow()
        {
            using var scope = _host.Scope();
            var result = _host.Get<IWorkflowDefinitionService>(scope).Validate(Definition);
            Assert.DoesNotContain(result.Issues, i => i.Severity == ValidationSeverity.Error);
        }

        [Fact]
        public void Also_do_arrows_lead_only_to_notify_or_update_fields_off_the_main_path()
        {
            using var scope = _host.Scope();
            var validator = _host.Get<IWorkflowDefinitionService>(scope);

            var toReview = validator.Validate(Definition.Replace(
                "{ \"from\": \"inspect\", \"output\": \"toApp\", \"to\": \"tellReturned\" }",
                "{ \"from\": \"inspect\", \"output\": \"toApp\", \"to\": \"inspect\" }"));
            Assert.Contains(toReview.Issues, i => i.Message.Contains("can only lead to Notify or Update Fields"));

            var shared = validator.Validate(Definition.Replace(
                "{ \"from\": \"inspect\", \"output\": \"reject\", \"to\": \"rejected\" }",
                "{ \"from\": \"inspect\", \"output\": \"reject\", \"to\": \"tellReturned\" }, { \"from\": \"tellReturned\", \"output\": \"next\", \"to\": \"rejected\" }"));
            Assert.Contains(shared.Issues, i => i.Message.Contains("cannot also be on the main path"));
        }

        [Fact]
        public async Task Released_application_goes_back_to_the_pool()
        {
            await StartAsync();
            Assert.True((await ActAsync(Inspector1, ActionKinds.Pull)).Success);

            // The officer who pulled it sees Release next to the step's buttons
            var mine = await ActionableAsync(Inspector1);
            Assert.Equal(new[] { "approve", "toApp", "reject", ActionKinds.Release }, mine!.Actions.Select(a => a.Key));

            var released = await ActAsync(Inspector1, ActionKinds.Release);
            Assert.True(released.Success, released.Message);
            Assert.Equal(WfStatus.UnderReview, released.Data!.Status);
            var task = await _host.SingleOpenTaskAsync(SubjectId);
            Assert.Equal((null, null, WfTaskStatus.Pending), (task.AssignedToId, task.ClaimedById, task.Status));

            // Anyone eligible can pull it again
            Assert.Equal(ActionKinds.Pull, Assert.Single((await ActionableAsync(Inspector2))!.Actions).Kind);
            Assert.True((await ActAsync(Inspector2, ActionKinds.Pull)).Success);
            Assert.Contains(await TimelineAsync(), e => e.EventType == AuditEvents.Released);
        }

        [Fact]
        public async Task Return_to_applicant_runs_its_also_do_notification()
        {
            await StartAsync();
            Assert.True((await ActAsync(Inspector1, ActionKinds.Pull)).Success);

            var returned = await ActAsync(Inspector1, "toApp", "Upload a clear photo");
            Assert.True(returned.Success, returned.Message);
            Assert.Equal(WfStatus.ReturnedToApplicant, returned.Data!.Status);
            Assert.Equal("inspect", (await _host.InstanceAsync(SubjectId)).CurrentNodeId); // the notification did not move it
            Assert.Contains("Please correct your application.", Assert.Single(await NotificationsAsync()));
        }

        [Fact]
        public async Task Required_step_form_is_saved_with_the_action_and_the_end_notifies()
        {
            await StartAsync();
            Assert.True((await ActAsync(Inspector1, ActionKinds.Pull)).Success);
            Assert.Equal("required", (await ActionableAsync(Inspector1))!.Actions.Single(a => a.Key == "approve").StageFormMode);

            Assert.Equal(WorkflowErrorCode.Validation, (await ActAsync(Inspector1, "approve")).ErrorCode);
            Assert.Equal(WorkflowErrorCode.Validation, (await ActAsync(Inspector1, "approve", stageForm: "{}")).ErrorCode);
            Assert.Equal(WorkflowErrorCode.Validation, (await ActAsync(Inspector1, "approve", stageForm: "{\"photo\":\"data:image/png;base64,AAAA\"}")).ErrorCode);

            const string report = "{\"siteVisited\":true,\"checks\":[\"ramp\",\"toilet\"],\"remarks\":\"All fine\"}";
            var approved = await ActAsync(Inspector1, "approve", stageForm: report);
            Assert.True(approved.Success, approved.Message);
            Assert.Equal(WfStatus.Approved, approved.Data!.Status);

            var entry = (await TimelineAsync()).Single(e => e.ActionKey == "approve");
            Assert.Equal(("inspection-report", "Inspection report", report), (entry.StageForm!.FormId, entry.StageForm.Title, entry.StageForm.DataJson));
            Assert.Contains("Approved.", Assert.Single(await NotificationsAsync()));
        }

        [Fact]
        public async Task Only_roles_mapped_to_the_report_form_may_fill_it()
        {
            // The inspection report is filled by SWOs only, so the inspector (Inspectors) cannot approve with it
            _host.Forms.StageFormRoles["inspection-report"] = new[] { "SWO" };
            await StartAsync();
            Assert.True((await ActAsync(Inspector1, ActionKinds.Pull)).Success);

            var detail = await ActionableAsync(Inspector1);
            Assert.Equal((false, "SWO"), (detail!.CanFillStageForm, string.Join(",", detail.StageFormRoles!)));
            Assert.Equal(WorkflowErrorCode.Forbidden, (await ActAsync(Inspector1, "approve", stageForm: "{\"ok\":true}")).ErrorCode);
            Assert.Equal(WorkflowErrorCode.Forbidden, (await ActAsync(Inspector1, "approve")).ErrorCode); // required: refused too

            // Actions that do not ask for the form (or leave an optional one empty) still work; answers are not kept
            Assert.True((await ActAsync(Inspector1, "reject", "Not eligible", stageForm: "{\"ok\":true}")).Success);
            Assert.All(await TimelineAsync(), e => Assert.Null(e.StageForm));
        }

        [Fact]
        public async Task A_step_form_that_is_not_a_report_form_cannot_be_filled()
        {
            _host.Forms.StageFormRoles["inspection-report"] = null; // e.g. turned back into an application form
            await StartAsync();
            Assert.True((await ActAsync(Inspector1, ActionKinds.Pull)).Success);
            Assert.False((await ActionableAsync(Inspector1))!.CanFillStageForm);
            Assert.Equal(WorkflowErrorCode.InvalidState, (await ActAsync(Inspector1, "approve", stageForm: "{\"ok\":true}")).ErrorCode);
        }

        [Fact]
        public async Task Actions_that_do_not_ask_for_the_step_form_ignore_it()
        {
            await StartAsync();
            Assert.True((await ActAsync(Inspector1, ActionKinds.Pull)).Success);

            var rejected = await ActAsync(Inspector1, "reject", "Not eligible", stageForm: "{\"remarks\":\"x\"}");
            Assert.True(rejected.Success, rejected.Message);
            Assert.All(await TimelineAsync(), e => Assert.Null(e.StageForm));
            Assert.Empty(await NotificationsAsync()); // the Rejected end has no "finished" arrow
        }
    }
}
