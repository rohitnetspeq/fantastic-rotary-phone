using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Platform.Application.Interfaces;
using Platform.Infrastructure.Services.Licensing;
using Platform.Licensing;
using Platform.Licensing.Interfaces.Adapters;
using Platform.Payment.Interfaces.Adapters;
using Platform.Workflow;

namespace Platform.Infrastructure.Extensions;

public static class LicensingExtensions
{
    /// <summary>
    /// Registers the Platform.Licensing module (licence / certificate rules per service, issued licences, renewal),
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
