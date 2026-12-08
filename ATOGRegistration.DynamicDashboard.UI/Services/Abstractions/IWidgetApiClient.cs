using ATOGRegistration.DynamicDashboard.Contracts;
using ATOGRegistration.DynamicDashboard.Contracts.Response;
using ATOGRegistration.DynamicDashboard.Contracts.ViewModels.Widget;

namespace ATOGRegistration.DynamicDashboard.UI.Services.Abstractions
{
    public interface IWidgetApiClient
    {
        Task<ApiResponseDto<PaginatedResult<WidgetViewModel>>?> GetWidgetsAsync(FilterQuery query, CancellationToken cancellationToken = default);
        Task<ApiResponseDto<WidgetViewModel>?> GetWidgetAsync(long id, CancellationToken cancellationToken = default);
        Task<ApiResponseDto<string>?> SaveWidgetAsync(WidgetViewModel model, CancellationToken cancellationToken = default);
    }
}
