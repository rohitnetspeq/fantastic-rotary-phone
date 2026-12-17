using Microsoft.Extensions.Logging;
using ATOGRegistration.Payment.Interfaces;
using ATOGRegistration.Payment.Models.Dtos;
using ATOGRegistration.Payment.Models.Enums;
using ATOGRegistration.Workflow.Interfaces;
using ATOGRegistration.Workflow.Models.Constants;
using ATOGRegistration.Workflow.Models.Dtos.Notifications;
using System.Text.Json;

namespace ATOGRegistration.Infrastructure.Services.Workflow
{
    /// <summary>
    /// Steps marked "Verifies offline payments" (designer): the officer accepts or rejects a bank receipt with "Verify BR"
    /// (BankReceiptDeskService), never by forwarding or returning. Only a button set in the designer to accept or reject
    /// them (ActionDefinition.ReceiptOutcome) decides the receipts still waiting when it is taken; every other button
    /// leaves them waiting. Runs from the workflow.actionTaken event in the background worker (API); safe to run more
    /// than once.
    /// </summary>
    public class OfflinePaymentWorkflowHandler : IWorkflowEventHandler
    {
        private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

        private readonly IPaymentService _payments;
        private readonly ILogger<OfflinePaymentWorkflowHandler> _logger;

        public OfflinePaymentWorkflowHandler(IPaymentService payments, ILogger<OfflinePaymentWorkflowHandler> logger)
        {
            _payments = payments;
            _logger = logger;
        }

        public bool Handles(string eventType) => eventType == OutboxEvents.ActionTaken;

        public async Task HandleAsync(WorkflowOutboxEvent workflowEvent, CancellationToken cancellationToken = default)
        {
            var taken = JsonSerializer.Deserialize<ActionTakenPayload>(workflowEvent.PayloadJson, Json);
            if (taken is not { VerifiesOfflinePayments: true } || string.IsNullOrEmpty(taken.ActorId))
                return;

            var approve = Decide(taken);
            if (approve == null)
                return;

            var waiting = (await _payments.GetForSubjectAsync(taken.SubjectId, cancellationToken))
                .Where(p => p.IsOffline && p.Status == PayStatus.AwaitingVerification
                    && (taken.OfflinePaymentPurpose == null || string.Equals(p.Purpose, taken.OfflinePaymentPurpose, StringComparison.OrdinalIgnoreCase)))
                .ToList();
            foreach (var receipt in waiting)
            {
                var result = await _payments.VerifyOfflineAsync(new VerifyOfflinePaymentRequest
                {
                    TransactionId = receipt.Id,
                    Approve = approve.Value,
                    NotifyPayer = false, // the workflow returns the application to the applicant and tells them
                    Remarks = approve.Value
                        ? $"Accepted at {taken.NodeName ?? "the workflow"} ({taken.ActionLabel})."
                        : string.IsNullOrWhiteSpace(taken.Remarks) ? $"Not accepted at {taken.NodeName ?? "the workflow"}." : taken.Remarks
                }, taken.ActorId, cancellationToken);

                // Verified meanwhile (e.g. in the payment register): nothing left to do
                if (!result.Success && result.ErrorCode != PaymentErrorCode.InvalidState)
                    throw new InvalidOperationException($"Bank receipt {receipt.BankReference} of {taken.SubjectNumber ?? taken.SubjectId} was not verified: {result.Message}");

                _logger.LogInformation("Bank receipt {Receipt} of {Subject} {Outcome} by {Actor} ('{Action}')",
                    receipt.BankReference, taken.SubjectNumber ?? taken.SubjectId, approve.Value ? "accepted" : "rejected", taken.ActorName, taken.ActionLabel);
            }
        }

        /// <summary>true accept, false reject, null leave waiting.</summary>
        internal static bool? Decide(ActionTakenPayload taken) => taken.ReceiptOutcome switch
        {
            ReceiptOutcomes.Accept => true,
            ReceiptOutcomes.Reject => false,
            _ => null
        };
    }
}
