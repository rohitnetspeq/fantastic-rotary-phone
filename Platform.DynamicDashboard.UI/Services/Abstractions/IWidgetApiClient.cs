using Platform.DynamicDashboard.Contracts;
using Platform.DynamicDashboard.Contracts.Response;
using Platform.DynamicDashboard.Contracts.ViewModels.Widget;

namespace Platform.DynamicDashboard.UI.Services.Abstractions
{
    public interface IWidgetApiClient
    {
        Task<ApiResponseDto<PaginatedResult<WidgetViewModel>>?> GetWidgetsAsync(FilterQuery query, CancellationToken cancellationToken = default);
        Task<ApiResponseDto<WidgetViewModel>?> GetWidgetAsync(long id, CancellationToken cancellationToken = default);
        Task<ApiResponseDto<string>?> SaveWidgetAsync(WidgetViewModel model, CancellationToken cancellationToken = default);
    }
}
