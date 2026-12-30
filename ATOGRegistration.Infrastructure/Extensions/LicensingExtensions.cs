using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ATOGRegistration.Application.Interfaces;
using ATOGRegistration.Infrastructure.Services.Licensing;
using ATOGRegistration.Licensing;
using ATOGRegistration.Licensing.Interfaces.Adapters;
using ATOGRegistration.Payment.Interfaces.Adapters;
using ATOGRegistration.Workflow;

namespace ATOGRegistration.Infrastructure.Extensions;

public static class LicensingExtensions
{
    /// <summary>
    /// Registers the ATOGRegistration.Licensing module (licence / certificate rules per service, issued licences, renewal),
    /// records licences from the workflow (LicenceWorkflowHandler), the Renew button's renewal applications and their
    /// form fields, and renewal reminders through the workflow notifications (AddLicenceReminderWorker in the API).
    /// </summary>
    public static IServiceCollection AddLicensingModule(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddLicensing(configuration);
        services.AddWorkflowEventHandler<LicenceWorkflowHandler>();
        services.AddScoped<ILicenceRenewalService, LicenceRenewalService>();
        services.AddScoped<IRenewalFormData, RenewalFormData>();
        services.AddScoped<ILicenceReminderSender, LicenceReminderSender>();
        services.AddScoped<IPaymentSucceededHandler, LicenceRenewalPaymentHandler>(); // payment-only renewals
        services.AddScoped<IPaymentSucceededHandler, LicenceFeePaidHandler>(); // "recorded when fee X is paid"
        services.AddScoped<LicenceSnapshotBuilder>();
        services.AddScoped<ILicenceSnapshotRefresher, LicenceSnapshotRefresher>();
        services.AddScoped<LicenceDocumentService>();
        services.AddScoped<LicenceDocumentIssuer>();
        return services;
    }
}
