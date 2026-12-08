using ATOGRegistration.DynamicDashboard.Contracts;
using ATOGRegistration.DynamicDashboard.Contracts.DTOs.DynamicReport;

namespace ATOGRegistration.DynamicDashboard.Services.Interfaces
{
    public interface IDynamicDatasetCompiler
    {
        IQueryable<DynamicFactRow> BuildQuery(
            IServiceProvider serviceProvider,
            DatasetDefinitionViewModel dataset);

        Task<IQueryable<DynamicFactRow>> BuildScopedQueryAsync(
            IServiceProvider serviceProvider,
            DatasetDefinitionViewModel dataset,
            IReadOnlyCollection<string>? requiredSlots = null,
            CancellationToken cancellationToken = default);

        void InvalidateCache(string datasetKey);
    }
}
