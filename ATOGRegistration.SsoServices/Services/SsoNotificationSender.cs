using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ATOGRegistration.SsoServices.Data;
using ATOGRegistration.SsoServices.Models;

namespace ATOGRegistration.SsoServices.Services
{
    /// <summary>
    /// Posts queued notifications to the sign-on server: a batch every SsoServices:Notifications:IntervalSeconds. A
    /// failed post is tried again with back-off (1, 5, 15, 60, 240 minutes, then every 12 hours) until MaxAttempts; a
    /// notification the server refuses for good (400, 422 e.g. CITIZEN_NOT_FOUND) is marked dead at once.
    /// </summary>
    public class SsoNotificationSender : BackgroundService
    {
        private static readonly int[] BackoffMinutes = { 1, 5, 15, 60, 240, 720 };

        private readonly IServiceScopeFactory _scopes;
        private readonly SsoServicesOptions _options;
        private readonly ILogger<SsoNotificationSender> _logger;

        public SsoNotificationSender(IServiceScopeFactory scopes, IOptions<SsoServicesOptions> options, ILogger<SsoNotificationSender> logger)
        {
            _scopes = scopes;
            _options = options.Value;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            if (!_options.Notifications.Enabled || !_options.IsConfigured)
                return;

            var interval = TimeSpan.FromSeconds(Math.Max(5, _options.Notifications.IntervalSeconds));
            var lastCleanup = DateTime.MinValue;
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    using var scope = _scopes.CreateScope();
                    var sent = await SendBatchAsync(scope.ServiceProvider, stoppingToken);
                    if (lastCleanup < DateTime.UtcNow.AddHours(-6))
                    {
                        await CleanUpAsync(scope.ServiceProvider, stoppingToken);
                        lastCleanup = DateTime.UtcNow;
                    }
                    // A full batch: there may be more waiting
                    if (sent >= Math.Max(1, _options.Notifications.BatchSize))
                        continue;
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "SSO notification sender failed");
                }

                try
                {
                    await Task.Delay(interval, stoppingToken);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }
        }

        /// <summary>Sends the due notifications once; returns how many were taken. Public for tests and manual runs.</summary>
        public async Task<int> SendBatchAsync(IServiceProvider services, CancellationToken cancellationToken)
        {
            var db = services.GetRequiredService<SsoServicesDbContext>();
            var api = services.GetRequiredService<SsoServiceApiClient>();
            var now = DateTime.UtcNow;

            var ids = await db.utblSsoNotifications.AsNoTracking()
                .Where(n => n.State == SsoSendState.Pending && n.NextAttemptOn <= now && (n.LockedUntil == null || n.LockedUntil < now))
                .OrderBy(n => n.NextAttemptOn).ThenBy(n => n.Id)
                .Select(n => n.Id)
                .Take(Math.Max(1, _options.Notifications.BatchSize))
                .ToListAsync(cancellationToken);

            var taken = 0;
            foreach (var id in ids)
            {
                // Take the row (another API instance may be sending too)
                var lockedUntil = DateTime.UtcNow.AddMinutes(2);
                var claimed = await db.utblSsoNotifications
                    .Where(n => n.Id == id && n.State == SsoSendState.Pending && (n.LockedUntil == null || n.LockedUntil < DateTime.UtcNow))
                    .ExecuteUpdateAsync(s => s.SetProperty(n => n.LockedUntil, lockedUntil), cancellationToken);
                if (claimed == 0)
                    continue;

                taken++;
                var row = await db.utblSsoNotifications.FirstAsync(n => n.Id == id, cancellationToken);
                var result = await api.SendNotificationAsync(row, cancellationToken);
                Apply(row, result, Math.Max(1, _options.Notifications.MaxAttempts));
                if (row.State == SsoSendState.Dead)
                    _logger.LogWarning("SSO notification {Id} to {CitizenId} given up: {Status} {Code} {Message}",
                        row.Id, row.CitizenId, result.StatusCode, result.ErrorCode, result.ErrorMessage);
                await db.SaveChangesAsync(cancellationToken);
                db.ChangeTracker.Clear();
            }
            return taken;
        }

        internal static void Apply(utblSsoNotification row, SsoCallResult result, int maxAttempts)
        {
            row.Attempts++;
            row.LockedUntil = null;
            row.ResponseCode = result.StatusCode == 0 ? null : result.StatusCode;

            if (result.Success)
            {
                row.State = SsoSendState.Sent;
                row.SentOn = DateTime.UtcNow;
                row.SsoNotificationId = result.Id;
                row.LastError = result.Outcome == "duplicate" ? "duplicate (already received)" : null;
                return;
            }

            row.LastError = Cut($"{result.ErrorCode}: {result.ErrorMessage}".Trim(' ', ':'), 2000);
            if (!result.Retry || row.Attempts >= maxAttempts)
            {
                row.State = SsoSendState.Dead;
                return;
            }
            row.NextAttemptOn = DateTime.UtcNow.AddMinutes(BackoffMinutes[Math.Min(row.Attempts, BackoffMinutes.Length) - 1]);
        }

        private async Task CleanUpAsync(IServiceProvider services, CancellationToken cancellationToken)
        {
            if (_options.Notifications.KeepDays <= 0)
                return;
            var before = DateTime.UtcNow.AddDays(-_options.Notifications.KeepDays);
            await services.GetRequiredService<SsoServicesDbContext>().utblSsoNotifications
                .Where(n => n.State != SsoSendState.Pending && n.CreatedOn < before)
                .ExecuteDeleteAsync(cancellationToken);
        }

        private static string? Cut(string? value, int length) =>
            string.IsNullOrEmpty(value) ? null : value.Length <= length ? value : value[..length];
    }
}
