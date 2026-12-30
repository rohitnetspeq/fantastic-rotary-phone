using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using ATOGRegistration.Workflow.Models.Constants;
using ATOGRegistration.Workflow.Models.Dtos;
using ATOGRegistration.Workflow.Models.Dtos.Graph;
using ATOGRegistration.Workflow.Models.Dtos.Runtime;
using ATOGRegistration.Workflow.Models.Enums;
using ATOGRegistration.Workflow.Services.Handlers;

namespace ATOGRegistration.Workflow.Services
{
    public partial class WorkflowEngine
    {
        private const int ExpiryScanSize = 100;

        private static readonly ActionDefinition ExpiredAction = new()
        {
            Key = OutputKeys.Expired,
            Kind = ActionKinds.Wired,
            Label = "Deadline passed"
        };

        private static readonly ActionDefinition ElapsedAction = new()
        {
            Key = OutputKeys.Elapsed,
            Kind = ActionKinds.Wired,
            Label = "Waiting period ended"
        };

        public async Task<int> ElapseWaitingPeriodsAsync(CancellationToken cancellationToken = default)
        {
            var now = DateTime.UtcNow;
            // Due ones first; then the ones still waiting for their start date (checked again each run)
            var due = await _db.utblWfTasks.AsNoTracking()
                .Where(t => t.IsTimer
                    && (t.Status == WfTaskStatus.Pending || t.Status == WfTaskStatus.Claimed)
                    && (t.ElapsesOn == null || t.ElapsesOn <= now))
                .OrderBy(t => t.ElapsesOn == null).ThenBy(t => t.ElapsesOn)
                .Take(ExpiryScanSize)
                .Select(t => t.Id)
                .ToListAsync(cancellationToken);

            var elapsed = 0;
            foreach (var taskId in due)
            {
                if (cancellationToken.IsCancellationRequested)
                    break;

                var result = await ElapseAsync(taskId, cancellationToken);
                if (result.Success && result.Data)
                    elapsed++;
                else if (!result.Success)
                    _logger.LogWarning("Could not end waiting period {TaskId}: {Message}", taskId, result.Message);
                _db.ChangeTracker.Clear();
            }
            return elapsed;
        }

        /// <summary>
        /// Sends a Waiting Period whose end has passed along its "elapsed" connection. One without an end yet gets it
        /// when its date fields are filled in (and moves on if that end has passed too). False when nothing moved.
        /// </summary>
        private Task<WorkflowResult<bool>> ElapseAsync(Guid taskId, CancellationToken cancellationToken) =>
            RunAsync(async () =>
            {
                var task = await _db.utblWfTasks.Include(t => t.Instance).FirstAsync(t => t.Id == taskId, cancellationToken);
                if (!task.IsTimer || task.Status is not (WfTaskStatus.Pending or WfTaskStatus.Claimed))
                    return false; // acted on meanwhile

                var run = await LoadRunAsync(task.Instance, WorkflowActor.System, cancellationToken);
                var node = run.Workflow.FindNode(task.NodeId);
                if (node?.Type != NodeTypes.WaitPeriod)
                    return false;

                var settings = WorkflowJson.ReadParams<WaitPeriodParams>(node.Params);
                if (task.ElapsesOn == null)
                {
                    var start = await WaitPeriodHandler.StartAsync(settings, task.CreatedOn, path => ResolveAsync(run, path, cancellationToken));
                    if (start == null)
                        return false; // its dates are still empty
                    task.ElapsesOn = start.Value.AddDays(settings.Days);
                    if (task.ElapsesOn > DateTime.UtcNow)
                    {
                        await _db.SaveChangesAsync(cancellationToken);
                        return false;
                    }
                }
                else if (task.ElapsesOn > DateTime.UtcNow)
                {
                    return false;
                }

                var target = run.Workflow.FindTarget(node.Id, OutputKeys.Elapsed);
                if (target == null)
                    return false;

                run.ActionKey = OutputKeys.Elapsed;
                run.Remarks = $"The {settings.Days}-day waiting period ended.";
                await MoveAsync(run, task, node, ElapsedAction, new ExecuteActionRequest { TaskId = task.Id, ActionKey = OutputKeys.Elapsed, Remarks = run.Remarks },
                    WorkflowActor.System, target, cancellationToken);
                await FinishAsync(run, cancellationToken);
                return true;
            });

        public async Task<int> ExpireOverdueStepsAsync(CancellationToken cancellationToken = default)
        {
            var now = DateTime.UtcNow;
            var overdue = await _db.utblWfTasks.AsNoTracking()
                .Where(t => t.TaskType == WfTaskType.Applicant
                    && (t.Status == WfTaskStatus.Pending || t.Status == WfTaskStatus.Claimed)
                    && t.DueOn != null && t.DueOn < now)
                .OrderBy(t => t.DueOn)
                .Take(ExpiryScanSize)
                .Select(t => t.Id)
                .ToListAsync(cancellationToken);

            var expired = 0;
            foreach (var taskId in overdue)
            {
                if (cancellationToken.IsCancellationRequested)
                    break;

                var result = await ExpireAsync(taskId, cancellationToken);
                if (result.Success && result.Data)
                    expired++;
                else if (!result.Success)
                    _logger.LogWarning("Could not expire workflow task {TaskId}: {Message}", taskId, result.Message);
                _db.ChangeTracker.Clear();
            }
            return expired;
        }

        /// <summary>
        /// Sends an Applicant Action step whose deadline passed along its Expired connection (only when the step says
        /// "expire"; otherwise reminders keep running). Returns false when there was nothing to do.
        /// </summary>
        private Task<WorkflowResult<bool>> ExpireAsync(Guid taskId, CancellationToken cancellationToken) =>
            RunAsync(async () =>
            {
                var task = await _db.utblWfTasks.Include(t => t.Instance).FirstAsync(t => t.Id == taskId, cancellationToken);
                if (task.Status is not (WfTaskStatus.Pending or WfTaskStatus.Claimed) || task.DueOn == null || task.DueOn >= DateTime.UtcNow)
                    return false; // acted on meanwhile

                var run = await LoadRunAsync(task.Instance, WorkflowActor.System, cancellationToken);
                var node = run.Workflow.FindNode(task.NodeId);
                if (node?.Type != NodeTypes.ApplicantAction)
                    return false; // a review's "return to applicant": reminders only

                var settings = WorkflowJson.ReadParams<ApplicantActionParams>(node.Params);
                var target = run.Workflow.FindTarget(node.Id, OutputKeys.Expired);
                if (!ApplicantActionHandler.Expires(settings) || target == null)
                    return false;

                run.ActionKey = OutputKeys.Expired;
                run.Remarks = $"No response within {settings.DeadlineDays} day(s).";
                await MoveAsync(run, task, node, ExpiredAction, new ExecuteActionRequest { TaskId = task.Id, ActionKey = OutputKeys.Expired, Remarks = run.Remarks },
                    WorkflowActor.System, target, cancellationToken);
                await FinishAsync(run, cancellationToken);
                return true;
            });
    }
}
