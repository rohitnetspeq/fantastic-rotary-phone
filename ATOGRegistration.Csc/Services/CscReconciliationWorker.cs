using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ATOGRegistration.Csc.Data;
using ATOGRegistration.Csc.Interfaces;
using ATOGRegistration.Csc.Models;

namespace ATOGRegistration.Csc.Services
{
    /// <summary>
    /// Asks CSC Bridge about wallet payments still pending (Csc:Worker): a payment the wallet confirms becomes paid even
    /// when its callback never reached us. Does nothing while the fee is off or Bridge is not set.
    /// </summary>
    public class CscReconciliationWorker : BackgroundService
    {
        private readonly IServiceScopeFactory _scopes;
        private readonly CscOptions _options;
        private readonly ILogger<CscReconciliationWorker> _logger;

        public CscReconciliationWorker(IServiceScopeFactory scopes, IOptions<CscOptions> options, ILogger<CscReconciliationWorker> logger)
        {
            _scopes = scopes;
            _options = options.Value;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            if (!_options.Enabled || !_options.IsConfigured || !_options.Worker.Enabled || string.IsNullOrWhiteSpace(_options.BridgeApiUrl))
                return;

            var interval = TimeSpan.FromMinutes(Math.Max(1, _options.Worker.IntervalMinutes));
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    await Task.Delay(interval, stoppingToken);
                    using var scope = _scopes.CreateScope();
                    await CheckAsync(scope.ServiceProvider, stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "CSC payment check failed");
                }
            }
        }

        /// <summary>Checks the due pending payments once; returns how many became paid.</summary>
        public async Task<int> CheckAsync(IServiceProvider services, CancellationToken cancellationToken)
        {
            var db = services.GetRequiredService<CscDbContext>();
            var wallet = services.GetRequiredService<ICscWalletService>();
            var worker = _options.Worker;
            var youngest = DateTime.UtcNow.AddMinutes(-Math.Max(0, worker.MinAgeMinutes));
            var oldest = DateTime.UtcNow.AddHours(-Math.Max(1, worker.MaxAgeHours));

            var due = await db.utblCscPayments.AsNoTracking()
                .Where(p => p.Status == CscPaymentStatus.Pending && p.CreatedOn <= youngest && p.CreatedOn >= oldest && p.CheckCount < worker.MaxChecks)
                .OrderBy(p => p.LastCheckedOn ?? p.CreatedOn)
                .Select(p => p.Id)
                .Take(50)
                .ToListAsync(cancellationToken);

            var paid = 0;
            foreach (var id in due)
            {
                if ((await wallet.RefreshAsync(id, cancellationToken))?.Status == CscPaymentStatus.Paid)
                    paid++;
            }
            if (paid > 0)
                _logger.LogInformation("CSC Bridge confirmed {Count} pending wallet payment(s)", paid);
            return paid;
        }
    }
}
