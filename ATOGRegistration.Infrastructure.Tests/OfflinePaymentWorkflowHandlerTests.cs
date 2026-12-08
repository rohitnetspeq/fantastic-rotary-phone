using Microsoft.Extensions.Logging.Abstractions;
using ATOGRegistration.Infrastructure.Services.Workflow;
using ATOGRegistration.Payment.Interfaces;
using ATOGRegistration.Payment.Models.Dtos;
using ATOGRegistration.Payment.Models.Enums;
using ATOGRegistration.Workflow.Models.Constants;
using ATOGRegistration.Workflow.Models.Dtos.Notifications;
using System.Text.Json;
using Xunit;

namespace ATOGRegistration.Infrastructure.Tests
{
    /// <summary>A step that verifies offline payments accepts or rejects the waiting bank receipts by its button.</summary>
    public class OfflinePaymentWorkflowHandlerTests
    {
        private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

        private sealed class FakePayments : IPaymentService
        {
            public List<TransactionDto> Transactions { get; } = new();
            public List<(VerifyOfflinePaymentRequest Request, string Verifier)> Verified { get; } = new();

            public Task<IReadOnlyList<TransactionDto>> GetForSubjectAsync(string subjectId, CancellationToken cancellationToken = default) =>
                Task.FromResult<IReadOnlyList<TransactionDto>>(Transactions.Where(t => t.SubjectId == subjectId).ToList());

            public Task<PaymentResult<TransactionDto>> RecordExternalAsync(RecordExternalPaymentRequest request, string actorId, CancellationToken cancellationToken = default) => throw new NotImplementedException();
            public Task<PaymentResult<TransactionDto>> VerifyOfflineAsync(VerifyOfflinePaymentRequest request, string verifierId, CancellationToken cancellationToken = default)
            {
                Verified.Add((request, verifierId));
                var t = Transactions.Single(x => x.Id == request.TransactionId);
                t.Status = request.Approve ? PayStatus.Success : PayStatus.Rejected;
                return Task.FromResult(PaymentResult<TransactionDto>.Ok(t));
            }

            public Task<PaymentResult<FeeQuoteDto>> GetQuoteAsync(string subjectId, string purpose, string userId, string? serviceCode = null, string? stageKey = null, CancellationToken cancellationToken = default) => throw new NotImplementedException();
            public Task<CollectPointDto?> GetCollectPointAsync(string serviceCode, string stageKey, CancellationToken cancellationToken = default) => throw new NotImplementedException();
            public Task<PaymentResult<CheckoutDto>> InitiateAsync(InitiatePaymentRequest request, string userId, CancellationToken cancellationToken = default) => throw new NotImplementedException();
            public Task<PaymentResult<TransactionDto>> HandleReturnAsync(Guid transactionId, GatewayMessage message, CancellationToken cancellationToken = default) => throw new NotImplementedException();
            public Task<PaymentResult> HandleWebhookAsync(PayGateway gateway, string serviceCode, GatewayMessage message, CancellationToken cancellationToken = default) => throw new NotImplementedException();
            public Task<PaymentResult<TransactionDto>> RefreshStatusAsync(Guid transactionId, CancellationToken cancellationToken = default) => throw new NotImplementedException();
            public Task<PaymentResult<TransactionDto>> GetTransactionAsync(Guid transactionId, string userId, bool isAdmin, CancellationToken cancellationToken = default) => throw new NotImplementedException();
            public Task<PaymentResult<TransactionDto>> SubmitOfflineAsync(SubmitOfflinePaymentRequest request, string userId, CancellationToken cancellationToken = default) => throw new NotImplementedException();
            public Task<PaymentResult<ChallanDto>> GenerateChallanAsync(GenerateChallanRequest request, string userId, CancellationToken cancellationToken = default) => throw new NotImplementedException();
            public Task<PaymentResult<ChallanDto>> GetChallanAsync(Guid challanId, string userId, bool isAdmin, CancellationToken cancellationToken = default) => throw new NotImplementedException();
            public Task<IReadOnlySet<string>> GetPayablePurposesAsync(string serviceCode, CancellationToken cancellationToken = default) => throw new NotImplementedException();
            public Task<PaymentResult<FeeAssessmentDto>> GetAssessmentAsync(string subjectId, string purpose, string userId, string? serviceCode = null, CancellationToken cancellationToken = default) => throw new NotImplementedException();
            public Task<PaymentResult<FeeAssessmentDto>> SaveAssessmentAsync(SaveFeeAssessmentRequest request, string userId, CancellationToken cancellationToken = default) => throw new NotImplementedException();
            public Task<IReadOnlyList<string>> GetAssessedPurposesAsync(string subjectId, CancellationToken cancellationToken = default) => throw new NotImplementedException();
            public Task<bool> IsAssessedAsync(string subjectId, string purpose, string? stepName = null, CancellationToken cancellationToken = default) => throw new NotImplementedException();
            public Task<IReadOnlyList<TransactionDto>> GetAwaitingVerificationAsync(int take = 500, CancellationToken cancellationToken = default) => throw new NotImplementedException();
            public Task<PaymentResult<FeeQuoteDto>> WaiveAsync(WaiveFeeRequest request, string userId, CancellationToken cancellationToken = default) => throw new NotImplementedException();
            public Task<IReadOnlyList<FeeWaiverDto>> GetWaiversAsync(string subjectId, CancellationToken cancellationToken = default) => throw new NotImplementedException();
            public Task<PaymentProofDto?> FindProofAsync(string reference, CancellationToken cancellationToken = default) => throw new NotImplementedException();
            public Task<IReadOnlyDictionary<string, SubjectPaymentStateDto>> GetPaymentStatesAsync(IReadOnlyCollection<string> subjectIds, CancellationToken cancellationToken = default) => throw new NotImplementedException();
        }

        private static (FakePayments Payments, OfflinePaymentWorkflowHandler Handler) Create()
        {
            var payments = new FakePayments();
            payments.Transactions.Add(new TransactionDto { Id = Guid.NewGuid(), SubjectId = "app-1", Purpose = "licence-fee", IsOffline = true, Status = PayStatus.AwaitingVerification, BankReference = "BR-1" });
            payments.Transactions.Add(new TransactionDto { Id = Guid.NewGuid(), SubjectId = "app-1", Purpose = "other-fee", IsOffline = true, Status = PayStatus.AwaitingVerification, BankReference = "BR-2" });
            return (payments, new OfflinePaymentWorkflowHandler(payments, NullLogger<OfflinePaymentWorkflowHandler>.Instance));
        }

        private static WorkflowOutboxEvent Event(string kind, bool rejects = false, bool verifies = true, string? remarks = null, string? outcome = null) => new()
        {
            EventType = OutboxEvents.ActionTaken,
            PayloadJson = JsonSerializer.Serialize(new ActionTakenPayload
            {
                SubjectId = "app-1", NodeName = "Block verification", ActionKey = "k", ActionLabel = "Button", ActionKind = kind, Rejects = rejects,
                VerifiesOfflinePayments = verifies, OfflinePaymentPurpose = "licence-fee", ActorId = "officer1", Remarks = remarks,
                ReceiptOutcome = outcome
            }, Json)
        };

        [Fact]
        public async Task Approving_accepts_the_receipt_of_the_steps_fee()
        {
            var (payments, handler) = Create();
            await handler.HandleAsync(Event(ActionKinds.Wired));

            var verified = Assert.Single(payments.Verified);
            Assert.False(verified.Request.NotifyPayer); // the workflow tells the applicant
            Assert.Equal((true, "officer1", "BR-1"), (verified.Request.Approve, verified.Verifier, payments.Transactions.Single(t => t.Id == verified.Request.TransactionId).BankReference));

            // Delivered again: nothing left waiting for that fee
            await handler.HandleAsync(Event(ActionKinds.Wired));
            Assert.Single(payments.Verified);
        }

        [Theory]
        [InlineData(ActionKinds.Applicant, false)]
        [InlineData(ActionKinds.Hold, false)]
        [InlineData(ActionKinds.Wired, true)]
        public async Task Returning_holding_or_rejecting_rejects_it_with_the_remarks(string kind, bool rejects)
        {
            var (payments, handler) = Create();
            await handler.HandleAsync(Event(kind, rejects, remarks: "Receipt is not readable"));

            var verified = Assert.Single(payments.Verified);
            Assert.Equal((false, "Receipt is not readable"), (verified.Request.Approve, verified.Request.Remarks));
        }

        [Theory]
        [InlineData(ActionKinds.ChooseStep, true)]
        [InlineData(ActionKinds.Consult, true)]
        [InlineData(ActionKinds.Wired, false)]
        public async Task Other_buttons_and_other_steps_leave_it_waiting(string kind, bool verifies)
        {
            var (payments, handler) = Create();
            await handler.HandleAsync(Event(kind, verifies: verifies));
            Assert.Empty(payments.Verified);
        }

        [Fact]
        public async Task A_return_for_a_document_can_leave_a_good_receipt_waiting()
        {
            var (payments, handler) = Create();
            await handler.HandleAsync(Event(ActionKinds.Applicant, remarks: "Upload a clearer age proof", outcome: ReceiptOutcomes.Leave));
            Assert.Empty(payments.Verified);
        }

        [Theory]
        [InlineData(ActionKinds.ChooseStep, ReceiptOutcomes.Accept, true)]
        [InlineData(ActionKinds.Wired, ReceiptOutcomes.Reject, false)]
        [InlineData(ActionKinds.Hold, ReceiptOutcomes.Reject, false)]
        public async Task The_button_can_say_what_happens_to_the_receipt(string kind, string outcome, bool accepted)
        {
            var (payments, handler) = Create();
            await handler.HandleAsync(Event(kind, remarks: "Checked", outcome: outcome));
            Assert.Equal(accepted, Assert.Single(payments.Verified).Request.Approve);
        }
    }
}
