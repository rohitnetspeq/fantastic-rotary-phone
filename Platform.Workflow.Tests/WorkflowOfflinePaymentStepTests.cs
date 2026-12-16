using Microsoft.EntityFrameworkCore;
using Platform.Workflow.Data;
using Platform.Workflow.Interfaces;
using Platform.Workflow.Models.Constants;
using Platform.Workflow.Models.Dtos.Notifications;
using Platform.Workflow.Models.Dtos.Runtime;
using Platform.Workflow.Tests.Infrastructure;
using System.Text.Json;
using static Platform.Workflow.Tests.Infrastructure.TestWorkflows;

namespace Platform.Workflow.Tests
{
    /// <summary>
    /// A step that verifies fees paid offline passes the setting and what the button does on its actionTaken event (the
    /// host accepts or rejects the bank receipt), and offers the setting on its task.
    /// </summary>
    public class WorkflowOfflinePaymentStepTests : IDisposable
    {
        private const string SubjectId = "app-1";

        private static readonly string VerifyingWorkflow = ThreeLevelLicence.Replace(
            "\"slaHours\": 72,",
            "\"slaHours\": 72, \"verifiesOfflinePayments\": true, \"offlinePaymentPurpose\": \"licence-fee\",");

        private readonly WorkflowTestHost _host = new();

        public WorkflowOfflinePaymentStepTests()
        {
            AddStandardUsers(_host.Directory);
            _host.Subjects.Add(SubjectId, Applicant, blockId: 1);
        }

        public void Dispose() => _host.Dispose();

        private async Task<ActionTakenPayload> ActAsync(string userId, string actionKey, string? remarks = null)
        {
            var task = await _host.SingleOpenTaskAsync(SubjectId);
            using (var scope = _host.Scope())
            {
                var result = await _host.Get<IWorkflowEngine>(scope).ExecuteActionAsync(
                    new ExecuteActionRequest { TaskId = task.Id, ActionKey = actionKey, Remarks = remarks }, WorkflowTestHost.Actor(userId));
                Assert.True(result.Success, result.Message);
            }
            using (var scope = _host.Scope())
            {
                var row = await _host.Get<WorkflowDbContext>(scope).utblWfOutbox.AsNoTracking()
                    .Where(o => o.EventType == OutboxEvents.ActionTaken).OrderByDescending(o => o.Id).FirstAsync();
                return JsonSerializer.Deserialize<ActionTakenPayload>(row.PayloadJson, new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
            }
        }

        private async Task StartAsync()
        {
            var service = await _host.PublishServiceAsync(VerifyingWorkflow);
            using var scope = _host.Scope();
            Assert.True((await _host.Get<IWorkflowEngine>(scope).StartAsync(service, SubjectId, WorkflowTestHost.Actor(Applicant))).Success);
        }

        [Fact]
        public async Task The_step_setting_and_the_buttons_meaning_reach_the_host()
        {
            await StartAsync();

            using (var scope = _host.Scope())
            {
                var detail = (await _host.Get<IWorkflowQueryService>(scope).GetActionableTaskAsync(SubjectId, Inspector1)).Data!;
                Assert.Equal((true, "licence-fee"), (detail.VerifiesOfflinePayments, detail.OfflinePaymentPurpose));
            }

            var returned = await ActAsync(Inspector1, "toApp", "Receipt not readable");
            Assert.Equal((ActionKinds.Applicant, false, true, "licence-fee"), (returned.ActionKind, returned.Rejects, returned.VerifiesOfflinePayments, returned.OfflinePaymentPurpose));
            Assert.Equal("Receipt not readable", returned.Remarks);

            await ActAsync(Applicant, ActionKinds.Resubmit);
            var forwarded = await ActAsync(Inspector1, "fwd");
            Assert.Equal((ActionKinds.Wired, false, true), (forwarded.ActionKind, forwarded.Rejects, forwarded.VerifiesOfflinePayments));

            // The next step does not verify
            var atDistrict = await ActAsync(Swo, "toApp", "Wrong ward");
            Assert.False(atDistrict.VerifiesOfflinePayments);
        }

        [Fact]
        public async Task A_button_into_a_rejecting_end_is_marked_as_rejecting()
        {
            await StartAsync();
            var rejected = await ActAsync(Inspector1, "rej", "Not eligible");
            Assert.Equal((ActionKinds.Wired, true), (rejected.ActionKind, rejected.Rejects));
        }
    }
}
