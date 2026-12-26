using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using ATOGRegistration.Domain.Enums;
using ATOGRegistration.Infrastructure.Data;
using ATOGRegistration.Licensing.Interfaces;
using ATOGRegistration.Licensing.Models.Dtos;
using ATOGRegistration.Licensing.Models.Enums;
using ATOGRegistration.Payment.Interfaces.Adapters;
using ATOGRegistration.Payment.Models.Dtos;

namespace ATOGRegistration.Infrastructure.Services.Licensing
{
    /// <summary>
    /// Payment-only renewal (Admin → Licences → Rules → Renewal: only the renewal fee): once the renewal fee of a
    /// renewal application is paid (online, or a bank receipt accepted in the payment register), the licence is
    /// renewed and the application is marked approved; no form and no officer. Idempotent (issuing is), so the
    /// payment module may retry it.
    /// </summary>
    public class LicenceRenewalPaymentHandler : IPaymentSucceededHandler
    {
        private readonly ILicensingService _licensing;
        private readonly ApplicationDbContext _context;
        private readonly ILogger<LicenceRenewalPaymentHandler> _logger;

        public LicenceRenewalPaymentHandler(ILicensingService licensing, ApplicationDbContext context, ILogger<LicenceRenewalPaymentHandler> logger)
        {
            _licensing = licensing;
            _context = context;
            _logger = logger;
        }

        public async Task OnPaymentSucceededAsync(PaymentSucceeded payment, CancellationToken cancellationToken = default)
        {
            var renews = await _licensing.GetRenewedByAsync(payment.SubjectId, cancellationToken);
            if (renews == null)
                return;
            var settings = await _licensing.GetSettingsAsync(renews.ServiceCode, cancellationToken);
            if (!IsRenewalFee(settings, payment.Purpose))
                return;

            var application = await _context.utblFormBuilderApplications.FirstOrDefaultAsync(a => a.Id == payment.SubjectId, cancellationToken);
            var issued = await _licensing.IssueAsync(new IssueLicenceRequest
            {
                ServiceCode = renews.ServiceCode,
                SubjectId = payment.SubjectId,
                SubjectNumber = application?.ApplicationNumber,
                HolderUserId = renews.HolderUserId
            }, payment.PayerUserId, cancellationToken);
            if (!issued.Success)
                throw new InvalidOperationException($"The renewal fee of {renews.LicenceNumber} is paid but the licence was not renewed: {issued.Message}");

            if (application is { Status: ApplicationStatus.Draft or ApplicationStatus.PaymentPending })
            {
                application.Status = ApplicationStatus.Approved;
                application.LastModifiedOn = DateTime.UtcNow;
                application.LastModifiedById = payment.PayerUserId;
                await _context.SaveChangesAsync(cancellationToken);
            }

            _logger.LogInformation("Licence {Old} renewed as {New} on payment {OrderId}", renews.LicenceNumber, issued.Data!.LicenceNumber, payment.OrderId);
        }

        /// <summary>The service renews on payment only, and this is its renewal fee.</summary>
        public static bool IsRenewalFee(LicenceSettingsDto? settings, string purpose) =>
            settings is { IsActive: true, RenewalMode: LicenceRenewalMode.PaymentOnly }
            && string.Equals(settings.RenewalFeePurpose, purpose, StringComparison.OrdinalIgnoreCase);
    }
}
