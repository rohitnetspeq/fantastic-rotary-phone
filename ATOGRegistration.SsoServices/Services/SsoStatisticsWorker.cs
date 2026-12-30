using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ATOGRegistration.SsoServices.Interfaces;
using ATOGRegistration.SsoServices.Models;

namespace ATOGRegistration.SsoServices.Services
{
    /// <summary>
    /// Sends the application counts of each mapped service (SsoServices:ServiceIds) to the sign-on server every
    /// SsoServices:Statistics:IntervalMinutes. The server upserts them, so only changed counts are sent; after a restart
    /// everything is sent once again.
    /// </summary>
    public class SsoStatisticsWorker : BackgroundService
    {
        private readonly IServiceScopeFactory _scopes;
        private readonly SsoServicesOptions _options;
        private readonly ILogger<SsoStatisticsWorker> _logger;
        private readonly Dictionary<int, string> _lastSent = new();
        private readonly HashSet<string> _unmappedLogged = new(StringComparer.OrdinalIgnoreCase);

        public SsoStatisticsWorker(IServiceScopeFactory scopes, IOptions<SsoServicesOptions> options, ILogger<SsoStatisticsWorker> logger)
        {
            _scopes = scopes;
            _options = options.Value;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            if (!_options.Statistics.Enabled || !_options.IsConfigured)
                return;

            // Let the application start first
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(30), stoppingToken);
            }
            catch (OperationCanceledException)
            {
                return;
            }

            var interval = TimeSpan.FromMinutes(Math.Max(1, _options.Statistics.IntervalMinutes));
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    using var scope = _scopes.CreateScope();
                    await PushAsync(scope.ServiceProvider, stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "SSO statistics push failed");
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

        /// <summary>Sends the counts that changed since the last push; returns how many services were sent.</summary>
        public async Task<int> PushAsync(IServiceProvider services, CancellationToken cancellationToken)
        {
            var source = services.GetService<ISsoStatisticsSource>();
            if (source == null)
            {
                _logger.LogWarning("SSO statistics are on but the host registered no ISsoStatisticsSource");
                return 0;
            }
            var api = services.GetRequiredService<SsoServiceApiClient>();
            var sourceService = new[] { _options.Statistics.SourceService, _options.ClientName, _options.ClientId }
                .FirstOrDefault(s => !string.IsNullOrWhiteSpace(s));

            var sent = 0;
            foreach (var counts in await source.GetCountsAsync(cancellationToken))
            {
                var serviceId = _options.ServiceIdOf(counts.ServiceCode);
                if (serviceId == null)
                {
                    if (_unmappedLogged.Add(counts.ServiceCode))
                        _logger.LogInformation("Service {ServiceCode} has no SsoServices:ServiceIds entry; its statistics are not sent", counts.ServiceCode);
                    continue;
                }

                var fingerprint = $"{counts.Received}|{counts.Processing}|{counts.Approved}|{counts.Rejected}";
                if (_lastSent.TryGetValue(serviceId.Value, out var last) && last == fingerprint)
                    continue;

                var result = await api.SendStatisticsAsync(serviceId.Value, counts, sourceService, cancellationToken);
                if (result.Success)
                {
                    _lastSent[serviceId.Value] = fingerprint;
                    sent++;
                }
                else
                {
                    _logger.LogWarning("SSO statistics of {ServiceCode} (service {ServiceId}) refused: {Status} {Code} {Message}",
                        counts.ServiceCode, serviceId, result.StatusCode, result.ErrorCode, result.ErrorMessage);
                }
            }
            return sent;
        }
    }
}
