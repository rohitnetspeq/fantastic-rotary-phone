using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using ATOGRegistration.DynamicDashboard.Contracts;
using ATOGRegistration.DynamicDashboard.Contracts.DTOs;
using ATOGRegistration.DynamicDashboard.Contracts.Response;
using ATOGRegistration.DynamicDashboard.Contracts.ViewModels.DataProvider;
using ATOGRegistration.DynamicDashboard.Data;
using ATOGRegistration.DynamicDashboard.Data.Entities;
using ATOGRegistration.DynamicDashboard.Services.Interfaces;

namespace ATOGRegistration.DynamicDashboard.Services
{
    internal class DataProviderService : IDataProviderService
    {
        private readonly DynamicDashboardDbContext _context;
        private readonly ILogger<DataProviderService> _logger;

        public DataProviderService(DynamicDashboardDbContext dbContext, ILogger<DataProviderService> logger)
        {
            _context = dbContext;
            _logger = logger;
        }

        public async Task<Result<List<DataProviderViewModel>>> GetAllAsync(CancellationToken cancellationToken = default)
        {
            try
            {
                var providers = await _context.DataProviders
                    .AsNoTracking()
                    .Where(x => x.IsActive)
                    .Select(x => new DataProviderViewModel
                    {
                        DataProviderID = x.DataProviderID,
                        DataProviderKey = x.DataProviderKey,
                        DataSource = x.DataSource,
                        Name = x.Name,
                        Description = x.Description,
                        SupportedFilters = x.SupportedFilters
                    })
                    .ToListAsync(cancellationToken);
                return Result<List<DataProviderViewModel>>.Succeed(providers);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to retrieve data providers.");
                return Result<List<DataProviderViewModel>>.Fail("Failed to get providers");
            }
        }

        public async Task<PaginatedResult<DataProviderViewModel>> GetPagedAsync(FilterQuery filter, CancellationToken cancellationToken = default)
        {
            try
            {
                var page = Math.Max(filter.PageNo, 1);
                var pageSize = Math.Clamp(filter.PageSize, 1, 100);

                var query = _context.DataProviders
                    .AsNoTracking();

                if (!string.IsNullOrWhiteSpace(filter.SearchTerm))
                {
                    var searchTerm = filter.SearchTerm.Trim();

                    query = query.Where(x =>
                        x.Name.Contains(searchTerm) ||
                        x.DataProviderKey.Contains(searchTerm));
                }

                var total = await query.CountAsync();

                var providers = await query
                    .OrderBy(x => x.Name)
                    .ThenBy(x => x.DataProviderID)
                    .Skip((page - 1) * pageSize)
                    .Take(pageSize)
                    .Select(x => new DataProviderViewModel
                    {
                        DataProviderID = x.DataProviderID,
                        DataProviderKey = x.DataProviderKey,
                        DataSource = x.DataSource,
                        Name = x.Name,
                        Description = x.Description,
                        SupportedFilters = x.SupportedFilters
                    })
                    .ToListAsync(cancellationToken);

                return PaginatedResult<DataProviderViewModel>.Create(
                    providers, total, page, pageSize);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to retrieve paginated data providers.");
                return PaginatedResult<DataProviderViewModel>.Fail(
                    "Failed to get providers");
            }
        }

        public async Task<Result<DataProviderViewModel>> GetByIdAsync(long id, CancellationToken cancellationToken = default)
        {
            try
            {
                var provider = await _context.DataProviders
                    .AsNoTracking()
                    .Where(x => x.DataProviderID == id && x.IsActive)
                    .Select(x => new DataProviderViewModel
                    {
                        DataProviderID = x.DataProviderID,
                        DataProviderKey = x.DataProviderKey,
                        DataSource = x.DataSource,
                        Name = x.Name,
                        Description = x.Description,
                        SupportedFilters = x.SupportedFilters
                    })
                    .FirstOrDefaultAsync(cancellationToken);

                if (provider is null)
                    return Result<DataProviderViewModel>.Fail("Data provider not found.");

                return Result<DataProviderViewModel>.Succeed(provider);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to retrieve data providers.");
                return Result<DataProviderViewModel>.Fail("Failed to get provider");
            }
        }

        public async Task<Result<DataProviderDto>> GetByKeyAsync(string key, CancellationToken cancellationToken = default)
        {
            try
            {
                var provider = await _context.DataProviders
                    .AsNoTracking()
                    .Where(x => x.DataProviderKey == key && x.IsActive)
                    .Select(x => new DataProviderDto
                    {
                        DataProviderKey = x.DataProviderKey,
                        DataSource = x.DataSource,
                        Name = x.Name,
                        SupportedFilters = x.SupportedFilters
                    })
                    .FirstOrDefaultAsync(cancellationToken);

                if (provider is null)
                    return Result<DataProviderDto>.Fail("Data provider not found.");

                return Result<DataProviderDto>.Succeed(provider);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to retrieve data providers.");
                return Result<DataProviderDto>.Fail("Failed to get provider");
            }
        }

        public async Task<Result> SaveAsync(DataProviderViewModel model, string userId, CancellationToken cancellationToken = default)
        {
            try
            {
                if (model is null)
                    return Result.Fail("Invalid data provider.");

                if (string.IsNullOrWhiteSpace(model.DataProviderKey))
                    return Result.Fail("Data provider key is required.");

                if (string.IsNullOrWhiteSpace(model.DataSource))
                    return Result.Fail("Data source is required.");

                if (string.IsNullOrWhiteSpace(model.Name))
                    return Result.Fail("Data provider name is required.");

                var key = model.DataProviderKey.Trim();
                var dataSource = model.DataSource.Trim();

                var isNew = model.DataProviderID is null || model.DataProviderID == 0;

                var duplicateKey = await _context.DataProviders
                    .AnyAsync(x =>
                        x.DataProviderKey == key &&
                        x.DataProviderID != model.DataProviderID,
                        cancellationToken);

                if (duplicateKey)
                    return Result.Fail("A data provider with this key already exists.");

                var duplicateSource = await _context.DataProviders
                    .AnyAsync(x =>
                        x.DataSource == dataSource &&
                        x.DataProviderID != model.DataProviderID,
                        cancellationToken);

                if (duplicateSource)
                    return Result.Fail("A data provider with this data source already exists.");

                DataProvider? provider;

                if (isNew)
                {
                    provider = new DataProvider
                    {
                        DataProviderKey = key,
                        DataSource = dataSource,
                        Name = model.Name.Trim(),
                        Description = model.Description?.Trim(),
                        SupportedFilters = model.SupportedFilters ?? [],
                        IsActive = true,
                        TransDate = DateTime.UtcNow,
                        LastUpdatedBy = userId
                    };

                    _context.DataProviders.Add(provider);
                }
                else
                {
                    provider = await _context.DataProviders
                        .FirstOrDefaultAsync(x => x.DataProviderID == model.DataProviderID,
                        cancellationToken);

                    if (provider is null)
                        return Result.Fail("Data provider not found.");

                    //provider.DataProviderKey = key;
                    provider.DataSource = dataSource;
                    provider.Name = model.Name.Trim();
                    provider.Description = model.Description?.Trim();
                    provider.SupportedFilters = model.SupportedFilters ?? [];
                    provider.LastUpdatedBy = userId;
                }

                await _context.SaveChangesAsync(cancellationToken);

                return Result.Succeed(
                    isNew ? "Data provider created successfully." : "Data provider updated successfully.");
            }
            catch (DbUpdateException ex)
            {
                _logger.LogError(ex, "Database error while saving data provider.");

                return Result.Fail("Failed to save data provider. Check for duplicate key or data source.");
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to save data provider.");
                return Result.Fail("Failed to save data provider.");
            }
        }
    }
}
