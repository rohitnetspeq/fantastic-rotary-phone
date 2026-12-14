using Microsoft.EntityFrameworkCore;
using ATOGRegistration.Application.DTOs;
using ATOGRegistration.Application.DTOs.Dashboard;
using ATOGRegistration.Application.Interfaces;
using ATOGRegistration.Application.Interfaces.Permission;
using ATOGRegistration.Shared.Models;
using ATOGRegistration.Workflow.Data;

namespace ATOGRegistration.Infrastructure.Services
{
    public class SsoAccountService : IAccountService
    {
        private readonly WorkflowDbContext _db;
        private readonly IUserRoleProvider _roleProvider;

        public SsoAccountService(
            WorkflowDbContext db,
            IUserRoleProvider roleProvider)
        {
            _db = db;
            _roleProvider = roleProvider;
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

        public async Task<Result<IEnumerable<RoleViewModel>>> GetRolesAsync()
        {
            var roles = await _db.utblWfRoles
                .AsNoTracking()
                .Where(x => x.IsActive && x.Name != "ATOGRegistration SuperAdmin")
                .OrderBy(x => x.Name)
                .Select(x => new RoleViewModel
                {
                    ID = x.Id.ToString(),
                    Name = x.Name
                })
                .ToListAsync();

            return Result<IEnumerable<RoleViewModel>>.Succeed(roles);
        }

        public async Task<Result<TokenDto>> ExternalSessionAsync(
            ExternalIdentityDto identity,
            CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(identity.Provider) ||
                string.IsNullOrWhiteSpace(identity.Subject))
            {
                return Result<TokenDto>.Fail(
                    "The sign-in could not be completed.");
            }

            var user = await _db.utblWfUsers
                .FirstOrDefaultAsync(
                    x => x.Id == identity.Subject,
                    cancellationToken);

            if (user == null)
                return Result<TokenDto>.Fail(
                    "User not found in the service directory.");

            if (!user.IsActive)
                return Result<TokenDto>.Fail(
                    "User account is not active.");

            var roles = (await _roleProvider.GetRolesAsync(user.Id))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();

            if (roles.Length == 0)
                return Result<TokenDto>.Fail(
                    "You have no access to this application.");

            user.LastSignInOn = DateTime.UtcNow;

            await _db.SaveChangesAsync(cancellationToken);

            return Result<TokenDto>.Succeed(new TokenDto
            {
                userid = user.Id,
                username = user.DisplayName ?? user.Id,
                profileName = user.DisplayName ?? user.Id,
                email = user.Email ?? string.Empty,
                roles = roles
            });
        }

        public Task<Result<TokenDto>> LoginAsync(LoginDto login) =>
            Task.FromResult(Result<TokenDto>.Fail(
                "Please sign in using Sikkim GO."));

        public Task<Result> ChangePasswordAsync(
            string id, ChangePasswordDto model) =>
            Task.FromResult(Result.Fail(
                "Password management is handled by Sikkim GO."));

        public Task<Result> ForgotPasswordAsync(
            ForgotPasswordRequest request) =>
            Task.FromResult(Result.Fail(
                "Please reset your password through Sikkim GO."));

        public Task<Result> ResetPasswordAsync(
            ResetPasswordRequest request) =>
            Task.FromResult(Result.Fail(
                "Please reset your password through Sikkim GO."));

        public Task<Result<TokenDto>> RefreshTokenAsync(
            string rawRefreshToken,
            string? ipAddress,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(Result<TokenDto>.Fail(
                "Token refresh is handled by Sikkim GO."));

        public Task<Result<bool>> RevokeTokenAsync(
            string rawRefreshToken,
            string? ipAddress,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(Result<bool>.Fail(
                "Token revocation is handled by Sikkim GO."));
    }
}