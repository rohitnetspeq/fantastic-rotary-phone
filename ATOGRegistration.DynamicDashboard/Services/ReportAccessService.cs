using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ATOGRegistration.DynamicDashboard.Configurations;
using ATOGRegistration.DynamicDashboard.Data;
using ATOGRegistration.DynamicDashboard.Services.Interfaces;

namespace ATOGRegistration.DynamicDashboard.Services
{
    internal class ReportAccessService : IReportAccessService
    {
        private readonly DynamicDashboardDbContext _db;
        private readonly ICurrentUserContext _currentUser;
		private readonly DynamicDashboardScopeOptions _options;

		public ReportAccessService(DynamicDashboardDbContext db, ICurrentUserContext currentUser, IOptions<DynamicDashboardScopeOptions> options)
        {
            _db = db;
            _currentUser = currentUser;
			_options = options.Value;
		}

        public async Task<bool> HasAccessAsync(long reportID, CancellationToken cancellationToken = default)
        {
            if (!_currentUser.IsAuthenticated)
                return false;

            var userID = _currentUser.UserID;
            var roles = _currentUser.Roles.ToArray();
			if(roles.Any(role => _options.UnrestrictedRoles.Contains(role, StringComparer.OrdinalIgnoreCase)))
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
