using ATOGRegistration.SsoServices.Models;

namespace ATOGRegistration.SsoServices.Interfaces
{
    /// <summary>
    /// Queues notifications for the sign-on server. Queuing is a local database write and never calls the server, so
    /// callers (e.g. the workflow's notifications) are not slowed down or failed by it; the background sender posts them.
    /// </summary>
    public interface ISsoNotificationQueue
    {
        /// <summary>True when notifications are turned on (SsoServices:Notifications:Enabled) and the server is set.</summary>
        bool Enabled { get; }

        /// <summary>
        /// Queues one notification. The same idempotency key is queued once; queuing it again does nothing (returns
        /// false). Nothing is queued when notifications are off.
        /// </summary>
        Task<bool> EnqueueAsync(SsoNotificationRequest request, CancellationToken cancellationToken = default);
    }

    /// <summary>
    /// The host's application counts per service, sent by the statistics worker
    /// (SsoServices:Statistics:Enabled). Register one with AddSsoStatisticsSource.
    /// </summary>
    public interface ISsoStatisticsSource
    {
        Task<IReadOnlyList<SsoServiceCounts>> GetCountsAsync(CancellationToken cancellationToken = default);
    }
}
