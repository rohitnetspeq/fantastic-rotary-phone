using Microsoft.Extensions.DependencyInjection;
using ATOGRegistration.DynamicDashboard.Contracts;
using ATOGRegistration.DynamicDashboard.Contracts.DTOs.DynamicReport;
using ATOGRegistration.DynamicDashboard.Contracts.ViewModels.Report;
using ATOGRegistration.DynamicDashboard.Reporting;
using ATOGRegistration.DynamicDashboard.Services.Interfaces;

namespace ATOGRegistration.DynamicDashboard.Services
{
	public class ReportExecutionService : IReportExecutionService
	{
		private readonly IReportDefinitionService _definitionService;
		private readonly IDataSourceRegistry _dataSourceRegistry;
		private readonly IServiceScopeFactory _scopeFactory;
		private readonly IDatasetDefinitionService _datasetService;
		private readonly IReportAccessService _reportAccess;

		public ReportExecutionService(
			IReportDefinitionService definitionService,
			IDatasetDefinitionService datasetService,
			IDataSourceRegistry dataSourceRegistry,
			IServiceScopeFactory scopeFactory,
			IReportAccessService reportAccess
		)
		{
			_definitionService = definitionService;
			_datasetService = datasetService;
			_dataSourceRegistry = dataSourceRegistry;
			_scopeFactory = scopeFactory;
			_reportAccess = reportAccess;
		}

		public async Task<ReportViewModel?> GetReportAsync(long reportID, CancellationToken cancellationToken = default)
		{
			var def = await _definitionService.GetByIDAsync(reportID, cancellationToken);
			if (def == null || !def.IsActive)
				return null;
			if (!await _reportAccess.HasAccessAsync(reportID, cancellationToken))
				return null;

			return new ReportViewModel
			{
				ReportID = def.ReportID ?? reportID,
				ReportKey = def.ReportKey,
				Name = def.Name,
				Description = def.Description,
				DataProviderKey = def.DatasetName ?? string.Empty,
				DataProviderUrl = def.DatasetKey ?? string.Empty,
				TableConfiguration = def.TableConfiguration,
				AggregationConfiguration = def.AggregationConfiguration,
				SummaryConfiguration = def.SummaryConfiguration,
			};
		}

		public Task<object> ExecuteReportAsync(
			long reportID,
			MatrixExecutionRequest? request = null,
			CancellationToken cancellationToken = default
		)
		{
			return ExecuteInternalAsync(reportID, request, forceMatrix: false, cancellationToken);
		}

		public async Task<MatrixReportOutputResult> ExecuteMatrixReportAsync(
			long reportID,
			MatrixExecutionRequest? request = null,
			CancellationToken cancellationToken = default
		)
		{
			var result = await ExecuteInternalAsync(reportID, request, forceMatrix: true, cancellationToken);
			return (MatrixReportOutputResult)result;
		}

		public Task<object> ExecutePreviewAsync(
			ReportPreviewRequest request,
			CancellationToken cancellationToken = default
		)
		{
			if (request == null)
				throw new ArgumentNullException(nameof(request));

			if (request.DatasetDefinitionID <= 0)
				throw new ArgumentException("A valid dataset must be selected before previewing.", nameof(request));

			var previewDefinition = new ReportDefinitionViewModel
			{
				ReportKey = string.IsNullOrWhiteSpace(request.ReportKey) ? "preview" : request.ReportKey.Trim(),
				Name = string.IsNullOrWhiteSpace(request.ReportName) ? "Report Preview" : request.ReportName.Trim(),
				DatasetDefinitionID = request.DatasetDefinitionID,
				TableConfiguration = request.TableConfiguration ?? new ReportTableConfiguration(),
				AggregationConfiguration = request.AggregationConfiguration,
				SummaryConfiguration = request.SummaryConfiguration,
				IsActive = true,
			};

			var executionRequest = new MatrixExecutionRequest
			{
				Query = request.Query,
				Filters = request.Filters,
				DrillThroughFilters = request.DrillThroughFilters,
				DrillThroughDateGrains = request.DrillThroughDateGrains,
			};

			return ExecuteDefinitionCoreAsync(
				definition: previewDefinition,
				datasetIdOverride: request.DatasetDefinitionID,
				request: executionRequest,
				forceMatrix: false,
				cancellationToken: cancellationToken
			);
		}

		private async Task<object> ExecuteInternalAsync(
			long reportID,
			MatrixExecutionRequest? request,
			bool forceMatrix,
			CancellationToken cancellationToken
		)
		{
			var definition = await _definitionService.GetByIDAsync(reportID, cancellationToken);
			if (definition == null || !definition.IsActive)
				throw new KeyNotFoundException($"Report '{reportID}' not found or inactive.");
			if (!await _reportAccess.HasAccessAsync(reportID, cancellationToken))
				throw new KeyNotFoundException($"Report '{reportID}' not found or you do not have access.");

			return await ExecuteDefinitionCoreAsync(
				definition: definition,
				datasetIdOverride: null,
				request: request,
				forceMatrix: forceMatrix,
				cancellationToken: cancellationToken
			);
		}

		private async Task<object> ExecuteDefinitionCoreAsync(
			ReportDefinitionViewModel definition,
			long? datasetIdOverride,
			MatrixExecutionRequest? request,
			bool forceMatrix,
			CancellationToken cancellationToken
		)
		{
			var dataset = datasetIdOverride.HasValue && datasetIdOverride.Value > 0
				? await _datasetService.GetByIdAsync(datasetIdOverride.Value, cancellationToken)
				: (!string.IsNullOrWhiteSpace(definition.DatasetKey)
					? await _datasetService.GetByKeyAsync(definition.DatasetKey, cancellationToken)
					: throw new InvalidOperationException("Report does not specify a valid DatasetKey."));

			if (dataset == null)
				throw new KeyNotFoundException(
					datasetIdOverride.HasValue
						? $"Dataset '{datasetIdOverride.Value}' not found."
						: $"Dataset '{definition.DatasetKey}' not found."
				);

			string datasetKey = !string.IsNullOrWhiteSpace(dataset.DatasetKey)
				? dataset.DatasetKey
				: throw new InvalidOperationException("Dataset does not specify a valid DatasetKey.");

			var translator = new DatasetSlotTranslator(dataset.Fields);
			var slotTableConfig = translator.TranslateTableConfig(definition.TableConfiguration);
			var slotAggConfig = translator.TranslateAggregationConfig(definition.AggregationConfiguration);
			var slotFilters = translator.TranslateFilters(request?.Filters) ?? new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
			var slotQuery = translator.TranslateQuery(request?.Query);

			using var scope = _scopeFactory.CreateScope();
			var scopedProvider = scope.ServiceProvider;

			var query = _dataSourceRegistry.GetQuery<DynamicFactRow>(scopedProvider, datasetKey, request);

			// Drill-through returns ungrouped raw records matching the clicked cell's dimensions.
			if (request?.DrillThroughFilters is { Count: > 0 })
			{
				var drillConfiguration = definition.TableConfiguration?.DrillThroughConfiguration;
				bool isLegacyConfiguration = drillConfiguration == null;
				bool drillThroughEnabled = drillConfiguration?.Enabled ?? definition.TableConfiguration?.EnableDrillThrough ?? false;

				if (!drillThroughEnabled)
					throw new InvalidOperationException("Drill-through is disabled for this report.");

				var drillFilters = translator.TranslateFilters(request.DrillThroughFilters) ?? new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
				foreach (var (slot, val) in drillFilters)
				{
					string grain = string.Empty;
					if (request.DrillThroughDateGrains != null)
					{
						var matchKey = request.DrillThroughDateGrains.Keys.FirstOrDefault(k =>
							string.Equals(translator.ToSlot(k), slot, StringComparison.OrdinalIgnoreCase)
						);
						if (matchKey != null)
							grain = request.DrillThroughDateGrains[matchKey];
					}

					slotFilters[slot] = ConvertDateBucketFilterIfNeeded(val, grain);
				}

				slotTableConfig.RenderMode = "flat";
				slotTableConfig.GroupBy = [];
				slotTableConfig.MetricColumns = [];
				slotTableConfig.Matrix = null;

				if (isLegacyConfiguration)
				{
					slotTableConfig.Columns = dataset
						.Fields.Where(f => !string.IsNullOrWhiteSpace(f.Key) && !string.IsNullOrWhiteSpace(f.SlotName))
						.Select(f => new TableColumnConfiguration
						{
							Key = f.SlotName,
							Label = f.Label,
							Visible = true,
							Sortable = true,
						})
						.ToList();
				}
				else
				{
					var configuredColumns = (drillConfiguration!.Columns ?? []).Where(c => c != null && c.Visible).ToList();

					var resolvedColumns = new List<TableColumnConfiguration>();
					foreach (var column in configuredColumns)
					{
						var field = dataset.Fields.FirstOrDefault(f =>
							!string.IsNullOrWhiteSpace(f.Key)
							&& string.Equals(f.Key.Trim(), column.Key?.Trim(), StringComparison.OrdinalIgnoreCase)
							&& !string.IsNullOrWhiteSpace(f.SlotName)
						);

						if (field == null)
							throw new InvalidOperationException(
								$"Drill-through column '{column.Key}' does not exist in dataset '{datasetKey}'."
							);

						resolvedColumns.Add(
							new TableColumnConfiguration
							{
								Key = translator.ToSlot(field.Key),
								Label = string.IsNullOrWhiteSpace(column.Label) ? field.Label : column.Label,
								Visible = true,
								Sortable = column.Sortable,
								FormatString = column.FormatString,
								ConditionalFormats = column.ConditionalFormats,
							}
						);
					}

					if (resolvedColumns.Count == 0)
						throw new InvalidOperationException("Drill-through is enabled, but no visible columns have been configured.");

					slotTableConfig.Columns = resolvedColumns
						.GroupBy(c => c.Key, StringComparer.OrdinalIgnoreCase)
						.Select(g => g.First())
						.ToList();

					slotTableConfig.PageSize = drillConfiguration.PageSize > 0 ? drillConfiguration.PageSize : 15;
					slotTableConfig.ShowPagination = drillConfiguration.ShowPagination;
					slotTableConfig.ShowSearch = drillConfiguration.ShowSearch;
				}

				var drillResult = await MatrixReportEngine.ExecuteFlatAsync(
					query,
					definition.ReportKey,
					definition.Name,
					slotTableConfig,
					null,
					slotFilters,
					slotQuery,
					cancellationToken,
					projectConfiguredColumnsOnly: true
				);

				translator.RestoreFlatResultKeys(drillResult);
				return drillResult;
			}

			bool isMatrix =
				forceMatrix || string.Equals(definition.TableConfiguration?.RenderMode, "matrix", StringComparison.OrdinalIgnoreCase);

			if (isMatrix)
			{
				var matrixResult = await MatrixReportEngine.ExecuteAsync(
					query,
					definition.ReportKey,
					definition.Name,
					slotTableConfig,
					slotAggConfig,
					slotFilters,
					slotQuery,
					cancellationToken
				);

				translator.RestoreMatrixResultKeys(matrixResult);
				return matrixResult;
			}
			else
			{
				var flatResult = await MatrixReportEngine.ExecuteFlatAsync(
					query,
					definition.ReportKey,
					definition.Name,
					slotTableConfig,
					slotAggConfig,
					slotFilters,
					slotQuery,
					cancellationToken
				);

				translator.RestoreFlatResultKeys(flatResult);
				return flatResult;
			}
		}

		private static object? ConvertDateBucketFilterIfNeeded(object? rawVal, string? grain)
		{
			string str = rawVal?.ToString()?.Trim() ?? string.Empty;
			if (string.IsNullOrEmpty(str) || string.Equals(str, "Unknown", StringComparison.OrdinalIgnoreCase))
				return rawVal;

			switch ((grain ?? string.Empty).Trim().ToLowerInvariant())
			{
				case "year" when int.TryParse(str, out int yr):
					return new Dictionary<string, object?> { ["from"] = $"{yr:D4}-01-01", ["to"] = $"{yr:D4}-12-31" };

				case "month" when str.Length == 7 && int.TryParse(str[..4], out int mYr) && int.TryParse(str[5..7], out int mo):
					int lastDay = DateTime.DaysInMonth(mYr, mo);
					return new Dictionary<string, object?> { ["from"] = $"{mYr:D4}-{mo:D2}-01", ["to"] = $"{mYr:D4}-{mo:D2}-{lastDay:D2}" };

				case "quarter"
					when str.Length == 7
						&& str[4..6].Equals("-Q", StringComparison.OrdinalIgnoreCase)
						&& int.TryParse(str[..4], out int qYr)
						&& int.TryParse(str[6..7], out int q):
					int startMonth = (q - 1) * 3 + 1;
					int endMonth = startMonth + 2;
					return new Dictionary<string, object?>
					{
						["from"] = $"{qYr:D4}-{startMonth:D2}-01",
						["to"] = $"{qYr:D4}-{endMonth:D2}-{DateTime.DaysInMonth(qYr, endMonth):D2}",
					};

				case "day" when str.Length == 10:
					return new Dictionary<string, object?> { ["from"] = str, ["to"] = str };

				default:
					return rawVal;
			}
		}
	}
}
