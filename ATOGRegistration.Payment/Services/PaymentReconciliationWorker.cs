using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ATOGRegistration.Payment.Data;
using ATOGRegistration.Payment.Models.Enums;
using ATOGRegistration.Payment.Services.Gateways;

namespace ATOGRegistration.Payment.Services
{
    /// <summary>
    /// Settles what the browser never reported: asks the gateway about unfinished transactions (payer closed the tab,
    /// bank confirmed late) and tells the host again about successful payments it has not accepted. A configured API
    /// gateway (often without webhooks) is asked on its account's own schedule (ApiGatewayDefinition.Polling).
    /// </summary>
    public class PaymentReconciliationWorker : BackgroundService
    {
        private readonly IServiceScopeFactory _scopes;
        private readonly PaymentWorkerOptions _options;
        private readonly ILogger<PaymentReconciliationWorker> _logger;

        public PaymentReconciliationWorker(IServiceScopeFactory scopes, IOptions<PaymentOptions> options, ILogger<PaymentReconciliationWorker> logger)
        {
            _scopes = scopes;
            _options = options.Value.Worker;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            if (!_options.Enabled)
                return;

            var interval = TimeSpan.FromSeconds(Math.Max(30, _options.IntervalSeconds));
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    await RunOnceAsync(stoppingToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    _logger.LogError(ex, "Payment reconciliation failed");
                }

                await Task.Delay(interval, stoppingToken);
            }
        }

        public async Task RunOnceAsync(CancellationToken cancellationToken)
        {
            using var scope = _scopes.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<PaymentDbContext>();
            var payments = scope.ServiceProvider.GetRequiredService<PaymentService>();

            var now = DateTime.UtcNow;
            var checkFrom = now.AddMinutes(-Math.Max(1, _options.CheckAfterMinutes));
            var stopAt = now.AddDays(-Math.Max(1, _options.StopCheckingAfterDays));

            // Back off: checked attempts wait longer each time (5 min × checks, up to 2 hours); a configured API on its own schedule
            var candidates = await db.utblPayTransactions
                .Include(t => t.Merchant)
                .Where(t => (t.Status == PayStatus.Pending && t.GatewayOrderId != null && t.CreatedOn >= stopAt
                        && (t.CreatedOn <= checkFrom || t.Gateway == PayGateway.Configured))
                    || (t.Status == PayStatus.Success && t.NotifiedOn == null))
                .OrderBy(t => t.LastCheckedOn ?? t.CreatedOn)
                .Take(Math.Max(1, _options.BatchSize) * 4)
                .ToListAsync(cancellationToken);

            var schedules = new Dictionary<int, ApiPolling>();
            var due = candidates
                .Where(t => t.Status == PayStatus.Success || IsDue(t, now, schedules))
                .Take(Math.Max(1, _options.BatchSize));

            foreach (var transaction in due)
            {
                try
                {
                    await payments.RefreshAsync(transaction, cancellationToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    _logger.LogWarning(ex, "Could not check payment {OrderId}", transaction.OrderId);
                }
            }
        }

        private static bool IsDue(Models.Entities.utblPayTransaction t, DateTime now, Dictionary<int, ApiPolling> schedules)
        {
            if (t.Gateway == PayGateway.Configured && t.Merchant != null)
            {
                if (!schedules.TryGetValue(t.Merchant.Id, out var polling))
                    schedules[t.Merchant.Id] = polling = ApiGatewayDefinition.Parse(t.Merchant.ApiConfigJson)?.Polling ?? new ApiPolling();
                return t.CreatedOn <= now.AddMinutes(-Math.Max(1, polling.AfterMinutes))
                    && (t.LastCheckedOn == null || t.LastCheckedOn <= now.AddMinutes(-Math.Max(1, polling.EveryMinutes)));
            }
            return t.LastCheckedOn == null || t.LastCheckedOn <= now.AddMinutes(-Math.Min(120, 5 * Math.Max(1, t.CheckCount)));
        }
    }
}
