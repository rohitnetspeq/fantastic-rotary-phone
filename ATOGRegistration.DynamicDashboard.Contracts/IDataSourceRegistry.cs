using ATOGRegistration.DynamicDashboard.Contracts.ViewModels.Report;

namespace ATOGRegistration.DynamicDashboard.Contracts
{
    public interface IDataSourceRegistry
    {
        // Existing 2-parameter GetQuery (kept for full backward compatibility)
        IQueryable<TFact> GetQuery<TFact>(IServiceProvider serviceProvider, string datasetKey)
            where TFact : class, IFactRow;

        // Request-aware GetQuery so Stored Procedures receive active UI filters & search terms
        IQueryable<TFact> GetQuery<TFact>(
            IServiceProvider serviceProvider,
            string datasetKey,
            MatrixExecutionRequest? request)
            where TFact : class, IFactRow
            => GetQuery<TFact>(serviceProvider, datasetKey);

        IEnumerable<DataSourceDescriptor> GetAvailableDatasets();
        Type GetFactType(string datasetKey);
    }
}