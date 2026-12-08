using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ATOGRegistration.Workflow.Interfaces;
using ATOGRegistration.Workflow.Services.Directory;

namespace ATOGRegistration.Workflow.Services.Background
{
    /// <summary>
    /// Runs the outbox (notifications and other event handlers), the overdue-task monitor and, when a sign-on server
    /// is configured for the built-in directory, the user and role sync on a timer.
    /// Register it in one host process (e.g. the API) with AddWorkflowBackgroundWorker; several instances are safe.
    /// </summary>
    public class WorkflowBackgroundWorker : BackgroundService
    {
        private const int MaxBatchesPerTick = 20;

        private readonly IServiceScopeFactory _scopeFactory;
        private readonly WorkflowWorkerOptions _options;
        private readonly ILogger<WorkflowBackgroundWorker> _logger;

        public WorkflowBackgroundWorker(IServiceScopeFactory scopeFactory, IOptions<WorkflowWorkerOptions> options, ILogger<WorkflowBackgroundWorker> logger)
        {
            _scopeFactory = scopeFactory;
            _options = options.Value;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            if (!_options.Enabled)
            {
                _logger.LogInformation("Workflow background worker is disabled ({Section}:Enabled = false).", WorkflowWorkerOptions.SectionName);
                return;
            }

            var interval = TimeSpan.FromSeconds(Math.Max(1, _options.OutboxIntervalSeconds));
            var slaInterval = TimeSpan.FromSeconds(Math.Max(10, _options.SlaIntervalSeconds));
            var nextSlaScan = DateTime.UtcNow;
            var nextDirectorySync = DateTime.UtcNow.AddMinutes(1);
            var nextJurisdictionSync = _options.JurisdictionSyncHours > 0 ? DateTime.UtcNow.AddMinutes(2) : DateTime.MaxValue;

            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    if (DateTime.UtcNow >= nextSlaScan)
                    {
                        using var scope = _scopeFactory.CreateScope();
                        var reminders = await scope.ServiceProvider.GetRequiredService<WorkflowSlaMonitor>().ScanAsync(stoppingToken);
                        if (reminders > 0)
                            _logger.LogInformation("Queued {Count} overdue workflow reminder(s)", reminders);

                        using var expiryScope = _scopeFactory.CreateScope();
                        var expired = await expiryScope.ServiceProvider.GetRequiredService<IWorkflowEngine>().ExpireOverdueStepsAsync(stoppingToken);
                        if (expired > 0)
                            _logger.LogInformation("{Count} applicant step(s) passed their deadline", expired);

                        using var periodScope = _scopeFactory.CreateScope();
                        var elapsed = await periodScope.ServiceProvider.GetRequiredService<IWorkflowEngine>().ElapseWaitingPeriodsAsync(stoppingToken);
                        if (elapsed > 0)
                            _logger.LogInformation("{Count} waiting period(s) ended", elapsed);
                        nextSlaScan = DateTime.UtcNow.Add(slaInterval);
                    }

                    if (DateTime.UtcNow >= nextDirectorySync)
                        nextDirectorySync = await SyncDirectoryAsync(stoppingToken);

                    if (DateTime.UtcNow >= nextJurisdictionSync)
                    {
                        // Values only; officer mappings are copied the first time (none yet) or from the screen
                        nextJurisdictionSync = DateTime.UtcNow.AddHours(_options.JurisdictionSyncHours);
                        using var scope = _scopeFactory.CreateScope();
                        var synced = await scope.ServiceProvider.GetRequiredService<IWorkflowJurisdictions>().SyncAsync(false, null, stoppingToken);
                        if (!synced.Success)
                            _logger.LogWarning("Scheduled jurisdiction sync did not complete: {Message}", synced.Message);
                    }

                    // Drain the backlog in batches, each with a fresh scope (fresh DbContext)
                    for (var batch = 0; batch < MaxBatchesPerTick && !stoppingToken.IsCancellationRequested; batch++)
                    {
                        using var scope = _scopeFactory.CreateScope();
                        var processed = await scope.ServiceProvider.GetRequiredService<WorkflowOutboxProcessor>().ProcessAsync(stoppingToken);
                        if (processed < _options.OutboxBatchSize)
                            break;
                    }
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    // Database unavailable etc.: keep the host running and try again next tick
                    _logger.LogError(ex, "Workflow background processing failed");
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

        /// <summary>Copies users and roles from the sign-on server; returns when to run next.</summary>
        private async Task<DateTime> SyncDirectoryAsync(CancellationToken stoppingToken)
        {
            using var scope = _scopeFactory.CreateScope();
            var sync = scope.ServiceProvider.GetService<IWorkflowDirectorySync>();
            var minutes = scope.ServiceProvider.GetService<IOptions<SsoDirectoryOptions>>()?.Value.SyncIntervalMinutes ?? 0;
            if (sync is not { IsConfigured: true } || minutes <= 0)
                return DateTime.UtcNow.AddHours(1);

            var result = await sync.SyncAllAsync(null, stoppingToken);
            if (!result.Success)
                _logger.LogWarning("Scheduled directory sync did not complete: {Message}", result.Message);
            return DateTime.UtcNow.AddMinutes(minutes);
        }
    }
}
