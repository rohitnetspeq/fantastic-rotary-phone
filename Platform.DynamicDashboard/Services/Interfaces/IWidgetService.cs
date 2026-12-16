using Platform.DynamicDashboard.Contracts;
using Platform.DynamicDashboard.Contracts.Response;
using Platform.DynamicDashboard.Contracts.ViewModels.Widget;

namespace Platform.DynamicDashboard.Services.Interfaces
{
    public interface IWidgetService
    {
        Task<PaginatedResult<WidgetViewModel>> GetPagedAsync(FilterQuery filter, CancellationToken cancellationToken = default);
        Task<Result<WidgetViewModel>> GetAsync(long id, CancellationToken cancellationToken = default);
        Task<Result> SaveAsync(WidgetViewModel model, string userId, CancellationToken cancellationToken = default);
    }
}
