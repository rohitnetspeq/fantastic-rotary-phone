using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ATOGRegistration.Workflow.Data;
using ATOGRegistration.Workflow.Interfaces;
using ATOGRegistration.Workflow.Models.Dtos.Notifications;
using ATOGRegistration.Workflow.Models.Enums;

namespace ATOGRegistration.Workflow.Services.Background
{
    /// <summary>
    /// Delivers queued workflow events to the registered handlers with retry and back-off.
    /// Rows are claimed one at a time with a lease, so several app instances can run it safely.
    /// </summary>
    public class WorkflowOutboxProcessor
    {
        private static readonly TimeSpan Lease = TimeSpan.FromMinutes(5);
        private static readonly int[] BackoffMinutes = { 1, 5, 15, 60, 180, 360, 720 };

        private readonly WorkflowDbContext _db;
        private readonly IEnumerable<IWorkflowEventHandler> _handlers;
        private readonly WorkflowWorkerOptions _options;
        private readonly ILogger<WorkflowOutboxProcessor> _logger;

        public WorkflowOutboxProcessor(
            WorkflowDbContext db,
            IEnumerable<IWorkflowEventHandler> handlers,
            IOptions<WorkflowWorkerOptions> options,
            ILogger<WorkflowOutboxProcessor> logger)
        {
            _db = db;
            _handlers = handlers;
            _options = options.Value;
            _logger = logger;
        }

        /// <summary>Processes one batch of due events. Returns how many were attempted.</summary>
        public async Task<int> ProcessAsync(CancellationToken cancellationToken = default)
        {
            var now = DateTime.UtcNow;
            var ids = await Due(now)
                .OrderBy(o => o.Id)
                .Select(o => o.Id)
                .Take(Math.Max(1, _options.OutboxBatchSize))
                .ToListAsync(cancellationToken);

            var attempted = 0;
            foreach (var id in ids)
            {
                if (cancellationToken.IsCancellationRequested)
                    break;

                var leaseUntil = DateTime.UtcNow.Add(Lease);
                var claimed = await Due(now)
                    .Where(o => o.Id == id)
                    .ExecuteUpdateAsync(s => s
                        .SetProperty(o => o.Status, WfOutboxStatus.Processing)
                        .SetProperty(o => o.LockedUntil, leaseUntil), cancellationToken);
                if (claimed == 0)
                    continue; // taken by another instance

                attempted++;
                await ProcessOneAsync(id, now, cancellationToken);
            }

            return attempted;
        }

        /// <summary>Pending and due, or abandoned mid-processing (lease expired).</summary>
        private IQueryable<Models.Entities.utblWfOutbox> Due(DateTime now) =>
            _db.utblWfOutbox.Where(o =>
                (o.Status == WfOutboxStatus.Pending && o.NextAttemptOn <= now && (o.LockedUntil == null || o.LockedUntil < now))
                || (o.Status == WfOutboxStatus.Processing && o.LockedUntil < now));

        private async Task ProcessOneAsync(long id, DateTime now, CancellationToken cancellationToken)
        {
            var row = await _db.utblWfOutbox.AsNoTracking().FirstAsync(o => o.Id == id, cancellationToken);

            if (row.CreatedOn < now.AddHours(-Math.Max(1, _options.MaxEventAgeHours)))
            {
                await CompleteAsync(id, WfOutboxStatus.Done, $"Skipped: older than {_options.MaxEventAgeHours} hours.", cancellationToken);
                return;
            }

            var workflowEvent = new WorkflowOutboxEvent
            {
                Id = row.Id,
                InstanceId = row.InstanceId,
                EventType = row.EventType,
                PayloadJson = row.PayloadJson,
                Attempts = row.Attempts,
                CreatedOn = row.CreatedOn
            };

            try
            {
                foreach (var handler in _handlers.Where(h => h.Handles(row.EventType)))
                    await handler.HandleAsync(workflowEvent, cancellationToken);

                await CompleteAsync(id, WfOutboxStatus.Done, null, cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
            {
                var attempts = row.Attempts + 1;
                var deadLetter = attempts >= Math.Max(1, _options.MaxAttempts);
                var nextAttempt = DateTime.UtcNow.AddMinutes(BackoffMinutes[Math.Min(attempts, BackoffMinutes.Length) - 1]);
                var error = ex.Message.Length > 2000 ? ex.Message[..2000] : ex.Message;

                _logger.LogWarning(ex, "Workflow event {EventId} ({EventType}) failed on attempt {Attempt}{DeadLetter}",
                    id, row.EventType, attempts, deadLetter ? "; moved to dead letter" : string.Empty);

                await _db.utblWfOutbox.Where(o => o.Id == id).ExecuteUpdateAsync(s => s
                    .SetProperty(o => o.Status, deadLetter ? WfOutboxStatus.DeadLetter : WfOutboxStatus.Pending)
                    .SetProperty(o => o.Attempts, attempts)
                    .SetProperty(o => o.NextAttemptOn, nextAttempt)
                    .SetProperty(o => o.LockedUntil, (DateTime?)null)
                    .SetProperty(o => o.LastError, error), CancellationToken.None);
            }
        }

        private Task<int> CompleteAsync(long id, WfOutboxStatus status, string? note, CancellationToken cancellationToken) =>
            _db.utblWfOutbox.Where(o => o.Id == id).ExecuteUpdateAsync(s => s
                .SetProperty(o => o.Status, status)
                .SetProperty(o => o.ProcessedOn, DateTime.UtcNow)
                .SetProperty(o => o.LockedUntil, (DateTime?)null)
                .SetProperty(o => o.LastError, note), cancellationToken);
    }
}
