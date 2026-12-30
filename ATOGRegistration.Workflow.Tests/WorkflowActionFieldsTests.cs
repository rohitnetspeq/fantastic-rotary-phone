using ATOGRegistration.Workflow.Interfaces;
using ATOGRegistration.Workflow.Models.Constants;
using ATOGRegistration.Workflow.Models.Dtos;
using ATOGRegistration.Workflow.Models.Dtos.Runtime;
using ATOGRegistration.Workflow.Models.Enums;
using ATOGRegistration.Workflow.Tests.Infrastructure;
using static ATOGRegistration.Workflow.Tests.Infrastructure.TestWorkflows;

namespace ATOGRegistration.Workflow.Tests
{
    /// <summary>Per-action remarks (hidden / optional / required) and attached documents.</summary>
    public class WorkflowActionFieldsTests : IDisposable
    {
        /// <summary>
        /// Review offers: Approve (no remarks asked), Verify (verification report required), Reject (into a Rejected
        /// End: remarks always required even though set optional) and Return to applicant (always required).
        /// </summary>
        private const string Definition = """
        {
          "schemaVersion": 1,
          "code": "TEST_SERVICE_WF",
          "nodes": [
            { "id": "trigger", "type": "applicationSubmitted", "name": "Submitted" },
            { "id": "review", "type": "review", "name": "Review", "params": {
                "assign": { "by": "role", "roles": ["HQ Official"], "zoneLevel": "State", "strategy": "pool" },
                "actions": [
                  { "key": "approve", "kind": "wired", "label": "Approve", "finalApproval": true, "remarksMode": "hidden" },
                  { "key": "verify", "kind": "wired", "label": "Verify and approve", "finalApproval": true,
                    "document": { "mode": "required", "label": "Verification report" } },
                  { "key": "reject", "kind": "wired", "label": "Reject", "remarksMode": "optional",
                    "document": { "mode": "optional" } },
                  { "key": "return", "kind": "applicant", "label": "Return to applicant", "remarksMode": "hidden" }
                ] } },
            { "id": "approved", "type": "end", "name": "Approved", "params": { "outcome": "Approved" } },
            { "id": "rejected", "type": "end", "name": "Rejected", "params": { "outcome": "Rejected" } }
          ],
          "connections": [
            { "from": "trigger", "output": "next", "to": "review" },
            { "from": "review", "output": "approve", "to": "approved" },
            { "from": "review", "output": "verify", "to": "approved" },
            { "from": "review", "output": "reject", "to": "rejected" }
          ]
        }
        """;

        private readonly WorkflowTestHost _host = new();

        public WorkflowActionFieldsTests()
        {
            AddStandardUsers(_host.Directory);
        }

        public void Dispose() => _host.Dispose();

        private async Task StartAsync()
        {
            _host.Subjects.Add("app", Applicant);
            var service = await _host.PublishServiceAsync(Definition);
            using var scope = _host.Scope();
            var started = await _host.Get<IWorkflowEngine>(scope).StartAsync(service, "app", WorkflowTestHost.Actor(Applicant));
            Assert.True(started.Success, started.Message);
        }

        private async Task<TaskDetailDto> TaskAsync()
        {
            using var scope = _host.Scope();
            return (await _host.Get<IWorkflowQueryService>(scope).GetActionableTaskAsync("app", Hq1)).Data!;
        }

        private async Task<WorkflowResult<ActionOutcomeDto>> ActAsync(string key, string? remarks = null, ActionDocumentRef? document = null)
        {
            var task = await TaskAsync();
            using var scope = _host.Scope();
            return await _host.Get<IWorkflowEngine>(scope).ExecuteActionAsync(
                new ExecuteActionRequest { TaskId = task.Task.TaskId, ActionKey = key, Remarks = remarks, Document = document },
                WorkflowTestHost.Actor(Hq1));
        }

        private async Task<IReadOnlyList<TimelineEntryDto>> TimelineAsync()
        {
            using var scope = _host.Scope();
            return await _host.Get<IWorkflowQueryService>(scope).GetTimelineAsync("app");
        }

        [Fact]
        public async Task Each_action_offers_its_remarks_and_document_settings()
        {
            await StartAsync();
            var actions = (await TaskAsync()).Actions.ToDictionary(a => a.Key);

            Assert.Equal(FieldModes.Hidden, actions["approve"].RemarksMode);
            Assert.Equal(FieldModes.Hidden, actions["approve"].DocumentMode);
            Assert.Equal(FieldModes.Optional, actions["verify"].RemarksMode);
            Assert.Equal(FieldModes.Required, actions["verify"].DocumentMode);
            Assert.Equal("Verification report", actions["verify"].DocumentLabel);

            // Rejecting and returning always need a reason, whatever the setting says
            Assert.Equal(FieldModes.Required, actions["reject"].RemarksMode);
            Assert.True(actions["reject"].RemarksRequired);
            Assert.Equal(FieldModes.Required, actions["return"].RemarksMode);
        }

        [Fact]
        public async Task Rejecting_needs_remarks_even_when_set_optional()
        {
            await StartAsync();

            var refused = await ActAsync("reject");
            Assert.Equal(WorkflowErrorCode.Validation, refused.ErrorCode);

            var rejected = await ActAsync("reject", "Documents are forged.");
            Assert.True(rejected.Success, rejected.Message);
            Assert.Equal(WfStatus.Rejected, rejected.Data!.Status);
        }

        [Fact]
        public async Task Remarks_of_an_action_that_does_not_ask_for_them_are_dropped()
        {
            await StartAsync();

            Assert.True((await ActAsync("approve", "ignored")).Success);
            Assert.Null((await TimelineAsync()).Single(e => e.ActionKey == "approve").Remarks);
        }

        [Fact]
        public async Task A_required_document_must_be_attached_and_is_kept_in_the_history()
        {
            await StartAsync();

            var refused = await ActAsync("verify");
            Assert.Equal(WorkflowErrorCode.Validation, refused.ErrorCode);
            Assert.Contains("Verification report", refused.Message);

            var document = new ActionDocumentRef { Path = "/uploads/documents/3f2a.pdf", FileName = "site-visit.pdf" };
            Assert.True((await ActAsync("verify", document: document)).Success);

            var entry = (await TimelineAsync()).Single(e => e.ActionKey == "verify");
            Assert.Equal("/uploads/documents/3f2a.pdf", entry.Document!.Path);
            Assert.Equal("site-visit.pdf", entry.Document.FileName);
            Assert.Single(await TimelineAsync(), e => e.Document != null); // only on the action's own entry
        }

        [Fact]
        public async Task A_document_on_an_action_without_one_is_ignored_and_a_bad_path_is_refused()
        {
            await StartAsync();

            var bad = await ActAsync("reject", "No", new ActionDocumentRef { Path = "/uploads/../appsettings.json" });
            Assert.Equal(WorkflowErrorCode.Validation, bad.ErrorCode);

            Assert.True((await ActAsync("approve", document: new ActionDocumentRef { Path = "/uploads/documents/x.pdf" })).Success);
            Assert.All(await TimelineAsync(), e => Assert.Null(e.Document));
        }

        [Fact]
        public void Unknown_modes_are_reported_when_validating()
        {
            using var scope = _host.Scope();
            var result = _host.Get<IWorkflowDefinitionService>(scope).Validate(
                Definition.Replace("\"remarksMode\": \"hidden\" },", "\"remarksMode\": \"sometimes\" },")
                          .Replace("\"mode\": \"required\"", "\"mode\": \"maybe\""));
            Assert.Contains(result.Issues, i => i.Message.Contains("remarks must be hidden, optional or required"));
            Assert.Contains(result.Issues, i => i.Message.Contains("document must be hidden, optional or required"));
        }
    }
}
