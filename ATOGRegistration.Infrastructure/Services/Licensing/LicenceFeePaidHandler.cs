using Microsoft.Extensions.Logging;
using ATOGRegistration.Licensing.Interfaces;
using ATOGRegistration.Licensing.Models.Dtos;
using ATOGRegistration.Licensing.Models.Enums;
using ATOGRegistration.Payment.Interfaces.Adapters;
using ATOGRegistration.Payment.Models.Dtos;
using ATOGRegistration.Workflow.Interfaces;

namespace ATOGRegistration.Infrastructure.Services.Licensing
{
    /// <summary>
    /// Licences and documents recorded "when fee X is paid" (Admin → Licences): a successful payment of that fee
    /// (online, or a bank receipt accepted) records the licence and issues the documents due on it, for any service;
    /// documents "with the licence" follow. Idempotent, like every IssueAsync. Runs after PaymentWorkflowHandler (the
    /// workflow has moved on by then).
    /// </summary>
    public class LicenceFeePaidHandler : IPaymentSucceededHandler
    {
        private readonly ILicensingService _licensing;
        private readonly IWorkflowQueryService _workflow;
        private readonly LicenceSnapshotBuilder _snapshots;
        private readonly LicenceDocumentIssuer _documents;
        private readonly ILogger<LicenceFeePaidHandler> _logger;

        public LicenceFeePaidHandler(ILicensingService licensing, IWorkflowQueryService workflow, LicenceSnapshotBuilder snapshots,
            LicenceDocumentIssuer documents, ILogger<LicenceFeePaidHandler> logger)
        {
            _licensing = licensing;
            _workflow = workflow;
            _snapshots = snapshots;
            _documents = documents;
            _logger = logger;
        }

        public async Task OnPaymentSucceededAsync(PaymentSucceeded payment, CancellationToken cancellationToken = default)
        {
            // A renewal follows its licence's rules
            var renews = await _licensing.GetRenewedByAsync(payment.SubjectId, cancellationToken)
                ?? await _licensing.GetAmendedByAsync(payment.SubjectId, cancellationToken);
            var serviceCode = renews?.ServiceCode ?? payment.ServiceCode;
            var settings = await _licensing.GetSettingsAsync(serviceCode, cancellationToken);
            var instance = await _workflow.GetInstanceBySubjectAsync(payment.SubjectId, cancellationToken);
            var holder = instance.Data?.ApplicantUserId ?? payment.PayerUserId;
            var moments = new List<LicenceIssueOn> { LicenceIssueOn.FeePaid };

            string? snapshot = null;
            if (settings is { IsActive: true, IssueOn: LicenceIssueOn.FeePaid }
                && string.Equals(settings.IssueFeePurpose, payment.Purpose, StringComparison.OrdinalIgnoreCase))
            {
                snapshot = await _snapshots.BuildAsync(payment.SubjectId, cancellationToken);
                var issued = await _licensing.IssueAsync(new IssueLicenceRequest
                {
                    ServiceCode = settings.ServiceCode,
                    SubjectId = payment.SubjectId,
                    SubjectNumber = instance.Data?.SubjectNumber,
                    HolderUserId = holder,
                    EarlierNumber = await _snapshots.ExistingNumberAsync(payment.SubjectId, settings.ExistingNumberField, cancellationToken),
                    SnapshotJson = snapshot
                }, payment.PayerUserId, cancellationToken);
                if (!issued.Success)
                    throw new InvalidOperationException($"The {settings.Name} of {instance.Data?.SubjectNumber ?? payment.SubjectId} was not recorded: {issued.Message}");
                _logger.LogInformation("{Name} {Number} recorded for {Subject} on payment {OrderId}", issued.Data!.Name, issued.Data.LicenceNumber, payment.SubjectId, payment.OrderId);
                moments.Add(LicenceIssueOn.WithLicence);
            }

            await _documents.IssueAsync(serviceCode, payment.SubjectId, instance.Data?.SubjectNumber, holder, moments, payment.PayerUserId,
                feePurpose: payment.Purpose, snapshotJson: snapshot, cancellationToken: cancellationToken);
        }
    }
}
