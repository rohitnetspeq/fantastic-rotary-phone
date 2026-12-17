using Microsoft.Extensions.DependencyInjection;
using ATOGRegistration.Payment.Interfaces;
using ATOGRegistration.Payment.Models.Dtos;
using ATOGRegistration.Workflow.Interfaces.Adapters;
using ATOGRegistration.Workflow.Models.Constants;

namespace ATOGRegistration.Infrastructure.Services.Payment
{
    /// <summary>
    /// Buttons that require settled fees (ActionDefinition.RequirePaidFees, e.g. approve) are refused while a fee of the
    /// application is not settled: a bank receipt awaiting verification, a receipt not accepted with the fee still
    /// unpaid, or an online payment still awaiting the bank's confirmation.
    /// </summary>
    public class PaymentFeeGuard : IWorkflowActionGuard
    {
        private readonly IServiceProvider _services;

        public PaymentFeeGuard(IServiceProvider services)
        {
            _services = services;
        }

        public async Task<string?> CheckAsync(WorkflowActionGuardContext context, CancellationToken cancellationToken = default)
        {
            // A return for the payment only: the receipt is rejected with "Verify BR" first (buttons do not reject it),
            // so the applicant can upload another
            var paymentReturn = context.Action.ApplicantMayChange == ApplicantChangeScopes.Payment && context.Action.ReceiptOutcome == null;
            if (!context.Action.RequirePaidFees && !context.Action.RequireFeeAssessment && !paymentReturn)
                return null;

            // Resolved here: the payment service's adapters depend on the workflow (a constructor cycle hangs startup)
            var payments = _services.GetRequiredService<IPaymentService>();

            if (paymentReturn)
            {
                var now = await payments.GetPaymentStatesAsync(new[] { context.SubjectId }, cancellationToken);
                if (now.TryGetValue(context.SubjectId, out var waiting) && waiting.State == SubjectPaymentStates.AwaitingVerification)
                    return $"Bank receipt {waiting.ReceiptNumber} is awaiting verification: reject it with \"Verify BR\" first, then '{context.Action.Label}'.";
                if (!context.Action.RequirePaidFees && !context.Action.RequireFeeAssessment)
                    return null;
            }

            // The step's fee must be assessed here first (e.g. forward after the inspection)
            if (context.Action.RequireFeeAssessment && context.FeeAssessment is { } assessing && !string.IsNullOrWhiteSpace(assessing.Purpose)
                && !await payments.IsAssessedAsync(context.SubjectId, assessing.Purpose, context.NodeName, cancellationToken))
                return $"'{context.Action.Label}' needs the fee assessed first: save the {(string.IsNullOrWhiteSpace(assessing.Label) ? "fee assessment" : assessing.Label.Trim())} of this step.";
            if (!context.Action.RequirePaidFees)
                return null;

            var states = await payments.GetPaymentStatesAsync(new[] { context.SubjectId }, cancellationToken);
            if (!states.TryGetValue(context.SubjectId, out var state))
                return null;

            var receipt = string.IsNullOrEmpty(state.ReceiptNumber) ? "the bank receipt" : $"bank receipt {state.ReceiptNumber}";
            return state.State switch
            {
                SubjectPaymentStates.AwaitingVerification =>
                    $"'{context.Action.Label}' needs the fees settled: {receipt} is awaiting verification. Accept or return it first.",
                SubjectPaymentStates.ReceiptRejected =>
                    $"'{context.Action.Label}' needs the fees settled: {receipt} was not accepted and the fee is unpaid.",
                SubjectPaymentStates.AwaitingConfirmation =>
                    $"'{context.Action.Label}' needs the fees settled: a payment is awaiting confirmation from the bank.",
                _ => null
            };
        }
    }
}
