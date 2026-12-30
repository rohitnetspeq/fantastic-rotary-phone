using Microsoft.EntityFrameworkCore;
using ATOGRegistration.Domain.Entities;
using ATOGRegistration.Domain.Enums;
using ATOGRegistration.Infrastructure.Data;
using ATOGRegistration.Workflow.Interfaces.Adapters;
using ATOGRegistration.Workflow.Models.Dtos.Definitions;
using ATOGRegistration.Workflow.Models.Dtos.Migration;
using ATOGRegistration.Workflow.Models.Enums;

namespace ATOGRegistration.Infrastructure.Services.Workflow
{
    /// <summary>Lists existing SDMIS applications (status = <see cref="ApplicationStatus"/> number) for migration.</summary>
    public class WorkflowMigrationSource : IWorkflowMigrationSource
    {
        private readonly ApplicationDbContext _dbContext;

        public WorkflowMigrationSource(ApplicationDbContext dbContext)
        {
            _dbContext = dbContext;
        }

        public async Task<IReadOnlyList<LegacyStatusInfo>> GetStatusesAsync(ServiceDto service, CancellationToken cancellationToken = default)
        {
            var counts = await Applications(service)
                .GroupBy(a => a.Status)
                .Select(g => new { Status = g.Key, Count = g.Count() })
                .ToListAsync(cancellationToken);

            return counts
                .OrderBy(c => c.Status)
                .Select(c => new LegacyStatusInfo
                {
                    Value = ((int)c.Status).ToString(),
                    Label = c.Status.ToString(),
                    Count = c.Count,
                    Equivalent = Equivalent(c.Status)
                })
                .ToList();
        }

        public async Task<IReadOnlyList<LegacyRecord>> GetRecordsAsync(ServiceDto service, LegacyRecordQuery query, CancellationToken cancellationToken = default)
        {
            var statuses = query.Statuses
                .Select(s => int.TryParse(s, out var n) ? (ApplicationStatus?)n : null)
                .Where(s => s != null)
                .Select(s => s!.Value)
                .ToList();

            var applications = Applications(service).Where(a => statuses.Contains(a.Status));
            if (!string.IsNullOrEmpty(query.AfterSubjectId))
                applications = applications.Where(a => string.Compare(a.Id, query.AfterSubjectId) > 0);

            // Ordering and the "after" comparison both run in SQL with the same collation, so keyset paging is consistent
            var records = await applications
                .OrderBy(a => a.Id)
                .Take(query.Take)
                .Select(a => new { a.Id, a.ApplicationNumber, a.Status, a.LastModifiedById })
                .ToListAsync(cancellationToken);

            return records
                .Select(a => new LegacyRecord
                {
                    SubjectId = a.Id,
                    SubjectNumber = a.ApplicationNumber,
                    Status = ((int)a.Status).ToString(),
                    LastActorId = a.LastModifiedById
                })
                .ToList();
        }

        private IQueryable<utblFormBuilderApplication> Applications(ServiceDto service)
        {
            var applications = _dbContext.utblFormBuilderApplications.AsNoTracking().Where(a => !a.IsDead);
            return string.IsNullOrEmpty(service.FormId)
                ? applications
                : applications.Where(a => a.Forms.Any(f => f.FormDefinitionId == service.FormId));
        }

        private static WfStatus? Equivalent(ApplicationStatus status) => status switch
        {
            ApplicationStatus.Submitted => WfStatus.UnderReview,
            ApplicationStatus.Returned => WfStatus.ReturnedToApplicant,
            ApplicationStatus.Approved => WfStatus.Approved,
            ApplicationStatus.Rejected => WfStatus.Rejected,
            ApplicationStatus.Withdrawn => WfStatus.Withdrawn,
            _ => null
        };
    }
}
