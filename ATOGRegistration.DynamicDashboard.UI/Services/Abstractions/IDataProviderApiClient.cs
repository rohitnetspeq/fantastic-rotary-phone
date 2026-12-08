using ATOGRegistration.DynamicDashboard.Contracts;
using ATOGRegistration.DynamicDashboard.Contracts.DTOs;
using ATOGRegistration.DynamicDashboard.Contracts.Response;
using ATOGRegistration.DynamicDashboard.Contracts.ViewModels.DataProvider;

namespace ATOGRegistration.DynamicDashboard.UI.Services.Abstractions
{
    public interface IDataProviderApiClient
    {
        Task<ApiResponseDto<List<DataProviderViewModel>>?> GetAllAsync(CancellationToken cancellationToken = default);
        Task<ApiResponseDto<PaginatedResult<DataProviderViewModel>>?> GetPagedAsync(FilterQuery query, CancellationToken cancellationToken = default);
        Task<ApiResponseDto<DataProviderViewModel>?> GetByIdAsync(long id, CancellationToken cancellationToken = default);
        Task<ApiResponseDto<DataProviderDto>?> GetByKeyAsync(string providerKey, CancellationToken cancellationToken = default);
        Task<ApiResponseDto<string>?> SaveAsync(DataProviderViewModel model, CancellationToken cancellationToken = default);
    }
}
