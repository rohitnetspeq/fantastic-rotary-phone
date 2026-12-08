using ATOGRegistration.Workflow.Interfaces;
using ATOGRegistration.Workflow.Models.Dtos.Runtime;
using ATOGRegistration.Workflow.Models.Enums;
using ATOGRegistration.Workflow.Tests.Infrastructure;
using static ATOGRegistration.Workflow.Tests.Infrastructure.TestWorkflows;

namespace ATOGRegistration.Workflow.Tests
{
    /// <summary>
    /// Who may verify a bank receipt now: the receipt verifiers of the Wait for Event step the application waits at for
    /// the fee (Bank Receipts desk), or the officer of a step that verifies offline payments (with its buttons).
    /// </summary>
    public class WorkflowReceiptAccessTests : IDisposable
    {
        private const string SubjectId = "app-1";

        // Payment after approval, its bank receipts checked by the district's SWO at the desk
        private static readonly string DeskWorkflow = ThreeLevelLicence.Replace(
            "\"params\": { \"eventKey\": \"payment\", \"label\": \"Licence fee\",",
            "\"params\": { \"eventKey\": \"payment\", \"label\": \"Licence fee\", \"receiptVerifierRoles\": [\"SWO\"],");

        // The first review step verifies receipts of the licence fee with its own buttons
        private static readonly string StepWorkflow = ThreeLevelLicence.Replace(
            "\"slaHours\": 72,",
            "\"slaHours\": 72, \"verifiesOfflinePayments\": true, \"offlinePaymentPurpose\": \"licence-fee\",");

        private readonly WorkflowTestHost _host = new();

        public WorkflowReceiptAccessTests()
        {
            AddStandardUsers(_host.Directory);
            _host.Subjects.Add(SubjectId, Applicant, blockId: 1);
        }

        public void Dispose() => _host.Dispose();

        private async Task StartAsync(string workflow)
        {
            var service = await _host.PublishServiceAsync(workflow);
            using var scope = _host.Scope();
            Assert.True((await _host.Get<IWorkflowEngine>(scope).StartAsync(service, SubjectId, WorkflowTestHost.Actor(Applicant))).Success);
        }

        private async Task<ActionOutcomeDto> ActAsync(string userId, string actionKey)
        {
            var task = await _host.SingleOpenTaskAsync(SubjectId);
            using var scope = _host.Scope();
            var result = await _host.Get<IWorkflowEngine>(scope).ExecuteActionAsync(new ExecuteActionRequest { TaskId = task.Id, ActionKey = actionKey }, WorkflowTestHost.Actor(userId));
            Assert.True(result.Success, result.Message);
            return result.Data!;
        }

        private async Task<OfflineReceiptAccessDto> AccessAsync(string userId, string purpose)
        {
            using var scope = _host.Scope();
            return await _host.Get<IWorkflowQueryService>(scope).GetOfflineReceiptAccessAsync(SubjectId, purpose, userId);
        }

        [Fact]
        public async Task The_receipt_verifiers_of_the_payment_step_verify_at_the_desk()
        {
            await StartAsync(DeskWorkflow);

            // Not yet at the payment step: nobody verifies at the desk
            Assert.Equal(OfflineReceiptAccessModes.None, (await AccessAsync(Swo, "payment")).Mode);

            await ActAsync(Inspector1, "fwd");
            await ActAsync(Swo, "fwd");
            var approved = await ActAsync(Hq1, "approve");
            Assert.Equal(WfStatus.ApprovedPaymentPending, approved.Status);

            var swo = await AccessAsync(Swo, "payment");
            Assert.Equal((OfflineReceiptAccessModes.Desk, "Payment Pending"), (swo.Mode, swo.StepName));
            Assert.Equal(OfflineReceiptAccessModes.None, (await AccessAsync(Inspector1, "payment")).Mode); // not a verifier
            Assert.Equal(OfflineReceiptAccessModes.None, (await AccessAsync(Swo, "other-fee")).Mode); // another fee

            // The accepted receipt is reported as the fee's event: the application moves on
            using (var scope = _host.Scope())
            {
                var paid = await _host.Get<IWorkflowEngine>(scope).SignalEventAsync(new EventSignalRequest { SubjectId = SubjectId, EventKey = "payment", Reference = "BR-1" },
                    WorkflowTestHost.Actor(Applicant));
                Assert.Equal("Generate Licence", paid.Data!.CurrentNodeName);
            }
            Assert.Equal(OfflineReceiptAccessModes.None, (await AccessAsync(Swo, "payment")).Mode);
        }

        [Fact]
        public async Task A_payment_step_without_receipt_verifiers_leaves_it_to_the_register()
        {
            await StartAsync(ThreeLevelLicence);
            await ActAsync(Inspector1, "fwd");
            await ActAsync(Swo, "fwd");
            await ActAsync(Hq1, "approve");

            Assert.Equal(OfflineReceiptAccessModes.None, (await AccessAsync(Swo, "payment")).Mode);
            Assert.Equal(OfflineReceiptAccessModes.None, (await AccessAsync(Hq1, "payment")).Mode);
        }

        [Fact]
        public async Task The_officer_of_a_verifying_step_verifies_with_its_buttons()
        {
            await StartAsync(StepWorkflow);

            var inspector = await AccessAsync(Inspector1, "licence-fee");
            Assert.Equal((OfflineReceiptAccessModes.Step, "Block Verification"), (inspector.Mode, inspector.StepName));
            Assert.Equal(OfflineReceiptAccessModes.None, (await AccessAsync(Inspector1, "payment")).Mode); // the step verifies the licence fee only
            Assert.Equal(OfflineReceiptAccessModes.None, (await AccessAsync(InspectorOtherBlock, "licence-fee")).Mode); // another block
            Assert.Equal(OfflineReceiptAccessModes.None, (await AccessAsync(Swo, "licence-fee")).Mode);
        }

        [Fact]
        public void A_jurisdiction_without_roles_is_refused()
        {
            var invalid = ThreeLevelLicence.Replace(
                "\"params\": { \"eventKey\": \"payment\", \"label\": \"Licence fee\",",
                "\"params\": { \"eventKey\": \"payment\", \"label\": \"Licence fee\", \"receiptVerifierLevel\": \"district\",");
            using var scope = _host.Scope();
            var result = _host.Get<IWorkflowDefinitionService>(scope).Validate(invalid);
            Assert.Contains(result.Issues, i => i.Message.Contains("verify bank receipts"));
            Assert.DoesNotContain(_host.Get<IWorkflowDefinitionService>(scope).Validate(DeskWorkflow).Issues, i => i.Message.Contains("verify bank receipts"));
        }
    }
}
