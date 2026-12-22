using ATOGRegistration.DynamicDashboard.Contracts;
using ATOGRegistration.DynamicDashboard.Contracts.Response;
using ATOGRegistration.DynamicDashboard.Contracts.ViewModels.Widget;

namespace ATOGRegistration.DynamicDashboard.Services.Interfaces
{
    public interface IWidgetService
    {
        Task<PaginatedResult<WidgetViewModel>> GetPagedAsync(FilterQuery filter, CancellationToken cancellationToken = default);
        Task<Result<WidgetViewModel>> GetAsync(long id, CancellationToken cancellationToken = default);
        Task<Result> SaveAsync(WidgetViewModel model, string userId, CancellationToken cancellationToken = default);
    }
}
