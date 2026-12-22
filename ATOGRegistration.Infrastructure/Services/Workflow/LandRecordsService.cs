using Microsoft.EntityFrameworkCore;
using ATOGRegistration.Application.Interfaces;
using ATOGRegistration.Domain.Entities;
using ATOGRegistration.Infrastructure.Data;
using ATOGRegistration.Shared.Models;

namespace ATOGRegistration.Infrastructure.Services.Workflow
{
    /// <summary>
    /// Sample implementation: records the update in the audit log (utblGenAuditLogs, source "LandRecords") so you can
    /// see the button's code ran. Replace the body with the real land records update (your tables or another
    /// department's API); keep it idempotent.
    /// </summary>
    public class LandRecordsService : ILandRecordsService
    {
        public const string SourceName = "LandRecords";

        private readonly ApplicationDbContext _context;

        public LandRecordsService(ApplicationDbContext context)
        {
            _context = context;
        }

        public async Task<Result> UpdateLandRecordsAsync(string applicationId, string? userId, string? userName, string via, CancellationToken cancellationToken = default)
        {
            var application = await _context.utblFormBuilderApplications.AsNoTracking()
                .Where(a => a.Id == applicationId)
                .Select(a => new { a.Id, a.ApplicationNumber })
                .FirstOrDefaultAsync(cancellationToken);
            if (application == null)
                return Result.Fail("The application was not found.");

            // Already done (a retried request or a repeated event)
            if (await _context.utblGenAuditLogs.AnyAsync(l => l.SourceName == SourceName && l.IDCode == applicationId, cancellationToken))
                return Result.Succeed("The land records were already updated.");

            _context.utblGenAuditLogs.Add(new utblGenAuditLog
            {
                SourceName = SourceName,
                IDCode = applicationId,
                Action = $"{application.ApplicationNumber}: land records updated ({via})",
                Status = "Updated",
                ActionTakenBy = userId ?? string.Empty,
                ActionTakenByName = userName ?? string.Empty
            });
            await _context.SaveChangesAsync(cancellationToken);
            return Result.Succeed("The land records were updated.");
        }
    }
}
