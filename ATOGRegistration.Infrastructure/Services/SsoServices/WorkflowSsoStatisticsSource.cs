using Microsoft.EntityFrameworkCore;
using ATOGRegistration.SsoServices.Interfaces;
using ATOGRegistration.SsoServices.Models;
using ATOGRegistration.Workflow.Data;
using ATOGRegistration.Workflow.Models.Enums;

namespace ATOGRegistration.Infrastructure.Services.SsoServices
{
    /// <summary>
    /// Application counts per workflow service for the sign-on server's statistics: every submitted application is
    /// received; approved = approved, paid, certificate pending or completed; rejected = rejected; processing = the
    /// rest, except withdrawn and cancelled ones.
    /// </summary>
    public class WorkflowSsoStatisticsSource : ISsoStatisticsSource
    {
        private static readonly WfStatus[] Approved = { WfStatus.Approved, WfStatus.PaymentCompleted, WfStatus.GenerationPending, WfStatus.Completed };
        private static readonly WfStatus[] Closed = { WfStatus.Rejected, WfStatus.Withdrawn, WfStatus.Cancelled };

        private readonly WorkflowDbContext _db;

        public WorkflowSsoStatisticsSource(WorkflowDbContext db)
        {
            _db = db;
        }

        public async Task<IReadOnlyList<SsoServiceCounts>> GetCountsAsync(CancellationToken cancellationToken = default)
        {
            var rows = await _db.utblWfInstances.AsNoTracking()
                .GroupBy(i => new { i.Service.Code, i.Status })
                .Select(g => new { g.Key.Code, g.Key.Status, Count = g.Count() })
                .ToListAsync(cancellationToken);

            return rows
                .GroupBy(r => r.Code, StringComparer.OrdinalIgnoreCase)
                .Select(g => Count(g.Key, g.Select(r => (r.Status, r.Count))))
                .ToList();
        }

        public static SsoServiceCounts Count(string serviceCode, IEnumerable<(WfStatus Status, int Count)> rows)
        {
            var counts = new SsoServiceCounts { ServiceCode = serviceCode };
            foreach (var (status, count) in rows)
            {
                counts.Received += count;
                if (Approved.Contains(status))
                    counts.Approved += count;
                else if (status == WfStatus.Rejected)
                    counts.Rejected += count;
                else if (!Closed.Contains(status))
                    counts.Processing += count;
            }
            return counts;
        }
    }
}
