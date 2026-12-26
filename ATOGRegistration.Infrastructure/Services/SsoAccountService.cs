using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ATOGRegistration.Application.DTOs;
using ATOGRegistration.Application.DTOs.Dashboard;
using ATOGRegistration.Application.Helpers;
using ATOGRegistration.Application.Interfaces;
using ATOGRegistration.Application.Interfaces.Permission;
using ATOGRegistration.Shared.Models;
using ATOGRegistration.Workflow.Data;

namespace ATOGRegistration.Infrastructure.Services
{
    /// <summary>
    /// The people and roles of the workflow directory synced from Sikkim GO, for the permission screens. Nothing here
    /// signs anyone in: Sikkim GO does that, and its tokens carry the signed-in person's identity.
    /// </summary>
    public class SsoAccountService : IAccountService
    {
        private readonly WorkflowDbContext _db;
        private readonly IUserRoleProvider _roleProvider;
        private readonly SsoOptions _sso;

        public SsoAccountService(
            WorkflowDbContext db,
            IUserRoleProvider roleProvider,
            IOptions<SsoOptions> sso)
        {
            _db = db;
            _roleProvider = roleProvider;
            _sso = sso.Value;
        }

        public async Task<Result<IEnumerable<UserViewDto>>> GetUsersAsync()
        {
            var users = await _db.utblWfUsers
                .AsNoTracking()
                .Select(user => new UserViewDto
                {
                    UserId = user.Id,
                    UserName = user.DisplayName,
                    Email = user.Email,
                    Role = (
                        from ur in _db.utblWfUserRoles
                        join r in _db.utblWfRoles
                            on ur.RoleId equals r.Id
                        where ur.UserId == user.Id
                              && r.IsActive
                        orderby r.Name
                        select r.Name
                    ).FirstOrDefault() ?? string.Empty
                })
                .OrderBy(x => x.UserName)
                .ToListAsync();

            return Result<IEnumerable<UserViewDto>>.Succeed(users);
        }

        public async Task<Result<UserViewDto>> GetUserByIDAsync(string id)
        {
            var user = await _db.utblWfUsers
                .AsNoTracking()
                .FirstOrDefaultAsync(x => x.Id == id);

            if (user == null)
                return Result<UserViewDto>.Fail("User not found.");

            var roles = await _roleProvider.GetRolesAsync(user.Id);

            return Result<UserViewDto>.Succeed(new UserViewDto
            {
                UserId = user.Id,
                UserName = user.DisplayName,
                Email = user.Email,
                Role = roles.OrderBy(x => x).FirstOrDefault()
            });
        }

        /// <summary>
        /// Roles that take permissions and dashboards: the directory's (synced from Sikkim GO) plus the public roles
        /// (Sso:ClaimRoles, e.g. Citizen and VLE), which the directory never holds. The super administrator roles
        /// need no permissions and are left out.
        /// </summary>
        public async Task<Result<IEnumerable<RoleViewModel>>> GetRolesAsync()
        {
            var roles = (await _db.utblWfRoles
                .AsNoTracking()
                .Where(x => x.IsActive)
                .Select(x => new RoleViewModel
                {
                    ID = x.Id.ToString(),
                    Name = x.Name
                })
                .ToListAsync())
                .Where(r => !_sso.IsSuperAdminRole(r.Name) && !string.Equals(r.Name, AppRoles.SuperAdmin, StringComparison.OrdinalIgnoreCase))
                .ToList();

            foreach (var role in _sso.ClaimRoles.Where(r => !string.IsNullOrWhiteSpace(r)).Select(r => r.Trim()))
                if (!roles.Any(r => string.Equals(r.Name, role, StringComparison.OrdinalIgnoreCase)))
                    roles.Add(new RoleViewModel { ID = role, Name = role });

            return Result<IEnumerable<RoleViewModel>>.Succeed(roles.OrderBy(r => r.Name, StringComparer.OrdinalIgnoreCase).ToList());
        }
    }
}