using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ATOGRegistration.Workflow.Data;
using ATOGRegistration.Workflow.Interfaces;
using ATOGRegistration.Workflow.Interfaces.Adapters;
using ATOGRegistration.Workflow.Models.Constants;
using ATOGRegistration.Workflow.Models.Dtos.Definitions;
using ATOGRegistration.Workflow.Models.Dtos.Notifications;
using ATOGRegistration.Workflow.Models.Dtos.Runtime;
using ATOGRegistration.Workflow.Models.Enums;
using ATOGRegistration.Workflow.Tests.Infrastructure;
using System.Text.Json;
using static ATOGRegistration.Workflow.Tests.Infrastructure.TestWorkflows;

namespace ATOGRegistration.Workflow.Tests
{
    /// <summary>
    /// Buttons and the applicant's fee: a return for the payment only, what a button does to waiting bank receipts,
    /// buttons that need the fees settled, and a receipt rejected outside the workflow.
    /// </summary>
    public class WorkflowFeeSettingsTests : IDisposable
    {
        private const string SubjectId = "app-1";

        private static readonly string Workflow = ThreeLevelLicence
            .Replace("\"slaHours\": 72,", "\"slaHours\": 72, \"verifiesOfflinePayments\": true,")
            .Replace("{ \"key\": \"toApp\", \"kind\": \"applicant\", \"label\": \"Return to Applicant\", \"remarks\": true, \"pickFields\": true },",
                "{ \"key\": \"toApp\", \"kind\": \"applicant\", \"label\": \"Return to Applicant\", \"remarks\": true, \"pickFields\": true, \"receiptOutcome\": \"leave\" },\n"
                + "                  { \"key\": \"forPay\", \"kind\": \"hold\", \"label\": \"Return for the payment\", \"applicantMayChange\": \"payment\" },")
            .Replace("{ \"key\": \"approve\",  \"kind\": \"wired\",      \"label\": \"Approve\", \"finalApproval\": true },",
                "{ \"key\": \"approve\",  \"kind\": \"wired\",      \"label\": \"Approve\", \"finalApproval\": true, \"requirePaidFees\": true },");

        private sealed class FakeGuard : IWorkflowActionGuard
        {
            public string? Refuse { get; set; }
            public List<WorkflowActionGuardContext> Asked { get; } = new();

            public Task<string?> CheckAsync(WorkflowActionGuardContext context, CancellationToken cancellationToken = default)
            {
                Asked.Add(context);
                return Task.FromResult(context.Action.RequirePaidFees ? Refuse : null);
            }
        }

        private readonly FakeGuard _guard = new();
        private readonly WorkflowTestHost _host;

        public WorkflowFeeSettingsTests()
        {
            _host = new WorkflowTestHost(configure: (services, _) => services.AddSingleton<IWorkflowActionGuard>(_guard));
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

        private async Task<Models.Dtos.WorkflowResult<ActionOutcomeDto>> ReturnForPaymentAsync()
        {
            using var scope = _host.Scope();
            return await _host.Get<IWorkflowEngine>(scope).ReturnForPaymentAsync(
                new SubjectSignalRequest { SubjectId = SubjectId, Remarks = "Bank receipt BR-7 was not accepted: amount differs." }, WorkflowActor.System);
        }

        [Fact]
        public async Task A_return_for_the_payment_only_keeps_the_form_and_rejects_the_receipt()
        {
            await StartAsync();
            var returned = await ActAsync(Inspector1, "forPay", "The bank receipt is not readable.");
            Assert.True(returned.Success, returned.Message);
            Assert.Equal(ReceiptOutcomes.Reject, (await LastActionTakenAsync()).ReceiptOutcome);

            var applicant = (await DetailAsync(Applicant))!;
            Assert.Equal((true, WfTaskType.Applicant), (applicant.PaymentOnly, applicant.Task.TaskType));
            Assert.Empty(applicant.EditableFields);
            Assert.Equal(WfStatus.OnHold, (await _host.InstanceAsync(SubjectId)).Status);

            // Back to the same step and officer
            Assert.True((await ActAsync(Applicant, ActionKinds.Resubmit)).Success);
            var back = await _host.SingleOpenTaskAsync(SubjectId);
            Assert.Equal("lvl1", back.NodeId);
            Assert.False((await DetailAsync(Inspector1))!.PaymentOnly);
        }

        [Fact]
        public async Task A_return_for_a_document_can_leave_the_receipt_waiting()
        {
            await StartAsync();
            Assert.True((await ActAsync(Inspector1, "toApp", "Upload a clearer age proof.")).Success);
            Assert.Equal(ReceiptOutcomes.Leave, (await LastActionTakenAsync()).ReceiptOutcome);
            Assert.False((await DetailAsync(Applicant))!.PaymentOnly);

            // Buttons that say nothing leave it to the default for their kind
            Assert.True((await ActAsync(Applicant, ActionKinds.Resubmit)).Success);
            Assert.True((await ActAsync(Inspector1, "fwd")).Success);
            Assert.Null((await LastActionTakenAsync()).ReceiptOutcome);
        }

        [Fact]
        public async Task A_button_that_needs_settled_fees_is_refused_by_the_host_guard()
        {
            await StartAsync();
            Assert.True((await ActAsync(Inspector1, "fwd")).Success);
            Assert.True((await ActAsync(Swo, "fwd")).Success);

            _guard.Refuse = "'Approve' needs the fees settled: bank receipt BR-7 is awaiting verification.";
            var refused = await ActAsync(Hq1, "approve");
            Assert.False(refused.Success);
            Assert.Equal(_guard.Refuse, refused.Message);
            Assert.Equal("lvl3", (await _host.SingleOpenTaskAsync(SubjectId)).NodeId);
            var asked = _guard.Asked.Last();
            Assert.Equal((SubjectId, "lvl3", "approve", Hq1), (asked.SubjectId, asked.NodeId, asked.Action.Key, asked.ActorId));

            _guard.Refuse = null;
            Assert.True((await ActAsync(Hq1, "approve")).Success);
        }

        [Fact]
        public async Task A_receipt_rejected_outside_the_workflow_sends_it_back_for_the_payment_only()
        {
            await StartAsync();
            var officerTask = await _host.SingleOpenTaskAsync(SubjectId);

            var returned = await ReturnForPaymentAsync();
            Assert.True(returned.Success, returned.Message);
            var instance = await _host.InstanceAsync(SubjectId);
            Assert.Equal(WfStatus.ReturnedToApplicant, instance.Status);
            var applicant = (await DetailAsync(Applicant))!;
            Assert.True(applicant.PaymentOnly);
            Assert.Contains("BR-7", applicant.LastRemarks);
            using (var scope = _host.Scope())
            {
                var closed = await _host.Get<WorkflowDbContext>(scope).utblWfTasks.AsNoTracking().FirstAsync(t => t.Id == officerTask.Id);
                Assert.Equal(WfTaskStatus.Completed, closed.Status);
            }

            // Again while the applicant has it: nothing changes
            Assert.True((await ReturnForPaymentAsync()).Success);
            Assert.Equal(WfTaskType.Applicant, (await _host.SingleOpenTaskAsync(SubjectId)).TaskType);

            Assert.True((await ActAsync(Applicant, ActionKinds.Resubmit)).Success);
            Assert.Equal("lvl1", (await _host.SingleOpenTaskAsync(SubjectId)).NodeId);
        }

        [Fact]
        public async Task A_receipt_rejected_while_the_fee_is_awaited_after_approval_changes_nothing()
        {
            await StartAsync();
            Assert.True((await ActAsync(Inspector1, "fwd")).Success);
            Assert.True((await ActAsync(Swo, "fwd")).Success);
            Assert.True((await ActAsync(Hq1, "approve")).Success);
            Assert.Equal(WfStatus.ApprovedPaymentPending, (await _host.InstanceAsync(SubjectId)).Status);

            Assert.True((await ReturnForPaymentAsync()).Success);
            Assert.Equal(WfStatus.ApprovedPaymentPending, (await _host.InstanceAsync(SubjectId)).Status);
            Assert.Equal("pay", (await _host.SingleOpenTaskAsync(SubjectId)).NodeId);
        }

        [Fact]
        public void The_validator_checks_the_fee_settings()
        {
            var bad = ThreeLevelLicence
                .Replace("{ \"key\": \"toApp\", \"kind\": \"applicant\", \"label\": \"Return to Applicant\", \"remarks\": true, \"pickFields\": true },",
                    "{ \"key\": \"toApp\", \"kind\": \"applicant\", \"label\": \"Return to Applicant\", \"remarks\": true, \"pickFields\": true, \"applicantMayChange\": \"payment\" },")
                .Replace("{ \"key\": \"fwd\",   \"kind\": \"wired\",     \"label\": \"Verify & Forward\" },",
                    "{ \"key\": \"fwd\",   \"kind\": \"wired\",     \"label\": \"Verify & Forward\", \"applicantMayChange\": \"payment\", \"receiptOutcome\": \"maybe\" },");

            using var scope = _host.Scope();
            var issues = _host.Get<IWorkflowDefinitionService>(scope).Validate(bad).Issues
                .Where(i => i.Severity == ValidationSeverity.Error).Select(i => i.Message).ToList();

            Assert.Contains(issues, m => m.Contains("cannot also tick fields"));
            Assert.Contains(issues, m => m.Contains("only a return to the applicant or a hold can be for the payment only"));
            Assert.Contains(issues, m => m.Contains("accept, reject or leave"));
        }
    }
}
