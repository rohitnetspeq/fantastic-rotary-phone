using ATOGRegistration.Application.DTOs;
using ATOGRegistration.Shared.Models;

namespace ATOGRegistration.Application.Interfaces
{
    public interface IAccountService
    {
        Task<Result<TokenDto>> LoginAsync(LoginDto login);
        Task<Result<IEnumerable<UserViewDto>>> GetUsersAsync();
        Task<Result<UserViewDto>> GetUserByIDAsync(string id);
        Task<Result> ChangePasswordAsync(string id, ChangePasswordDto model);
        Task<Result> ForgotPasswordAsync(ForgotPasswordRequest request);
        Task<Result> ResetPasswordAsync(ResetPasswordRequest request);
        Task<Result<IEnumerable<RoleViewModel>>> GetRolesAsync();
        Task<Result<TokenDto>> RefreshTokenAsync(string rawRefreshToken, string? ipAddress,
            CancellationToken cancellationToken = default);
        Task<Result<bool>> RevokeTokenAsync(string rawRefreshToken, string? ipAddress,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// The session of a person the single sign-on vouched for: their account (linked before, or made with the
        /// provider's id when they may have one), with their name and roles. The provider's own tokens are used.
        /// </summary>
        Task<Result<TokenDto>> ExternalSessionAsync(ExternalIdentityDto identity, CancellationToken cancellationToken = default);
    }
}
