using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ATOGRegistration.Application.Interfaces;
using ATOGRegistration.Csc;
using ATOGRegistration.Infrastructure.Data;
using ATOGRegistration.Infrastructure.Services.Csc;
using ATOGRegistration.Infrastructure.Services.Payment;
using ATOGRegistration.Payment;
using ATOGRegistration.Payment.Interfaces.Adapters;

namespace ATOGRegistration.Infrastructure.Extensions;

public static class PaymentExtensions
{
    /// <summary>
    /// Registers the ATOGRegistration.Payment module (Easebuzz, Razorpay, BillDesk) with the SDMIS adapters: fees per workflow
    /// service, payers from Identity, a successful payment completing the workflow's Wait for Event step, and fee
    /// stages (pay before submitting; "Pay &amp; submit" submits the saved details once paid).
    /// Merchant secrets are encrypted with Data Protection keys kept where "Payment:KeysStore" says: "Database" (default,
    /// utblDataProtectionKeys, so every API instance, server and developer machine on the database reads them) or
    /// "FileSystem" ("Payment:KeysPath", default App_Data/keys; every instance must then share that folder).
    /// </summary>
    public static IServiceCollection AddPaymentModule(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddPayments(configuration);

        var dataProtection = services.AddDataProtection()
            .SetApplicationName("SDMIS"); // part of the key: changing it makes stored gateway secrets unreadable
        if (DataProtectionKeyImport.UsesFileSystem(configuration))
            dataProtection.PersistKeysToFileSystem(new DirectoryInfo(DataProtectionKeyImport.KeysPath(configuration)));
        else
            dataProtection.PersistKeysToDbContext<ApplicationDbContext>();

        services.AddScoped<IPaymentSubjectProvider, ApplicationPaymentSubjectProvider>();
        services.AddScoped<IPaymentSucceededHandler, PaymentWorkflowHandler>();
        services.AddScoped<IPaymentSucceededHandler, PaymentAutoSubmitHandler>();
        services.AddScoped<IOfflineReceiptRejectedHandler, OfflineReceiptRejectedNotifier>();
        services.AddScoped<IPaymentGateService, PaymentGateService>();
        services.AddScoped<IBankReceiptDeskService, BankReceiptDeskService>();
        services.AddScoped<IFeeAssessmentDeskService, FeeAssessmentDeskService>();

        // VLE service fee from the CSC wallet before a VLE submits (section "Csc"; off by default)
        services.AddCsc(configuration);
        services.AddCscSubjectSource<ApplicationCscSubjectSource>();
        services.AddScoped<VleFeeGate>();
        services.AddScoped<IVleFeeGate>(sp => sp.GetRequiredService<VleFeeGate>());
        services.AddScoped<VleFeeDesk>();
        return services;
    }
}
