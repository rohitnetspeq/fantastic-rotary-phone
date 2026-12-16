using Platform.DynamicDashboard.Contracts;
using Platform.DynamicDashboard.Contracts.DTOs;
using Platform.DynamicDashboard.Contracts.Response;
using Platform.DynamicDashboard.Contracts.ViewModels.DataProvider;

namespace Platform.DynamicDashboard.Services.Interfaces
{
    public interface IDataProviderService
    {
        Task<Result<List<DataProviderViewModel>>> GetAllAsync(CancellationToken cancellationToken = default);
        Task<PaginatedResult<DataProviderViewModel>> GetPagedAsync(FilterQuery query, CancellationToken cancellationToken = default);
        Task<Result<DataProviderViewModel>> GetByIdAsync(long id, CancellationToken cancellationToken = default);
        Task<Result<DataProviderDto>> GetByKeyAsync(string key, CancellationToken cancellationToken = default);
        Task<Result> SaveAsync(DataProviderViewModel model, string userId, CancellationToken cancellationToken = default);
    }
}
