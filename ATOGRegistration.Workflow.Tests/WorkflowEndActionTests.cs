using Microsoft.EntityFrameworkCore;
using ATOGRegistration.Workflow.Data;
using ATOGRegistration.Workflow.Interfaces;
using ATOGRegistration.Workflow.Models.Constants;
using ATOGRegistration.Workflow.Models.Dtos;
using ATOGRegistration.Workflow.Models.Dtos.Notifications;
using ATOGRegistration.Workflow.Models.Dtos.Runtime;
using ATOGRegistration.Workflow.Models.Enums;
using ATOGRegistration.Workflow.Tests.Infrastructure;
using System.Text.Json;
using static ATOGRegistration.Workflow.Tests.Infrastructure.TestWorkflows;

namespace ATOGRegistration.Workflow.Tests
{
    public class WorkflowEndActionTests : IDisposable
    {
        /// <summary>Submitted → Approved, where HQ officials may still reject or cancel the approved application.</summary>
        private const string ApprovedWithOverrides = """
        {
          "schemaVersion": 1,
          "code": "TEST_SERVICE_WF",
          "nodes": [
            { "id": "trigger", "type": "applicationSubmitted", "name": "Submitted" },
            { "id": "approved", "type": "end", "name": "Approved", "params": {
                "outcome": "Approved",
                "afterEndActions": [
                  { "key": "reject", "label": "Reject", "outcome": "Rejected", "roles": ["HQ Official"] },
                  { "key": "cancel", "label": "Cancel", "outcome": "Cancelled", "roles": ["HQ Official"] }
                ] } }
          ],
          "connections": [ { "from": "trigger", "output": "next", "to": "approved" } ]
        }
        """;

        /// <summary>Submitted → Approved, where HQ officials may generate the licence (once) after the end.</summary>
        private const string ApprovedWithGenerate = """
        {
          "schemaVersion": 1,
          "code": "TEST_SERVICE_WF",
          "nodes": [
            { "id": "trigger", "type": "applicationSubmitted", "name": "Submitted" },
            { "id": "approved", "type": "end", "name": "Approved", "params": {
                "outcome": "Approved",
                "afterEndActions": [
                  { "key": "generateLicence", "label": "Generate licence", "behaviour": "issue", "roles": ["HQ Official"] },
                  { "key": "cancel", "label": "Cancel", "outcome": "Cancelled", "roles": ["HQ Official"] }
                ] } }
          ],
          "connections": [ { "from": "trigger", "output": "next", "to": "approved" } ]
        }
        """;

        private readonly WorkflowTestHost _host = new();

        public WorkflowEndActionTests()
        {
            AddStandardUsers(_host.Directory);
            _host.Subjects.Add("app", Applicant);
        }

        public void Dispose() => _host.Dispose();

        private async Task StartApprovedAsync(string definition = ApprovedWithOverrides)
        {
            var service = await _host.PublishServiceAsync(definition);
            using var scope = _host.Scope();
            var started = await _host.Get<IWorkflowEngine>(scope).StartAsync(service, "app", WorkflowTestHost.Actor(Applicant));
            Assert.True(started.Success, started.Message);
            Assert.Equal(WfStatus.Approved, started.Data!.Status);
        }

        private async Task<WorkflowResult<ActionOutcomeDto>> EndActionAsync(string user, string key, string remarks = "Documents were forged")
        {
            using var scope = _host.Scope();
            return await _host.Get<IWorkflowEngine>(scope).ExecuteEndActionAsync(
                new EndActionRequest { SubjectId = "app", ActionKey = key, Remarks = remarks }, WorkflowTestHost.Actor(user));
        }

        private async Task<IReadOnlyList<AvailableActionDto>> EndActionsForAsync(string user)
        {
            using var scope = _host.Scope();
            return await _host.Get<IWorkflowQueryService>(scope).GetEndActionsAsync("app", user);
        }

        [Fact]
        public async Task Allowed_user_can_reject_an_approved_application_with_remarks()
        {
            await StartApprovedAsync();
            Assert.Equal(new[] { "reject", "cancel" }, (await EndActionsForAsync(Hq1)).Select(a => a.Key));

            var result = await EndActionAsync(Hq1, "reject");

            Assert.True(result.Success, result.Message);
            var instance = await _host.InstanceAsync("app");
            Assert.Equal(WfStatus.Rejected, instance.Status);
            Assert.False(instance.IsApproved);
            Assert.NotNull(instance.CompletedOn);
            Assert.Equal(WfStatus.Rejected, _host.Subjects.StatusChanges.Last().Status);
            Assert.Equal("Documents were forged", _host.Subjects.StatusChanges.Last().Remarks);

            // Rejecting again is not offered; cancelling still is
            Assert.Equal(new[] { "cancel" }, (await EndActionsForAsync(Hq1)).Select(a => a.Key));
            Assert.Equal(WorkflowErrorCode.InvalidState, (await EndActionAsync(Hq1, "reject")).ErrorCode);
        }

        [Fact]
        public async Task Other_users_cannot_use_after_end_actions()
        {
            await StartApprovedAsync();

            Assert.Empty(await EndActionsForAsync(Inspector1));
            Assert.Equal(WorkflowErrorCode.Forbidden, (await EndActionAsync(Inspector1, "reject")).ErrorCode);
            Assert.Equal(WfStatus.Approved, (await _host.InstanceAsync("app")).Status);
        }

        private async Task<List<ActionTakenPayload>> ActionsTakenAsync()
        {
            using var scope = _host.Scope();
            var rows = await _host.Get<WorkflowDbContext>(scope).utblWfOutbox.AsNoTracking()
                .Where(o => o.EventType == OutboxEvents.ActionTaken).OrderBy(o => o.Id).Select(o => o.PayloadJson).ToListAsync();
            return rows.Select(r => JsonSerializer.Deserialize<ActionTakenPayload>(r, new JsonSerializerOptions(JsonSerializerDefaults.Web))!).ToList();
        }

        [Fact]
        public async Task After_end_actions_report_the_button_taken()
        {
            await StartApprovedAsync();

            Assert.True((await EndActionAsync(Hq1, "cancel")).Success);

            // Like a step's button, so a licence or document issued "when a workflow button is taken" follows its key
            var taken = Assert.Single(await ActionsTakenAsync());
            Assert.Equal("cancel", taken.ActionKey);
            Assert.Equal(ActionKinds.EndAction, taken.ActionKind);
            Assert.Equal("approved", taken.NodeId);
            Assert.Equal(Hq1, taken.ActorId);
            Assert.False(taken.VerifiesOfflinePayments);
        }

        [Fact]
        public async Task Issue_action_reports_its_key_changes_nothing_and_is_offered_once()
        {
            await StartApprovedAsync(ApprovedWithGenerate);
            var generate = (await EndActionsForAsync(Hq1)).Single(a => a.Key == "generateLicence");
            Assert.Equal(FieldModes.Optional, generate.RemarksMode);
            Assert.Equal("primary", generate.Style);

            var result = await EndActionAsync(Hq1, "generateLicence", "");

            Assert.True(result.Success, result.Message);
            var instance = await _host.InstanceAsync("app");
            Assert.Equal(WfStatus.Approved, instance.Status);
            Assert.True(instance.IsApproved);
            Assert.Equal("generateLicence", Assert.Single(await ActionsTakenAsync()).ActionKey);

            // Taken once: no longer offered, refused if sent again; the other actions stay
            Assert.Equal(new[] { "cancel" }, (await EndActionsForAsync(Hq1)).Select(a => a.Key));
            Assert.Equal(WorkflowErrorCode.InvalidState, (await EndActionAsync(Hq1, "generateLicence", "")).ErrorCode);
        }

        [Fact]
        public async Task Issue_action_is_valid_in_the_designer()
        {
            using var scope = _host.Scope();
            var result = _host.Get<IWorkflowDefinitionService>(scope).Validate(ApprovedWithGenerate);

            Assert.DoesNotContain(result.Issues, i => i.Message.Contains("generate licence", StringComparison.OrdinalIgnoreCase));
        }

        [Fact]
        public async Task Remarks_are_required()
        {
            await StartApprovedAsync();

            Assert.Equal(WorkflowErrorCode.Validation, (await EndActionAsync(Hq1, "cancel", " ")).ErrorCode);
        }

        [Fact]
        public async Task End_steps_without_after_end_actions_offer_nothing()
        {
            await StartApprovedAsync(ApprovedWithOverrides.Replace("\"afterEndActions\"", "\"unused\""));

            Assert.Empty(await EndActionsForAsync(Hq1));
            Assert.Equal(WorkflowErrorCode.InvalidState, (await EndActionAsync(Hq1, "reject")).ErrorCode);
        }

        [Fact]
        public async Task After_end_action_needs_roles_or_a_permission()
        {
            using var scope = _host.Scope();
            var result = _host.Get<IWorkflowDefinitionService>(scope).Validate(ApprovedWithOverrides.Replace("\"roles\": [\"HQ Official\"]", "\"roles\": []"));

            Assert.Contains(result.Issues, i => i.Message.Contains("choose who may use", StringComparison.OrdinalIgnoreCase));
        }
    }
}
