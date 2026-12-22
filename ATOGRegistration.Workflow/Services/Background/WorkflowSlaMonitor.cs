using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ATOGRegistration.Workflow.Data;
using ATOGRegistration.Workflow.Models.Constants;
using ATOGRegistration.Workflow.Models.Dtos.Notifications;
using ATOGRegistration.Workflow.Models.Entities;
using ATOGRegistration.Workflow.Models.Enums;

namespace ATOGRegistration.Workflow.Services.Background
{
    /// <summary>
    /// Queues overdue reminders for open tasks past their due date: the first when the task becomes overdue,
    /// then every ReminderIntervalHours up to MaxReminders. Safe to run on several app instances.
    /// </summary>
    public class WorkflowSlaMonitor
    {
        private const int ScanSize = 200;

        private readonly WorkflowDbContext _db;
        private readonly WorkflowWorkerOptions _options;

        public WorkflowSlaMonitor(WorkflowDbContext db, IOptions<WorkflowWorkerOptions> options)
        {
            _db = db;
            _options = options.Value;
        }

        /// <summary>Returns how many reminders were queued.</summary>
        public async Task<int> ScanAsync(CancellationToken cancellationToken = default)
        {
            var now = DateTime.UtcNow;
            var candidates = await Due(now)
                .OrderBy(t => t.DueOn)
                .Take(ScanSize)
                .Select(t => new
                {
                    Task = t,
                    t.Instance.SubjectId,
                    t.Instance.SubjectNumber
                })
                .AsNoTracking()
                .ToListAsync(cancellationToken);

            var queued = 0;
            foreach (var candidate in candidates)
            {
                if (cancellationToken.IsCancellationRequested)
                    break;

                var task = candidate.Task;
                await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken);

                // Conditional update: only one instance wins the reminder for this round
                var claimed = await Due(now)
                    .Where(t => t.Id == task.Id && t.ReminderCount == task.ReminderCount)
                    .ExecuteUpdateAsync(s => s
                        .SetProperty(t => t.ReminderCount, t => t.ReminderCount + 1)
                        .SetProperty(t => t.LastReminderOn, now), cancellationToken);
                if (claimed == 0)
                    continue;

                _db.utblWfOutbox.Add(new utblWfOutbox
                {
                    InstanceId = task.InstanceId,
                    EventType = OutboxEvents.TaskOverdue,
                    PayloadJson = WorkflowJson.Serialize(new TaskEventPayload
                    {
                        TaskId = task.Id,
                        InstanceId = task.InstanceId,
                        SubjectId = candidate.SubjectId,
                        SubjectNumber = candidate.SubjectNumber,
                        NodeName = task.NodeName,
                        TaskType = task.TaskType,
                        AssignedToId = task.AssignedToId,
                        ClaimedById = task.ClaimedById,
                        Roles = WorkflowEngine.SplitRoles(task.AssignedRoles).ToList(),
                        Permission = task.AssignedPermission,
                        ZoneLevel = task.ZoneLevel,
                        DistrictID = task.DistrictID,
                        BlockID = task.BlockID,
                        GPUID = task.GPUID,
                        JurisdictionLevelId = task.JurisdictionLevelId,
                        JurisdictionValueId = task.JurisdictionValueId,
                        DueOn = task.DueOn,
                        ReminderCount = task.ReminderCount + 1
                    }),
                    NextAttemptOn = now,
                    CreatedOn = now
                });
                await _db.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                _db.ChangeTracker.Clear();
                queued++;
            }

            return queued;
        }

        private IQueryable<utblWfTask> Due(DateTime now)
        {
            var maxReminders = Math.Max(1, _options.MaxReminders);
            var repeatBefore = now.AddHours(-Math.Max(1, _options.ReminderIntervalHours));

            return _db.utblWfTasks.Where(t =>
                (t.Status == WfTaskStatus.Pending || t.Status == WfTaskStatus.Claimed)
                && t.DueOn != null && t.DueOn < now
                && t.ReminderCount < maxReminders
                && (t.LastReminderOn == null || t.LastReminderOn < repeatBefore));
        }
    }
}
