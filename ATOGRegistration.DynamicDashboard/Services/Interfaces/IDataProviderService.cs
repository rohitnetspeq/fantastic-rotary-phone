using ATOGRegistration.DynamicDashboard.Contracts;
using ATOGRegistration.DynamicDashboard.Contracts.DTOs;
using ATOGRegistration.DynamicDashboard.Contracts.Response;
using ATOGRegistration.DynamicDashboard.Contracts.ViewModels.DataProvider;

namespace ATOGRegistration.DynamicDashboard.Services.Interfaces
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
