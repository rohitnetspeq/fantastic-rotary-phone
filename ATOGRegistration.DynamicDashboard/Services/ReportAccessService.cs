using Microsoft.EntityFrameworkCore;
using ATOGRegistration.DynamicDashboard.Data;
using ATOGRegistration.DynamicDashboard.Services.Interfaces;

namespace ATOGRegistration.DynamicDashboard.Services
{
    internal class ReportAccessService : IReportAccessService
    {
        private readonly DynamicDashboardDbContext _db;
        private readonly ICurrentUserContext _currentUser;

        public ReportAccessService(DynamicDashboardDbContext db, ICurrentUserContext currentUser)
        {
            _db = db;
            _currentUser = currentUser;
        }

        public async Task<bool> HasAccessAsync(long reportID, CancellationToken cancellationToken = default)
        {
            if (!_currentUser.IsAuthenticated)
                return false;

            var userID = _currentUser.UserID;
            var roles = _currentUser.Roles.ToArray();
            if (roles.Contains("Super Admin"))
                return true;

            return await _db.Reports
                .AsNoTracking()
                .AnyAsync(report =>
                    report.ReportID == reportID &&
                    report.IsActive &&
                    report.AccessRules.Any(access =>
                        (access.AccessType == "User" &&
                         access.SubjectID == userID) ||
                        (access.AccessType == "Role" &&
                         roles.Contains(access.SubjectID))),
                    cancellationToken);
        }
    }
}
