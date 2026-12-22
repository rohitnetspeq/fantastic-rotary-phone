using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ATOGRegistration.DynamicDashboard.Contracts;
using ATOGRegistration.DynamicDashboard.Contracts.DTOs.DynamicReport;
using ATOGRegistration.DynamicDashboard.Data;
using ATOGRegistration.DynamicDashboard.Services.Interfaces;

namespace ATOGRegistration.DynamicDashboard.Services
{
	internal sealed class DynamicDataSourceRegistry : IDataSourceRegistry
	{
		private static readonly JsonSerializerOptions JsonOpts = new(JsonSerializerDefaults.Web);

		private readonly IServiceScopeFactory _scopeFactory;
		private readonly IDynamicDatasetCompiler _compiler;

		public DynamicDataSourceRegistry(IServiceScopeFactory scopeFactory, IDynamicDatasetCompiler compiler)
		{
			_scopeFactory = scopeFactory;
			_compiler = compiler;
		}

		public IQueryable<TFact> GetQuery<TFact>(IServiceProvider serviceProvider, string datasetKey)
			where TFact : class, IFactRow
		{
			if (typeof(TFact) != typeof(DynamicFactRow))
				throw new NotSupportedException($"DynamicDataSourceRegistry only supports '{nameof(DynamicFactRow)}'.");

			var db = serviceProvider.GetRequiredService<DynamicDashboardDbContext>();
			var normalizedKey = datasetKey.Trim();

			var entity =
				db.Datasets.AsNoTracking().FirstOrDefault(x => x.DatasetKey == normalizedKey && x.IsActive)
				?? throw new InvalidOperationException($"Dynamic dataset '{datasetKey}' was not found or is inactive.");

			var vm = new DatasetDefinitionViewModel
			{
				DatasetDefinitionID = entity.DatasetDefinitionID,
				DatasetKey = entity.DatasetKey,
				DisplayName = entity.Name,
				Description = entity.Description,
				DomainRootKey = entity.DomainRootKey,
				Joins = string.IsNullOrWhiteSpace(entity.JoinsConfiguration)
					? new()
					: JsonSerializer.Deserialize<List<DatasetJoinDefinition>>(entity.JoinsConfiguration, JsonOpts) ?? new(),
				Fields = JsonSerializer.Deserialize<List<DatasetFieldMapping>>(entity.FieldsConfiguration, JsonOpts) ?? new(),
				BaseFilters = string.IsNullOrWhiteSpace(entity.BaseFiltersConfiguration)
					? new()
					: JsonSerializer.Deserialize<List<DatasetBaseFilter>>(entity.BaseFiltersConfiguration, JsonOpts) ?? new(),
				IsActive = entity.IsActive,
				UpdatedOn = entity.TransDate,
			};

			return (IQueryable<TFact>)_compiler.BuildQuery(serviceProvider, vm);
		}

		public IEnumerable<DataSourceDescriptor> GetAvailableDatasets()
		{
			using var scope = _scopeFactory.CreateScope();
			var db = scope.ServiceProvider.GetRequiredService<DynamicDashboardDbContext>();

			var datasets = db.Datasets.AsNoTracking().Where(x => x.IsActive).OrderBy(x => x.Name).ToList();

			var result = new List<DataSourceDescriptor>(datasets.Count);
			foreach (var ds in datasets)
			{
				var fields = JsonSerializer.Deserialize<List<DatasetFieldMapping>>(ds.FieldsConfiguration, JsonOpts) ?? new();

				result.Add(
					new DataSourceDescriptor
					{
						DatasetKey = ds.DatasetKey,
						DisplayName = ds.Name,
						AvailableDimensions = fields
							.Where(f => !string.Equals(f.Role, "Metric", StringComparison.OrdinalIgnoreCase))
							.Select(f => f.Key)
							.ToList(),
						AvailableMetrics = fields
							.Where(f => string.Equals(f.Role, "Metric", StringComparison.OrdinalIgnoreCase))
							.Select(f => f.Key)
							.ToList(),
					}
				);
			}

			return result;
		}

		public Type GetFactType(string datasetKey) => typeof(DynamicFactRow);
	}
}
