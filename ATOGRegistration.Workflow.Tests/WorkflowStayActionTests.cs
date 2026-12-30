using Microsoft.EntityFrameworkCore;
using ATOGRegistration.Workflow.Data;
using ATOGRegistration.Workflow.Interfaces;
using ATOGRegistration.Workflow.Models.Constants;
using ATOGRegistration.Workflow.Models.Dtos.Notifications;
using ATOGRegistration.Workflow.Models.Dtos.Runtime;
using ATOGRegistration.Workflow.Models.Enums;
using ATOGRegistration.Workflow.Tests.Infrastructure;
using System.Text.Json;
using static ATOGRegistration.Workflow.Tests.Infrastructure.TestWorkflows;

namespace ATOGRegistration.Workflow.Tests
{
    /// <summary>
    /// "Stay" buttons record something (remarks, a form, field updates, the actionTaken event) without moving the
    /// application: on officer steps, and for the officers of a Wait for Event step while the applicant's part waits.
    /// </summary>
    public class WorkflowStayActionTests : IDisposable
    {
        private const string SubjectId = "app-1";

        private static readonly string Workflow = ThreeLevelLicence
            // The district officer may add a note without forwarding
            .Replace("{ \"key\": \"fwd\",     \"kind\": \"wired\",   \"label\": \"Forward to HQ\" },",
                "{ \"key\": \"fwd\",     \"kind\": \"wired\",   \"label\": \"Forward to HQ\" },\n                  { \"key\": \"note\",    \"kind\": \"stay\",    \"label\": \"Add note\", \"remarksMode\": \"required\" },\n                  { \"key\": \"prepared\", \"kind\": \"stay\",  \"label\": \"Save report\", \"statusCode\": 301 },")
            // While the fee is unpaid, the SWO may waive charges
            .Replace("\"params\": { \"eventKey\": \"payment\", \"label\": \"Licence fee\",",
                "\"params\": { \"eventKey\": \"payment\", \"label\": \"Licence fee\", \"officerRoles\": [\"SWO\"], \"officerActions\": [ { \"key\": \"waive\", \"kind\": \"stay\", \"label\": \"Waive charges\", \"remarksMode\": \"required\" } ],");

        private readonly WorkflowTestHost _host = new();

        public WorkflowStayActionTests()
        {
            AddStandardUsers(_host.Directory);
            _host.Subjects.Add(SubjectId, Applicant, blockId: 1);
        }

        public void Dispose() => _host.Dispose();

        private async Task StartAsync()
        {
            var service = await _host.PublishServiceAsync(Workflow);
            using var scope = _host.Scope();
            Assert.True((await _host.Get<IWorkflowEngine>(scope).StartAsync(service, SubjectId, WorkflowTestHost.Actor(Applicant))).Success);
        }

        private async Task<Models.Dtos.WorkflowResult<ActionOutcomeDto>> ActAsync(string userId, string actionKey, string? remarks = null)
        {
            var task = await _host.SingleOpenTaskAsync(SubjectId);
            using var scope = _host.Scope();
            return await _host.Get<IWorkflowEngine>(scope).ExecuteActionAsync(
                new ExecuteActionRequest { TaskId = task.Id, ActionKey = actionKey, Remarks = remarks }, WorkflowTestHost.Actor(userId));
        }

        private async Task<TaskDetailDto?> DetailAsync(string userId)
        {
            using var scope = _host.Scope();
            return (await _host.Get<IWorkflowQueryService>(scope).GetActionableTaskAsync(SubjectId, userId)).Data;
        }

        private async Task<ActionTakenPayload> LastActionTakenAsync()
        {
            using var scope = _host.Scope();
            var row = await _host.Get<WorkflowDbContext>(scope).utblWfOutbox.AsNoTracking()
                .Where(o => o.EventType == OutboxEvents.ActionTaken).OrderByDescending(o => o.Id).FirstAsync();
            return JsonSerializer.Deserialize<ActionTakenPayload>(row.PayloadJson, new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        }

        [Fact]
        public async Task A_stay_button_on_an_officer_step_records_without_moving()
        {
            await StartAsync();
            Assert.True((await ActAsync(Inspector1, "fwd")).Success);
            var atDistrict = await _host.SingleOpenTaskAsync(SubjectId);

            Assert.False((await ActAsync(Swo, "note")).Success); // remarks required
            var noted = await ActAsync(Swo, "note", "Spoke to the applicant; documents in order.");
            Assert.True(noted.Success, noted.Message);

            var still = await _host.SingleOpenTaskAsync(SubjectId);
            Assert.Equal((atDistrict.Id, "lvl2", WfTaskStatus.Pending), (still.Id, still.NodeId, still.Status is WfTaskStatus.Claimed ? WfTaskStatus.Pending : still.Status));
            Assert.Equal((ActionKinds.Stay, "note"), ((await LastActionTakenAsync()).ActionKind, (await LastActionTakenAsync()).ActionKey));

            // It can still move on afterwards
            Assert.Equal("HQ Final Approval", (await ActAsync(Swo, "fwd")).Data!.CurrentNodeName);
        }

        [Fact]
        public async Task A_stay_button_may_show_its_own_status_until_the_application_moves_on()
        {
            await StartAsync();
            Assert.True((await ActAsync(Inspector1, "fwd")).Success);

            // A note keeps the step's status; saving the report shows "Report prepared – awaiting signed copy"
            Assert.True((await ActAsync(Swo, "note", "Checked.")).Success);
            Assert.NotEqual(301, _host.Subjects.StatusChanges.Last().HostStatusCode);
            var prepared = await ActAsync(Swo, "prepared");
            Assert.True(prepared.Success, prepared.Message);
            Assert.Equal(301, _host.Subjects.StatusChanges.Last().HostStatusCode);
            Assert.Equal("lvl2", (await _host.SingleOpenTaskAsync(SubjectId)).NodeId);

            // The next step shows its own status again
            Assert.True((await ActAsync(Swo, "fwd")).Success);
            Assert.NotEqual(301, _host.Subjects.StatusChanges.Last().HostStatusCode);
        }

        [Fact]
        public async Task The_officers_of_a_wait_record_while_the_applicant_pays()
        {
            await StartAsync();
            Assert.True((await ActAsync(Inspector1, "fwd")).Success);
            Assert.True((await ActAsync(Swo, "fwd")).Success);
            Assert.Equal(WfStatus.ApprovedPaymentPending, (await ActAsync(Hq1, "approve")).Data!.Status);

            // The applicant pays as before: no officer buttons
            var applicant = (await DetailAsync(Applicant))!;
            Assert.Equal("payment", applicant.WaitingForEvent);
            Assert.DoesNotContain(applicant.Actions, a => a.Key == "waive");

            // The SWO waives charges: recorded, the wait goes on
            var swo = (await DetailAsync(Swo))!;
            Assert.True(swo.CanAct);
            Assert.Null(swo.WaitingForEvent);
            Assert.Equal("waive", Assert.Single(swo.Actions).Key);
            Assert.Null(await DetailAsync(Inspector1));

            var waived = await ActAsync(Swo, "waive", "Late fee waived: order 12/2026.");
            Assert.True(waived.Success, waived.Message);
            Assert.Equal((WfStatus.ApprovedPaymentPending, "Payment Pending"), (waived.Data!.Status, waived.Data.CurrentNodeName));
            var taken = await LastActionTakenAsync();
            Assert.Equal((ActionKinds.Stay, "waive", "Late fee waived: order 12/2026."), (taken.ActionKind, taken.ActionKey, taken.Remarks));
            Assert.False((await ActAsync(Inspector1, "waive", "Not mine")).Success);

            // The payment still ends the wait
            using (var scope = _host.Scope())
            {
                var paid = await _host.Get<IWorkflowEngine>(scope).SignalEventAsync(new EventSignalRequest { SubjectId = SubjectId, EventKey = "payment" }, WorkflowTestHost.Actor(Applicant));
                Assert.Equal("Generate Licence", paid.Data!.CurrentNodeName);
            }
        }

        [Fact]
        public void Officer_buttons_of_a_wait_must_only_record_and_need_roles()
        {
            var moving = Workflow.Replace("\"key\": \"waive\", \"kind\": \"stay\"", "\"key\": \"waive\", \"kind\": \"wired\"");
            var noRoles = Workflow.Replace("\"officerRoles\": [\"SWO\"], ", string.Empty);
            using var scope = _host.Scope();
            var definitions = _host.Get<IWorkflowDefinitionService>(scope);
            Assert.Contains(definitions.Validate(moving).Issues, i => i.Message.Contains("must record without moving"));
            Assert.Contains(definitions.Validate(noRoles).Issues, i => i.Message.Contains("roles of the officers"));
            Assert.DoesNotContain(definitions.Validate(Workflow).Issues, i => i.Severity == Models.Dtos.Definitions.ValidationSeverity.Error);
        }
    }
}
