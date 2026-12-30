using Microsoft.EntityFrameworkCore;
using ATOGRegistration.Workflow.Data;
using ATOGRegistration.Workflow.Interfaces;
using ATOGRegistration.Workflow.Interfaces.Adapters;
using ATOGRegistration.Workflow.Models.Dtos.Reports;
using ATOGRegistration.Workflow.Models.Entities;
using ATOGRegistration.Workflow.Models.Enums;

namespace ATOGRegistration.Workflow.Services
{
    /// <summary>Workflow figures for dashboards: status counts, work waiting per step and officer, throughput.</summary>
    public class WorkflowReportService : IWorkflowReportService
    {
        private const int TopOfficers = 10;
        private const int DefaultTrendDays = 30;
        private const int MaxTrendDays = 366;

        private static readonly Dictionary<WfStatus, string> StatusLabels = new()
        {
            [WfStatus.Submitted] = "Submitted",
            [WfStatus.UnderReview] = "Under review",
            [WfStatus.ReturnedToApplicant] = "Returned to applicant",
            [WfStatus.Approved] = "Approved",
            [WfStatus.ApprovedPaymentPending] = "Payment pending",
            [WfStatus.PaymentCompleted] = "Payment completed",
            [WfStatus.GenerationPending] = "Generation pending",
            [WfStatus.Completed] = "Completed",
            [WfStatus.Rejected] = "Rejected",
            [WfStatus.Withdrawn] = "Withdrawn",
            [WfStatus.Cancelled] = "Cancelled",
            [WfStatus.InProgress] = "In progress",
            [WfStatus.OnHold] = "On hold",
            [WfStatus.PendingWithApplicant] = "Pending with applicant"
        };

        private static readonly WfTaskType[] OfficerTaskTypes = { WfTaskType.Official, WfTaskType.Generate, WfTaskType.Consult };

        private readonly WorkflowDbContext _db;
        private readonly IWorkflowDirectory _directory;

        public WorkflowReportService(WorkflowDbContext db, IWorkflowDirectory directory)
        {
            _db = db;
            _directory = directory;
        }

        public async Task<WorkflowKpiDto> GetKpisAsync(WorkflowKpiQuery query, CancellationToken cancellationToken = default)
        {
            var now = DateTime.UtcNow;
            var result = new WorkflowKpiDto();
            var instances = Scope(query);

            // ------------------------------------------------ applications (started in the period)
            var started = instances;
            if (query.From != null)
                started = started.Where(i => i.StartedOn >= query.From);
            if (query.To != null)
            {
                var toExclusive = query.To.Value.Date.AddDays(1);
                started = started.Where(i => i.StartedOn < toExclusive);
            }

            var byStatus = await started
                .GroupBy(i => i.Status)
                .Select(g => new { Status = g.Key, Count = g.Count() })
                .ToListAsync(cancellationToken);
            int Count(params WfStatus[] statuses) => byStatus.Where(s => statuses.Contains(s.Status)).Sum(s => s.Count);

            var summary = result.Summary;
            summary.Total = byStatus.Sum(s => s.Count);
            summary.UnderReview = Count(WfStatus.Submitted, WfStatus.UnderReview, WfStatus.InProgress);
            // Returns, holds and the applicant's own process steps (each also has its own status figure)
            summary.WithApplicant = Count(WfStatus.ReturnedToApplicant, WfStatus.OnHold, WfStatus.PendingWithApplicant);
            summary.PaymentPending = Count(WfStatus.ApprovedPaymentPending);
            summary.GenerationPending = Count(WfStatus.PaymentCompleted, WfStatus.GenerationPending);
            summary.Rejected = Count(WfStatus.Rejected);
            summary.Approved = await started.CountAsync(i => i.IsApproved, cancellationToken);
            summary.Finished = await started.CountAsync(i => i.CompletedOn != null, cancellationToken);
            summary.InProgress = summary.Total - summary.Finished;

            result.ByStatus = byStatus
                .OrderBy(s => s.Status)
                .Select(s => new KpiCount { Key = s.Status.ToString(), Label = StatusLabels.GetValueOrDefault(s.Status, s.Status.ToString()), Count = s.Count })
                .ToList();

            // ------------------------------------------------ throughput
            var trendFrom = (query.From ?? now.Date.AddDays(-(DefaultTrendDays - 1))).Date;
            var trendTo = (query.To ?? now).Date;
            if ((trendTo - trendFrom).TotalDays >= MaxTrendDays)
                trendFrom = trendTo.AddDays(-(MaxTrendDays - 1));
            var trendEnd = trendTo.AddDays(1);

            var startedDates = await instances
                .Where(i => i.StartedOn >= trendFrom && i.StartedOn < trendEnd)
                .Select(i => i.StartedOn)
                .ToListAsync(cancellationToken);
            var finished = await instances
                .Where(i => i.CompletedOn >= trendFrom && i.CompletedOn < trendEnd)
                .Select(i => new { i.StartedOn, CompletedOn = i.CompletedOn!.Value })
                .ToListAsync(cancellationToken);

            if (finished.Count > 0)
                summary.AverageDaysToFinish = Math.Round(finished.Average(f => (f.CompletedOn - f.StartedOn).TotalDays), 1);

            var startedByDay = startedDates.GroupBy(d => d.Date).ToDictionary(g => g.Key, g => g.Count());
            var finishedByDay = finished.GroupBy(f => f.CompletedOn.Date).ToDictionary(g => g.Key, g => g.Count());
            for (var day = trendFrom; day <= trendTo; day = day.AddDays(1))
            {
                result.Trend.Add(new KpiDay
                {
                    Label = day.ToString("yyyy-MM-dd"),
                    Started = startedByDay.GetValueOrDefault(day),
                    Finished = finishedByDay.GetValueOrDefault(day)
                });
            }

            // ------------------------------------------------ work waiting now
            var instanceIds = instances.Select(i => i.Id);
            var open = await _db.utblWfTasks.AsNoTracking()
                .Where(t => instanceIds.Contains(t.InstanceId)
                    && (t.Status == WfTaskStatus.Pending || t.Status == WfTaskStatus.Claimed)
                    && OfficerTaskTypes.Contains(t.TaskType))
                .Select(t => new { t.NodeName, t.CreatedOn, t.DueOn, Holder = t.AssignedToId ?? t.ClaimedById })
                .ToListAsync(cancellationToken);

            summary.OpenTasks = open.Count;
            summary.OverdueTasks = open.Count(t => t.DueOn < now);
            summary.UnassignedTasks = open.Count(t => t.Holder == null);

            result.ByStep = open
                .GroupBy(t => t.NodeName ?? "(unnamed step)")
                .Select(g => new KpiStep
                {
                    Label = g.Key,
                    Count = g.Count(),
                    Overdue = g.Count(t => t.DueOn < now),
                    AverageWaitHours = Math.Round(g.Average(t => (now - t.CreatedOn).TotalHours), 1)
                })
                .OrderByDescending(s => s.Count)
                .ToList();

            foreach (var officer in open.Where(t => t.Holder != null)
                .GroupBy(t => t.Holder!)
                .Select(g => new { UserId = g.Key, Count = g.Count(), Overdue = g.Count(t => t.DueOn < now) })
                .OrderByDescending(o => o.Count)
                .Take(TopOfficers))
            {
                var user = await _directory.GetUserAsync(officer.UserId, cancellationToken);
                result.ByOfficer.Add(new KpiOfficer
                {
                    UserId = officer.UserId,
                    Label = user?.DisplayName ?? officer.UserId,
                    Count = officer.Count,
                    Overdue = officer.Overdue
                });
            }

            return result;
        }

        private IQueryable<utblWfInstance> Scope(WorkflowKpiQuery query)
        {
            var instances = _db.utblWfInstances.AsNoTracking();
            if (!string.IsNullOrWhiteSpace(query.ServiceCode))
                instances = instances.Where(i => i.Service.Code == query.ServiceCode);
            if (query.DistrictID != null)
                instances = instances.Where(i => i.DistrictID == query.DistrictID);
            if (query.BlockID != null)
                instances = instances.Where(i => i.BlockID == query.BlockID);
            return instances;
        }
    }
}
