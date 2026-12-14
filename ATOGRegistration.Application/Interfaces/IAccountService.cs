using ATOGRegistration.Application.DTOs;
using ATOGRegistration.Shared.Models;

namespace ATOGRegistration.Application.Interfaces
{
    /// <summary>
    /// The people and roles of this application as the synced Sikkim GO directory holds them, for the permission screens.
    /// Signing in, passwords and tokens belong to Sikkim GO alone.
    /// </summary>
    public interface IAccountService
    {
        Task<Result<IEnumerable<UserViewDto>>> GetUsersAsync();
        Task<Result<UserViewDto>> GetUserByIDAsync(string id);
        Task<Result<IEnumerable<RoleViewModel>>> GetRolesAsync();
    }
}
