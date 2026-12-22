using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ATOGRegistration.Payment.Data;
using ATOGRegistration.Payment.Interfaces;
using ATOGRegistration.Payment.Services;
using ATOGRegistration.Payment.Services.Gateways;

namespace ATOGRegistration.Payment
{
    public static class DependencyInjection
    {
        /// <summary>
        /// Registers the payment module (Easebuzz, Razorpay, BillDesk, State Bank of Sikkim, and any gateway with an HTTP API configured on its account). The host must also register its
        /// IPaymentSubjectProvider and, to react to successful payments, one or more IPaymentSucceededHandler.
        /// Needs ASP.NET Core Data Protection with a persisted key ring (merchant secrets are encrypted with it).
        /// Connection string: "Payment" if present, otherwise "DefaultConnection" (same database as the host).
        /// Settings: section "Payment" (<see cref="PaymentOptions"/>).
        /// </summary>
        public static IServiceCollection AddPayments(this IServiceCollection services, IConfiguration configuration)
        {
            var connectionString = configuration.GetConnectionString("Payment")
                ?? configuration.GetConnectionString("DefaultConnection")
                ?? throw new InvalidOperationException("Neither Payment nor DefaultConnection connection string was found.");

            services.Configure<PaymentOptions>(configuration.GetSection(PaymentOptions.Section));
            return services.AddPayments(options => options.UseSqlServer(connectionString));
        }

        /// <summary>Registers the payment module with a custom database configuration (e.g. tests).</summary>
        public static IServiceCollection AddPayments(this IServiceCollection services, Action<DbContextOptionsBuilder> configureDatabase)
        {
            services.AddDbContext<PaymentDbContext>(configureDatabase);
            services.AddOptions<PaymentOptions>();
            services.AddDataProtection();
            services.AddHttpClient(GatewayHelpers.HttpClientName, client => client.Timeout = TimeSpan.FromSeconds(30));

            services.AddSingleton<GatewayUrls>();
            services.AddScoped<IPaymentGateway, EasebuzzGateway>();
            services.AddScoped<IPaymentGateway, RazorpayGateway>();
            services.AddScoped<IPaymentGateway, BillDeskGateway>();
            services.AddScoped<IPaymentGateway, SbsGateway>();
            services.AddScoped<IPaymentGateway, ConfiguredGateway>();

            services.AddSingleton<MerchantSecrets>();
            services.AddScoped<PaymentService>();
            services.AddScoped<IPaymentService>(sp => sp.GetRequiredService<PaymentService>());
            services.AddScoped<IPaymentAdminService, PaymentAdminService>();
            return services;
        }

        /// <summary>Checks unfinished transactions with the gateways in the background. Register in one host process only.</summary>
        public static IServiceCollection AddPaymentReconciliationWorker(this IServiceCollection services)
        {
            services.AddHostedService<PaymentReconciliationWorker>();
            return services;
        }
    }
}
