using ATOGRegistration.Domain.Enums;
using ATOGRegistration.Infrastructure.Data;
using ATOGRegistration.Workflow.Models.Entities;
using ATOGRegistration.Workflow.Models.Enums;
using ATOGRegistration.Workflow.Services;
using ATOGRegistration.Workflow.Services.Directory;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ATOGRegistration.Infrastructure.Services
{
    /// <summary>Default ordering only. Access and filters remain the host application's existing query.</summary>
    public sealed class ApplicationListQueue
    {
        private readonly IServiceProvider _services;
        private readonly string _userId;
        private readonly bool _citizen;
        private readonly DateTime _now;

        private ApplicationListQueue(IServiceProvider services, string userId, bool citizen)
        {
            _services = services;
            _userId = userId;
            _citizen = citizen;
            _now = DateTime.UtcNow;
        }

        public static ApplicationListQueue Create(IServiceProvider services,
            IConfiguration configuration, string userId, IReadOnlyList<string> roles)
        {
            var citizenRoles = configuration.GetSection("ApplicationList:CitizenRoles").GetChildren()
                .Select(c => c.Value).OfType<string>().ToHashSet(StringComparer.OrdinalIgnoreCase);
            if (citizenRoles.Count == 0)
            {
                citizenRoles.Add("Citizen");
                citizenRoles.Add("ATOGRegistration Citizen");
            }
            // Officers who also have Citizen use the officer queue; this never grants access.
            return new ApplicationListQueue(services, userId, roles.All(citizenRoles.Contains));
        }

        private static IQueryable<ApplicationListCandidate> OrderCitizen(
            ApplicationDbContext db, IQueryable<ApplicationListCandidate> candidates)
        {
            // StatusDetailID points at the small status master. Its category distinguishes
            // an approved application awaiting payment from one that is already issued,
            // and works for custom workflow status IDs as well as standard ones.
            var statuses = db.Set<ApplicationQueueStatusRow>().AsNoTracking();

            return from a in candidates
                   join status in statuses on a.StatusDetailID equals (int?)status.Id into details
                   from status in details.DefaultIfEmpty()
                   let category = status == null ? (WfStatus?)null : status.Category
                   // Respect the base status when a legacy action has left a stale status-detail ID.
                   let correction = a.Status == ApplicationStatus.Returned &&
                       (category == null || category != WfStatus.PendingWithApplicant)
                   let actionDue = a.Status == ApplicationStatus.PaymentPending ||
                       (a.Status == ApplicationStatus.Returned && category == WfStatus.PendingWithApplicant) ||
                       (a.Status == ApplicationStatus.Approved && category == WfStatus.ApprovedPaymentPending)
                   let processing = a.Status == ApplicationStatus.Submitted ||
                       (a.Status == ApplicationStatus.Approved &&
                           (category == WfStatus.PaymentCompleted || category == WfStatus.GenerationPending))
                   let priority = correction ? 0 : actionDue ? 1 :
                       a.Status == ApplicationStatus.Draft ? 2 : processing ? 3 : 4
                   let lastChange = a.LastModifiedOn ?? a.SubmittedOn ?? a.CreatedOn
                   let recent = priority == 3 ? (a.SubmittedOn ?? a.CreatedOn) : lastChange
                   orderby priority, recent descending, a.CreatedOn descending, a.ApplicationId
                   select a;
        }

        private async Task<IQueryable<ApplicationListCandidate>> OrderAsync(
            ApplicationDbContext db, IQueryable<ApplicationListCandidate> candidates)
        {
            // Citizens do not need task/instance lookups or a licence search for sorting.
            if (_citizen)
                return OrderCitizen(db, candidates);

            // These are read-only mappings of tables in the very same database. The complete
            // ordered query is executed by SQL Server, not by loading the applications/tasks into C#.
            var instances = db.Set<utblWfInstance>().AsNoTracking();
            var tasks = db.Set<utblWfTask>().AsNoTracking();

            // Prefer the latest active instance; otherwise use the latest historical instance.
            var current = from a in candidates
                          from i in instances.Where(i => i.SubjectId == a.ApplicationId)
                              .OrderBy(i => i.CompletedOn != null)
                              .ThenByDescending(i => i.StartedOn).ThenByDescending(i => i.Id)
                              .Select(i => new { Id = (Guid?)i.Id, i.CompletedOn, i.Status, i.ApplicantUserId })
                              .Take(1).DefaultIfEmpty()
                          let terminal = i.Id != null
                              ? i.CompletedOn != null || i.Status == WfStatus.Rejected ||
                                i.Status == WfStatus.Withdrawn || i.Status == WfStatus.Cancelled ||
                                i.Status == WfStatus.Completed
                              : a.Status == ApplicationStatus.Approved || a.Status == ApplicationStatus.Rejected ||
                                a.Status == ApplicationStatus.Withdrawn
                          select new { Application = a, Instance = i, Terminal = terminal };

            var now = _now;
            var userId = _userId;
            var eligible = await WorkflowQueryService.GetApplicationQueueOfficerTasksAsync(
                tasks, instances, candidates.Select(a => a.ApplicationId),
                _services.GetRequiredService<PostingAwareDirectory>(),
                _services.GetRequiredService<WorkflowDefinitionCache>(), userId);

            return from row in current
                   let i = row.Instance
                   let a = row.Application
                   from t in eligible.Where(t => i.Id != null && i.CompletedOn == null &&
                       t.InstanceId == i.Id && (t.TaskType != WfTaskType.External || i.ApplicantUserId != userId))
                       .OrderBy(t => !(t.DueOn != null && t.DueOn < now))
                       .ThenBy(t => t.DueOn != null && t.DueOn < now ? t.DueOn : null)
                       .ThenBy(t => t.CreatedOn).ThenBy(t => t.Id)
                       .Select(t => new { Id = (Guid?)t.Id, CreatedOn = (DateTime?)t.CreatedOn, t.DueOn })
                       .Take(1).DefaultIfEmpty()
                   let overdue = t.Id != null && t.DueOn != null && t.DueOn < now
                   let priority = row.Terminal ? 3 : t.Id == null ? 2 : overdue ? 0 : 1
                   let firstDate = priority == 0 ? t.DueOn :
                       priority == 1 ? t.CreatedOn : (DateTime?)a.CreatedOn
                   let secondDate = priority == 0 ? t.CreatedOn :
                       priority == 1 ? (DateTime?)a.CreatedOn : null
                   orderby priority, firstDate, secondDate, a.ApplicationId
                   select a;
        }

        public async Task<(List<ApplicationListFields> Items, int TotalCount)> GetPageAsync(
            ApplicationDbContext db, IQueryable<ApplicationListCandidate> query, bool dynamicFilter,
            Func<ApplicationListCandidate, ApplicationListFields> resolve,
            Func<ApplicationListFields, bool> matches, int skip, int pageSize)
        {
            // Count the authorized/filterable rows separately; counting needs neither workflow nor status sorting.
            if (!dynamicFilter)
            {
                var count = await query.CountAsync();
                if (skip >= count) return (new(), count);
                var ordered = await OrderAsync(db, query);
                if (_citizen)
                {
                    // The citizen query only joins the small status master. Return the requested
                    // page directly instead of executing the visibility/submission query twice.
                    var citizenPage = await ordered.Skip(skip).Take(pageSize).ToListAsync();
                    return (citizenPage.Select(resolve).ToList(), count);
                }
                // SQL uses OFFSET/FETCH. Only load the page's full form data after selecting its IDs.
                var pageIds = await ordered.Select(a => a.ApplicationId).Skip(skip).Take(pageSize).ToListAsync();
                if (pageIds.Count == 0) return (new(), count);
                var rows = await query.Where(a => pageIds.Contains(a.ApplicationId)).ToListAsync();
                var byId = rows.ToDictionary(a => a.ApplicationId, StringComparer.OrdinalIgnoreCase);
                return (pageIds.Where(byId.ContainsKey).Select(id => resolve(byId[id])).ToList(), count);
            }

            // Arbitrary configured form answers still need C# JSON matching.
            // Keep SQL ordering and stream matches without building an in-memory priority queue.
            var sorted = await OrderAsync(db, query);
            var filteredCount = 0;
            var page = new List<ApplicationListFields>(pageSize);
            await foreach (var candidate in sorted.AsAsyncEnumerable())
            {
                var fields = resolve(candidate);
                if (!matches(fields)) continue;
                if (filteredCount >= skip && page.Count < pageSize) page.Add(fields);
                filteredCount++;
            }
            return (page, filteredCount);
        }
    }
}
