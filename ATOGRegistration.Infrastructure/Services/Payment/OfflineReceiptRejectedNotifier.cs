using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ATOGRegistration.Payment.Interfaces.Adapters;
using ATOGRegistration.Payment.Models.Dtos;
using ATOGRegistration.Workflow.Interfaces;
using ATOGRegistration.Workflow.Interfaces.Adapters;
using ATOGRegistration.Workflow.Models.Dtos;
using ATOGRegistration.Workflow.Models.Dtos.Runtime;
using ATOGRegistration.Workflow.Models.Dtos.Adapters;
using ATOGRegistration.Workflow.Models.Dtos.Notifications;
using ATOGRegistration.Workflow.Services.Directory;

namespace ATOGRegistration.Infrastructure.Services.Payment
{
    /// <summary>
    /// An officer did not accept a bank receipt (payment register, Bank Receipts desk): the applicant is told why and
    /// that a valid receipt is to be uploaded against the same challan, through the workflow notifications (e-mail when
    /// Workflow:Notifications:EmailEnabled, otherwise logged). A rejection at a workflow step is told by the workflow.
    /// While an officer step has the application, it also goes back to the applicant for the payment only
    /// (IWorkflowEngine.ReturnForPaymentAsync), so it does not move on with its fee unpaid.
    /// </summary>
    public class OfflineReceiptRejectedNotifier : IOfflineReceiptRejectedHandler
    {
        public const string EventType = "payment.receiptRejected";

        private readonly IWorkflowNotifier _notifier;
        private readonly WorkflowPeople _people;
        private readonly IServiceProvider _services;
        private readonly ILogger<OfflineReceiptRejectedNotifier> _logger;

        public OfflineReceiptRejectedNotifier(IWorkflowNotifier notifier, WorkflowPeople people, IServiceProvider services, ILogger<OfflineReceiptRejectedNotifier> logger)
        {
            _notifier = notifier;
            _people = people;
            _services = services;
            _logger = logger;
        }

        public async Task OnReceiptRejectedAsync(OfflineReceiptRejected rejection, CancellationToken cancellationToken = default)
        {
            await ReturnForPaymentAsync(rejection, cancellationToken);

            var payer = await _people.GetAsync(rejection.PayerUserId, cancellationToken);
            if (payer == null)
            {
                _logger.LogWarning("Rejected bank receipt {Receipt}: payer {User} not found", rejection.ReceiptNumber, rejection.PayerUserId);
                return;
            }
            await _notifier.SendAsync(Build(rejection, payer), cancellationToken);
        }

        /// <summary>
        /// The engine is resolved here: it is not needed by every payment, and payment adapters must not pull the
        /// workflow into the payment service's constructor chain.
        /// </summary>
        private async Task ReturnForPaymentAsync(OfflineReceiptRejected rejection, CancellationToken cancellationToken)
        {
            var engine = _services.GetService<IWorkflowEngine>();
            if (engine == null)
                return;
            var returned = await engine.ReturnForPaymentAsync(new SubjectSignalRequest
            {
                SubjectId = rejection.SubjectId,
                Reference = rejection.ReceiptNumber,
                Remarks = $"Bank receipt {rejection.ReceiptNumber} was not accepted: {rejection.Remarks.TrimEnd('.')}. Upload a valid bank receipt."
            }, WorkflowActor.System, cancellationToken);
            // No workflow, or none running: the applicant is told and pays again from the application
            if (!returned.Success && returned.ErrorCode != WorkflowErrorCode.NotFound)
                _logger.LogWarning("Application {Subject} was not returned for its rejected bank receipt {Receipt}: {Message}",
                    rejection.SubjectNumber ?? rejection.SubjectId, rejection.ReceiptNumber, returned.Message);
        }

        public static WorkflowNotification Build(OfflineReceiptRejected rejection, WorkflowUser payer)
        {
            var number = string.IsNullOrEmpty(rejection.SubjectNumber) ? "your application" : $"application {rejection.SubjectNumber}";
            var challan = string.IsNullOrEmpty(rejection.ChallanNumber) ? string.Empty : $" for challan {rejection.ChallanNumber}";
            return new WorkflowNotification
            {
                EventType = EventType,
                SubjectId = rejection.SubjectId,
                SubjectNumber = rejection.SubjectNumber,
                Title = $"Bank receipt {rejection.ReceiptNumber} not accepted",
                Message = $"The bank receipt {rejection.ReceiptNumber}{challan} (₹{rejection.Amount:N2}) for {number} was not accepted: "
                    + $"{rejection.Remarks.TrimEnd('.')}. Upload a valid bank receipt: open My Applications and pay the fee again "
                    + "(the same challan is shown; do not pay twice at the bank).",
                ToApplicant = true,
                Recipients = new() { payer }
            };
        }
    }
}
