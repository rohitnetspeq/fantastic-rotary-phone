using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ATOGRegistration.Licensing.Data;
using ATOGRegistration.Licensing.Interfaces;
using ATOGRegistration.Licensing.Interfaces.Adapters;
using ATOGRegistration.Licensing.Services;

namespace ATOGRegistration.Licensing
{
    public static class DependencyInjection
    {
        /// <summary>
        /// Registers the licensing module. Connection string: "Licensing" if present, otherwise "DefaultConnection"
        /// (same database as the host). To send renewal reminders, register an ILicenceReminderSender and add the
        /// reminder worker in one host process (<see cref="AddLicenceReminderWorker"/>).
        /// </summary>
        public static IServiceCollection AddLicensing(this IServiceCollection services, IConfiguration configuration)
        {
            var connectionString = configuration.GetConnectionString("Licensing")
                ?? configuration.GetConnectionString("DefaultConnection")
                ?? throw new InvalidOperationException("Neither Licensing nor DefaultConnection connection string was found.");
            return services.AddLicensing(options => options.UseSqlServer(connectionString));
        }

        /// <summary>Registers the licensing module with a custom database configuration (e.g. tests).</summary>
        public static IServiceCollection AddLicensing(this IServiceCollection services, Action<DbContextOptionsBuilder> configureDatabase)
        {
            services.AddDbContext<LicensingDbContext>(configureDatabase);
            services.AddScoped<ILicensingService, LicensingService>();
            services.AddScoped<IDocumentIssuingService, DocumentIssuingService>();
            return services;
        }

        /// <summary>Sends due renewal reminders once a day (needs an ILicenceReminderSender). Register in one host process only.</summary>
        public static IServiceCollection AddLicenceReminderWorker(this IServiceCollection services)
        {
            services.AddHostedService<LicenceReminderWorker>();
            return services;
        }
    }

    /// <summary>Once a day (and shortly after start): reminders due today, sent through the host's ILicenceReminderSender.</summary>
    internal sealed class LicenceReminderWorker : BackgroundService
    {
        private readonly IServiceScopeFactory _scopes;
        private readonly ILogger<LicenceReminderWorker> _logger;

        public LicenceReminderWorker(IServiceScopeFactory scopes, ILogger<LicenceReminderWorker> logger)
        {
            _scopes = scopes;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            await Task.Delay(TimeSpan.FromMinutes(2), stoppingToken);
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    await RunOnceAsync(stoppingToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    _logger.LogError(ex, "Licence reminders failed; trying again later");
                }
                await Task.Delay(TimeSpan.FromHours(6), stoppingToken);
            }
        }

        internal async Task<int> RunOnceAsync(CancellationToken cancellationToken)
        {
            using var scope = _scopes.CreateScope();
            var senders = scope.ServiceProvider.GetServices<ILicenceReminderSender>().ToList();
            if (senders.Count == 0)
                return 0;

            var licensing = scope.ServiceProvider.GetRequiredService<ILicensingService>();
            var sent = 0;
            foreach (var reminder in await licensing.GetDueRemindersAsync(LicensingService.Today(), cancellationToken))
            {
                try
                {
                    foreach (var sender in senders)
                        await sender.SendAsync(reminder, cancellationToken);
                    await licensing.MarkRemindedAsync(reminder.Licence.Id, reminder.DaysBefore, cancellationToken);
                    sent++;
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    _logger.LogWarning(ex, "Renewal reminder for licence {Number} was not sent", reminder.Licence.LicenceNumber);
                }
            }
            return sent;
        }
    }
}
