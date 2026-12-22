using ATOGRegistration.DynamicDashboard.Contracts.ViewModels;

namespace ATOGRegistration.DynamicDashboard.UI.Services.Abstractions
{
    public interface IAccessSubjectProvider
    {
        Task<List<string>> GetRolesAsync(CancellationToken cancellationToken = default);
        Task<List<UserLookupViewModel>> GetUsersAsync(CancellationToken cancellationToken = default);
    }
}
