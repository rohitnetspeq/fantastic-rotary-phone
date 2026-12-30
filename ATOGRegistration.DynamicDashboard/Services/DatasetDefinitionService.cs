using System.Linq.Expressions;
using System.Reflection;
using System.Collections;
using System.Text;
using System.Text.RegularExpressions;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using ATOGRegistration.DynamicDashboard.Contracts;
using ATOGRegistration.DynamicDashboard.Contracts.DTOs.DynamicReport;
using ATOGRegistration.DynamicDashboard.Data;
using ATOGRegistration.DynamicDashboard.Data.Entities;
using ATOGRegistration.DynamicDashboard.Reporting;
using ATOGRegistration.DynamicDashboard.Services.Interfaces;

namespace ATOGRegistration.DynamicDashboard.Services;

internal sealed class DatasetDefinitionService : IDatasetDefinitionService
{
	private static readonly JsonSerializerOptions JsonOpts = new(JsonSerializerDefaults.Web);

	private readonly DynamicDashboardDbContext _db;
	private readonly IDomainCatalogRegistry _catalog;
	private readonly IServiceProvider _serviceProvider;
	private readonly IDynamicDatasetCompiler _compiler;

	public DatasetDefinitionService(
		DynamicDashboardDbContext db,
		IDomainCatalogRegistry catalog,
		IServiceProvider serviceProvider,
		IDynamicDatasetCompiler compiler
	)
	{
		_db = db;
		_catalog = catalog;
		_serviceProvider = serviceProvider;
		_compiler = compiler;
	}

	public async Task<List<DatasetDefinitionViewModel>> GetAllAsync(CancellationToken ct = default)
	{
		var entities = await _db.Datasets.AsNoTracking().OrderBy(x => x.Name).ToListAsync(ct);

		return entities.Select(MapToViewModel).ToList();
	}

	public async Task<List<ActiveDatasetDescriptorDto>> GetActiveDescriptorsAsync(CancellationToken ct = default)
	{
		var datasets = await GetAllAsync(ct);
		return datasets.Where(dataset => dataset.IsActive).Select(dataset => new ActiveDatasetDescriptorDto
		{
			DatasetDefinitionID = dataset.DatasetDefinitionID,
			DatasetKey = dataset.DatasetKey,
			DisplayName = dataset.DisplayName,
			Description = dataset.Description,
			DomainRootKey = dataset.DomainRootKey,
			AvailableDimensions = dataset.Fields.Where(field => !string.Equals(field.Role, "Metric", StringComparison.OrdinalIgnoreCase)).Select(MapFieldSummary).ToList(),
			AvailableMetrics = dataset.Fields.Where(field => string.Equals(field.Role, "Metric", StringComparison.OrdinalIgnoreCase)).Select(MapFieldSummary).ToList()
		}).ToList();
	}

	public List<DomainRootSummaryDto> GetDomainRoots() => _catalog.GetRegisteredRoots(_serviceProvider).Select(root => new DomainRootSummaryDto
	{
		RootKey = root.RootKey,
		ModuleName = root.ModuleName,
		EntityName = root.EntityName,
		DisplayName = root.DisplayName,
		SchemaName = root.SchemaName,
		TableName = root.TableName,
		FieldCount = root.AvailableFields.Count
	}).ToList();

	public DomainRootFieldsDto GetDomainRootFields(string rootKey)
	{
		if (string.IsNullOrWhiteSpace(rootKey)) throw new DatasetDefinitionServiceException("RootKey is required.");
		try
		{
			var descriptor = _catalog.GetRootDescriptor(_serviceProvider, rootKey);
			return new DomainRootFieldsDto
			{
				RootKey = descriptor.RootKey,
				ModuleName = descriptor.ModuleName,
				EntityName = descriptor.EntityName,
				DisplayName = descriptor.DisplayName,
				SchemaName = descriptor.SchemaName,
				TableName = descriptor.TableName,
				AvailableFields = descriptor.AvailableFields
			};
		}
		catch (Exception ex) { throw new DatasetDefinitionServiceException(ex.Message, 404, ex); }
	}

	public async Task<List<JsonSchemaSampleRowDto>> GetJsonSchemaSamplesAsync(string rootKey, string sourcePath, CancellationToken ct = default)
	{
		if (!TryGetJsonColumn(rootKey, sourcePath, out var entityType, out var jsonProperty, out var error)) throw new DatasetDefinitionServiceException(error);
		try
		{
			var query = BuildNonNullStringQuery(_catalog.CreateRootQuery(_serviceProvider, rootKey), entityType, jsonProperty);
			var primaryKeyNames = _catalog.GetRootPrimaryKeyPropertyNames(_serviceProvider, rootKey);
			if (primaryKeyNames.Count == 0) throw new DatasetDefinitionServiceException("The selected table has no usable primary key.");
			var rows = await ToObjectListAsync(query, entityType, ct);
			return rows.Select(entity =>
			{
				var key = primaryKeyNames.ToDictionary(name => name, name => entityType.GetProperty(name)!.GetValue(entity));
				var display = FindDisplayValue(entity, entityType, primaryKeyNames, jsonProperty.Name);
				var keyLabel = string.Join(", ", key.Select(pair => $"{pair.Key}: {pair.Value}"));
				return new JsonSchemaSampleRowDto { RowToken = EncodeRowKey(key), Label = string.IsNullOrWhiteSpace(display) ? keyLabel : $"{display} ({keyLabel})" };
			}).ToList();
		}
		catch (DatasetDefinitionServiceException) { throw; }
		catch (Exception ex) { throw new DatasetDefinitionServiceException($"Unable to fetch sample rows: {ex.GetBaseException().Message}", 400, ex); }
	}

	public async Task<List<JsonSchemaDiscoveredFieldDto>> DiscoverJsonSchemaFieldsAsync(JsonSchemaDiscoveryRequestDto request, CancellationToken ct = default)
	{
		if (request == null) throw new DatasetDefinitionServiceException("A discovery request is required.");
		if (!TryGetJsonColumn(request.RootKey, request.SourcePath, out var entityType, out var jsonProperty, out var error)) throw new DatasetDefinitionServiceException(error);
		if (string.IsNullOrWhiteSpace(request.RowToken)) throw new DatasetDefinitionServiceException("A sample row must be selected.");
		try
		{
			var keyNames = _catalog.GetRootPrimaryKeyPropertyNames(_serviceProvider, request.RootKey);
			var predicate = BuildPrimaryKeyPredicate(entityType, keyNames, request.RowToken);
			if (predicate == null) throw new DatasetDefinitionServiceException("The selected sample row is invalid.");
			var query = ApplyPredicate(_catalog.CreateRootQuery(_serviceProvider, request.RootKey), entityType, predicate);
			var rows = await ToObjectListAsync(query, entityType, ct);
			var json = rows.FirstOrDefault() is { } row ? jsonProperty.GetValue(row) as string : null;
			if (string.IsNullOrWhiteSpace(json)) throw new DatasetDefinitionServiceException("The selected row has no JSON schema value.", 404);
			using var document = JsonDocument.Parse(json);
			return LooksLikeSurveyJsSchema(document.RootElement) ? DiscoverSurveyFields(document.RootElement) : DiscoverDataFields(document.RootElement);
		}
		catch (DatasetDefinitionServiceException) { throw; }
		catch (JsonException ex) { throw new DatasetDefinitionServiceException("The selected row does not contain valid JSON.", 400, ex); }
		catch (Exception ex) { throw new DatasetDefinitionServiceException($"Unable to discover form fields: {ex.GetBaseException().Message}", 400, ex); }
	}

	private static DatasetFieldSummaryDto MapFieldSummary(DatasetFieldMapping field) => new()
	{
		Key = field.Key,
		Label = field.Label,
		DataType = field.DataType,
		Role = field.Role
	};

	public async Task<DatasetDefinitionViewModel?> GetByIdAsync(long id, CancellationToken ct = default)
	{
		var entity = await _db.Datasets.AsNoTracking().FirstOrDefaultAsync(x => x.DatasetDefinitionID == id, ct);

		return entity == null ? null : MapToViewModel(entity);
	}

	public async Task<DatasetDefinitionViewModel?> GetByKeyAsync(string datasetKey, CancellationToken ct = default)
	{
		if (string.IsNullOrWhiteSpace(datasetKey))
			return null;

		var normalized = datasetKey.Trim();
		var entity = await _db.Datasets.AsNoTracking().FirstOrDefaultAsync(x => x.DatasetKey == normalized, ct);

		return entity == null ? null : MapToViewModel(entity);
	}

	public async Task<DatasetDefinitionViewModel> SaveAsync(
		DatasetDefinitionViewModel model,
		string? updatedBy = null,
		CancellationToken ct = default
	)
	{
		ArgumentNullException.ThrowIfNull(model);

		string datasetKey = (model.DatasetKey ?? string.Empty).Trim();
		string name = (model.DisplayName ?? string.Empty).Trim();
		string rootKey = (model.DomainRootKey ?? string.Empty).Trim();

		if (string.IsNullOrWhiteSpace(datasetKey))
			throw new InvalidOperationException("Dataset Key is required.");
		if (string.IsNullOrWhiteSpace(name))
			throw new InvalidOperationException("Dataset Name is required.");
		if (string.IsNullOrWhiteSpace(rootKey))
			throw new InvalidOperationException("Domain Root is required.");
		if (model.Fields == null || model.Fields.Count == 0)
			throw new InvalidOperationException("At least one field must be selected for the dataset.");

		var rootDescriptor = _catalog.GetRootDescriptor(_serviceProvider, rootKey);
		var validPaths = rootDescriptor.AvailableFields.Select(f => f.SourcePath).ToHashSet(StringComparer.OrdinalIgnoreCase);

		var joinMap = ValidateAndNormalizeJoins(model.Joins, rootDescriptor, validPaths);
		var assignedFields = AssignSlotsAndValidate(model.Fields, validPaths, joinMap);

		foreach (var bf in model.BaseFilters ?? Enumerable.Empty<DatasetBaseFilter>())
		{
			if (string.IsNullOrWhiteSpace(bf.SourcePath) || !validPaths.Contains(bf.SourcePath.Trim()))
				throw new InvalidOperationException($"Invalid base filter path '{bf.SourcePath}' for root '{rootKey}'.");
		}

		var normalizedJoins = joinMap.Values.ToList();
		var normalizedFilters = model.BaseFilters ?? new();

		// Dry-run compile + SQL execution check (Take(1)) before persisting
		await ValidateQueryExecutionAsync(
			new DatasetDefinitionViewModel
			{
				DatasetKey = $"__validate_{Guid.NewGuid():N}",
				DisplayName = name,
				DomainRootKey = rootKey,
				Joins = normalizedJoins,
				Fields = assignedFields,
				BaseFilters = normalizedFilters,
				UpdatedOn = DateTime.UtcNow,
			},
			ct
		);

		long currentId = model.DatasetDefinitionID ?? 0;
		bool duplicateKey = await _db.Datasets.AnyAsync(x => x.DatasetKey == datasetKey && x.DatasetDefinitionID != currentId, ct);

		if (duplicateKey)
			throw new InvalidOperationException($"A dataset with key '{datasetKey}' already exists.");

		DatasetDefinition entity;
		if (currentId > 0)
		{
			entity =
				await _db.Datasets.FirstOrDefaultAsync(x => x.DatasetDefinitionID == currentId, ct)
				?? throw new InvalidOperationException("Dataset definition not found.");
		}
		else
		{
			entity = new DatasetDefinition();
			_db.Datasets.Add(entity);
		}

		entity.DatasetKey = datasetKey;
		entity.Name = name;
		entity.Description = string.IsNullOrWhiteSpace(model.Description) ? null : model.Description.Trim();
		entity.DomainRootKey = rootKey;
		entity.FieldsConfiguration = JsonSerializer.Serialize(assignedFields, JsonOpts);
		entity.BaseFiltersConfiguration = normalizedFilters.Count > 0 ? JsonSerializer.Serialize(normalizedFilters, JsonOpts) : null;
		entity.JoinsConfiguration = normalizedJoins.Count > 0 ? JsonSerializer.Serialize(normalizedJoins, JsonOpts) : null;
		entity.IsActive = model.IsActive;
		entity.TransDate = DateTime.UtcNow;
		entity.LastUpdatedBy = updatedBy;

		await _db.SaveChangesAsync(ct);

		// Evict any cached expression trees for an updated dataset key
		_compiler.InvalidateCache(datasetKey);

		return MapToViewModel(entity);
	}

	public async Task SetActiveAsync(long id, bool isActive, string? updatedBy = null, CancellationToken ct = default)
	{
		var entity =
			await _db.Datasets.FirstOrDefaultAsync(x => x.DatasetDefinitionID == id, ct)
			?? throw new InvalidOperationException("Dataset definition not found.");

		entity.IsActive = isActive;
		entity.TransDate = DateTime.UtcNow;
		entity.LastUpdatedBy = updatedBy;
		await _db.SaveChangesAsync(ct);
	}

	public async Task DeleteAsync(long id, CancellationToken ct = default)
	{
		var entity =
			await _db.Datasets.FirstOrDefaultAsync(x => x.DatasetDefinitionID == id, ct)
			?? throw new InvalidOperationException("Dataset definition not found.");

		bool inUse = await _db.Reports.AnyAsync(r => r.DatasetDefinitionID == id, ct);
		if (inUse)
			throw new InvalidOperationException("Cannot delete this dataset because one or more reports are currently using it.");

		_db.Datasets.Remove(entity);
		await _db.SaveChangesAsync(ct);
	}

	public async Task<List<Dictionary<string, object?>>> PreviewAsync(
		DatasetDefinitionViewModel model,
		int maxRows = 10,
		CancellationToken ct = default
	)
	{
		ArgumentNullException.ThrowIfNull(model);

		string rootKey = (model.DomainRootKey ?? string.Empty).Trim();
		if (string.IsNullOrWhiteSpace(rootKey))
			throw new InvalidOperationException("Domain Root is required for preview.");
		if (model.Fields == null || model.Fields.Count == 0)
			throw new InvalidOperationException("At least one field must be selected for preview.");

		var rootDescriptor = _catalog.GetRootDescriptor(_serviceProvider, rootKey);
		var validPaths = rootDescriptor.AvailableFields.Select(f => f.SourcePath).ToHashSet(StringComparer.OrdinalIgnoreCase);
		var joinMap = ValidateAndNormalizeJoins(model.Joins, rootDescriptor, validPaths);

		var assignedFields = AssignSlotsAndValidate(model.Fields, validPaths, joinMap);

		foreach (var bf in model.BaseFilters ?? Enumerable.Empty<DatasetBaseFilter>())
		{
			if (string.IsNullOrWhiteSpace(bf.SourcePath) || !validPaths.Contains(bf.SourcePath.Trim()))
				throw new InvalidOperationException($"Invalid base filter path '{bf.SourcePath}' for root '{rootKey}'.");
		}

		var previewModel = new DatasetDefinitionViewModel
		{
			DatasetKey = $"__preview_{Guid.NewGuid():N}",
			DisplayName = model.DisplayName,
			DomainRootKey = rootKey,
			Joins = joinMap.Values.ToList(),
			Fields = assignedFields,
			BaseFilters = model.BaseFilters ?? new(),
			UpdatedOn = DateTime.UtcNow,
		};

		var query = await _compiler.BuildScopedQueryAsync(_serviceProvider, previewModel, cancellationToken: ct);
		var sampleSlotRows = await query.Take(Math.Clamp(maxRows, 1, 50)).ToListAsync(ct);

		return sampleSlotRows
			.Select(slotRow =>
			{
				var dict = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
				foreach (var f in assignedFields)
				{
					var prop = typeof(DynamicFactRow).GetProperty(f.SlotName);
					dict[f.Key] = prop?.GetValue(slotRow);
				}
				return dict;
			})
			.ToList();
	}

	public async Task<List<string>> GetFilterOptionsAsync(
		string datasetKey,
		string fieldKey,
		Dictionary<string, object?>? parentFilters = null,
		CancellationToken ct = default
	)
	{
		if (string.IsNullOrWhiteSpace(datasetKey))
			throw new InvalidOperationException("DatasetKey is required.");
		if (string.IsNullOrWhiteSpace(fieldKey))
			throw new InvalidOperationException("FieldKey is required.");

		var dataset =
			await GetByKeyAsync(datasetKey, ct)
			?? throw new InvalidOperationException($"Dataset '{datasetKey}' was not found or is inactive.");

		if (!dataset.IsActive)
			throw new InvalidOperationException($"Dataset '{datasetKey}' is inactive.");

		var translator = new DatasetSlotTranslator(dataset.Fields);
		string slotName = translator.ToSlot(fieldKey);

		var props = SqlQueryEngine.GetPropertyMap<DynamicFactRow>();
		if (!props.TryGetValue(slotName, out var targetProp))
			throw new InvalidOperationException($"Field '{fieldKey}' does not exist in dataset '{datasetKey}'.");

		var query = await _compiler.BuildScopedQueryAsync(_serviceProvider, dataset, cancellationToken: ct);

		// Apply cascading parent filters (e.g., DistrictName -> BlockName)
		if (parentFilters is { Count: > 0 })
		{
			var translatedParents = translator.TranslateFilters(parentFilters);
			query = SqlQueryEngine.ApplyFilters(query, props, translatedParents);
		}

		var param = Expression.Parameter(typeof(DynamicFactRow), "x");
		var member = Expression.Property(param, targetProp);

		// Ensure projection evaluates cleanly to string in SQL
		Expression stringExpr =
			targetProp.PropertyType == typeof(string)
				? member
				: Expression.Call(member, typeof(object).GetMethod(nameof(object.ToString))!);

		var selector = Expression.Lambda<Func<DynamicFactRow, string?>>(stringExpr, param);

		var rawValues = await query.Select(selector).Where(v => v != null && v != "").Distinct().OrderBy(v => v).Take(500).ToListAsync(ct);

		return rawValues!.Select(v => v!.Trim()).Where(v => v.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
	}

	private List<DatasetFieldMapping> AssignSlotsAndValidate(
		List<DatasetFieldMapping> rawFields,
		HashSet<string> validPaths,
		Dictionary<string, DatasetJoinDefinition> joinMap
	)
	{
		var seenKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		var result = new List<DatasetFieldMapping>(rawFields.Count);

		int dimSlot = 0;
		int metricSlot = 0;
		int dateSlot = 0;

		foreach (var f in rawFields)
		{
			string key = (f.Key ?? string.Empty).Trim();
			string path = (f.SourcePath ?? string.Empty).Trim();
			var exprKind = f.ExpressionKind;
			string? formula = string.IsNullOrWhiteSpace(f.Formula) ? null : f.Formula.Trim();

			if (string.IsNullOrWhiteSpace(key))
				throw new InvalidOperationException("Every dataset field must have a non-empty Key.");
			if (!seenKeys.Add(key))
				throw new InvalidOperationException($"Duplicate dataset field key '{key}'.");

			DatasetAggregateFunction? aggregateFn = null;
			string? lookupEntityKey = null;
			string? lookupKeyProp = null;
			string? lookupDisplayProp = null;

			if (exprKind == DatasetExpressionKind.RowFormula)
			{
				if (string.IsNullOrWhiteSpace(formula))
					throw new InvalidOperationException($"Calculated field '{key}' must specify a non-empty Formula.");

				_ = DatasetFormulaEngine.ExtractReferencedKeys(formula);
				path = "$formula";
			}
			else
			{
				if (!validPaths.Contains(path))
					throw new InvalidOperationException($"Field '{key}' references unknown source path '{path}'.");

				aggregateFn = f.AggregateFunction;
				int dotIndex = path.IndexOf('.');
				if (dotIndex > 0)
				{
					string prefix = path[..dotIndex];
					if (joinMap.TryGetValue(prefix, out var joinDef) && joinDef.JoinType == DatasetJoinType.LeftAggregate)
					{
						if (aggregateFn == null)
						{
							if (path.EndsWith(".$const:1", StringComparison.OrdinalIgnoreCase))
								aggregateFn = DatasetAggregateFunction.Count;
							else
								throw new InvalidOperationException(
									$"Field '{key}' references LeftAggregate join '{prefix}' and must specify an AggregateFunction (e.g., Sum, Count, Average, Min, Max)."
								);
						}
					}
					else if (aggregateFn != null)
					{
						throw new InvalidOperationException(
							$"Field '{key}' specifies AggregateFunction '{aggregateFn}', which is only valid on LeftAggregate joins."
						);
					}
				}
				else if (aggregateFn != null)
				{
					throw new InvalidOperationException(
						$"Field '{key}' specifies AggregateFunction '{aggregateFn}', which is only valid on LeftAggregate joins."
					);
				}

				lookupEntityKey = string.IsNullOrWhiteSpace(f.LookupEntityKey) ? null : f.LookupEntityKey.Trim();
				lookupKeyProp = string.IsNullOrWhiteSpace(f.LookupKeyProperty) ? null : f.LookupKeyProperty.Trim();
				lookupDisplayProp = string.IsNullOrWhiteSpace(f.LookupDisplayProperty) ? null : f.LookupDisplayProperty.Trim();

				if (lookupEntityKey != null)
				{
					if (string.IsNullOrWhiteSpace(lookupKeyProp) || string.IsNullOrWhiteSpace(lookupDisplayProp))
						throw new InvalidOperationException(
							$"Field '{key}' must specify both LookupKeyProperty and LookupDisplayProperty."
						);

					_ = _catalog.GetRootEntityType(_serviceProvider, lookupEntityKey);
				}
			}

			string role = (f.Role ?? "Dimension").Trim();
			string slotName;

			if (role.Equals("Metric", StringComparison.OrdinalIgnoreCase))
			{
				if (metricSlot >= 12)
					throw new InvalidOperationException("A dynamic dataset supports up to 12 Metric fields.");
				slotName = $"M{metricSlot++}";
				role = "Metric";
			}
			else if (role.Equals("Date", StringComparison.OrdinalIgnoreCase))
			{
				if (dateSlot >= 4)
					throw new InvalidOperationException("A dynamic dataset supports up to 4 Date fields.");
				slotName = $"DT{dateSlot++}";
				role = "Date";
			}
			else
			{
				if (dimSlot >= 24)
					throw new InvalidOperationException("A dynamic dataset supports up to 24 Dimension fields.");
				slotName = $"D{dimSlot++}";
				role = "Dimension";
			}

			result.Add(
				new DatasetFieldMapping
				{
					Key = key,
					Label = string.IsNullOrWhiteSpace(f.Label) ? key : f.Label.Trim(),
					SourcePath = path,
					JsonPath =
						exprKind == DatasetExpressionKind.None && !string.IsNullOrWhiteSpace(f.JsonPath)
							? NormalizeJsonPath(f.JsonPath)
							: null,
					DataType = string.IsNullOrWhiteSpace(f.DataType) ? "string" : f.DataType.Trim().ToLowerInvariant(),
					Role = role,
					SlotName = slotName,
					AggregateFunction = aggregateFn,
					LookupEntityKey = lookupEntityKey,
					LookupKeyProperty = lookupKeyProp,
					LookupDisplayProperty = lookupDisplayProp,
					ExpressionKind = exprKind,
					Formula = formula,
					FormatString = string.IsNullOrWhiteSpace(f.FormatString) ? null : f.FormatString.Trim(),
				}
			);
		}

		ValidateFormulaReferences(result);
		return result;
	}

	private static string NormalizeJsonPath(string rawPath)
	{
		string trimmed = rawPath.Trim();
		return trimmed.StartsWith("$.", StringComparison.Ordinal) || trimmed.StartsWith("$[", StringComparison.Ordinal)
			? trimmed
			: $"$.{trimmed.TrimStart('$', '.')}";
	}

	private async Task ValidateQueryExecutionAsync(DatasetDefinitionViewModel candidateModel, CancellationToken ct)
	{
		try
		{
			var query = _compiler.BuildQuery(_serviceProvider, candidateModel);
			_ = await query.Take(1).ToListAsync(ct);
		}
		catch (OperationCanceledException) when (ct.IsCancellationRequested)
		{
			throw;
		}
		catch (Exception ex)
		{
			string detail = ex.InnerException?.Message ?? ex.Message;
			throw new InvalidOperationException($"Dataset validation failed during query compilation/execution: {detail}", ex);
		}
	}

	private Dictionary<string, DatasetJoinDefinition> ValidateAndNormalizeJoins(
		List<DatasetJoinDefinition>? rawJoins,
		DomainRootDescriptor rootDescriptor,
		HashSet<string> validPaths
	)
	{
		var joinMap = new Dictionary<string, DatasetJoinDefinition>(StringComparer.OrdinalIgnoreCase);
		if (rawJoins == null || rawJoins.Count == 0)
			return joinMap;

		var rootPropNames = rootDescriptor
			.EntityType.GetProperties(BindingFlags.Public | BindingFlags.Instance)
			.Select(p => p.Name)
			.ToHashSet(StringComparer.OrdinalIgnoreCase);

		foreach (var j in rawJoins)
		{
			string alias = (j.Alias ?? string.Empty).Trim();
			string targetKey = (j.TargetEntityKey ?? string.Empty).Trim();
			string localKey = (j.LocalKeyPath ?? string.Empty).Trim();
			string foreignKey = (j.ForeignKeyPath ?? string.Empty).Trim();

			if (string.IsNullOrWhiteSpace(alias))
				throw new InvalidOperationException("Every dataset join must have a non-empty Alias.");
			if (rootPropNames.Contains(alias))
				throw new InvalidOperationException(
					$"Join alias '{alias}' conflicts with a property on root '{rootDescriptor.EntityName}'."
				);
			if (joinMap.ContainsKey(alias))
				throw new InvalidOperationException($"Duplicate join alias '{alias}'.");
			if (string.IsNullOrWhiteSpace(targetKey))
				throw new InvalidOperationException($"Join '{alias}' must specify TargetEntityKey.");
			if (!validPaths.Contains(localKey))
				throw new InvalidOperationException($"Join '{alias}' references unknown LocalKeyPath '{localKey}'.");

			var targetDescriptor = _catalog.GetRootDescriptor(_serviceProvider, targetKey);
			var targetPaths = targetDescriptor
				.AvailableFields.Where(f => !f.IsComputed)
				.Select(f => f.SourcePath)
				.ToHashSet(StringComparer.OrdinalIgnoreCase);

			if (!targetPaths.Contains(foreignKey))
				throw new InvalidOperationException($"Join '{alias}' references unknown ForeignKeyPath '{foreignKey}' on '{targetKey}'.");

			if (j.JoinType == DatasetJoinType.LeftLatest)
			{
				if (string.IsNullOrWhiteSpace(j.OrderByPath) || !targetPaths.Contains(j.OrderByPath.Trim()))
					throw new InvalidOperationException($"Join '{alias}' (LeftLatest) requires a valid OrderByPath on '{targetKey}'.");
			}

			foreach (var jf in j.Filters ?? Enumerable.Empty<DatasetBaseFilter>())
			{
				if (string.IsNullOrWhiteSpace(jf.SourcePath) || !targetPaths.Contains(jf.SourcePath.Trim()))
					throw new InvalidOperationException(
						$"Join '{alias}' filter references unknown path '{jf.SourcePath}' on '{targetKey}'."
					);
			}

			foreach (var tp in targetPaths)
			{
				validPaths.Add($"{alias}.{tp}");
			}

			if (j.JoinType == DatasetJoinType.LeftAggregate)
			{
				validPaths.Add($"{alias}.$const:1");
			}

			joinMap[alias] = new DatasetJoinDefinition
			{
				Alias = alias,
				TargetEntityKey = targetKey,
				JoinType = j.JoinType,
				LocalKeyPath = localKey,
				ForeignKeyPath = foreignKey,
				OrderByPath = string.IsNullOrWhiteSpace(j.OrderByPath) ? null : j.OrderByPath.Trim(),
				OrderDirection = j.OrderDirection,
				Filters = j.Filters ?? new(),
				FilterLogic = j.FilterLogic,
			};
		}

		return joinMap;
	}

	private static void ValidateFormulaReferences(List<DatasetFieldMapping> fields)
	{
		var byKey = fields.ToDictionary(f => f.Key, StringComparer.OrdinalIgnoreCase);

		foreach (var field in fields.Where(f => f.ExpressionKind == DatasetExpressionKind.RowFormula))
		{
			var refs = DatasetFormulaEngine.ExtractReferencedKeys(field.Formula);
			if (refs.Count == 0)
				throw new InvalidOperationException($"Calculated field '{field.Key}' must reference at least one [FieldKey].");

			foreach (var refKey in refs)
			{
				if (!byKey.ContainsKey(refKey))
					throw new InvalidOperationException($"Calculated field '{field.Key}' references unknown field '[{refKey}]'.");
			}

			var visiting = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
			EnsureNoFormulaCycle(field.Key, byKey, visiting);
		}
	}

	private static void EnsureNoFormulaCycle(string currentKey, Dictionary<string, DatasetFieldMapping> byKey, HashSet<string> visiting)
	{
		if (!visiting.Add(currentKey))
			throw new InvalidOperationException($"Circular formula reference detected involving '{currentKey}'.");

		if (byKey.TryGetValue(currentKey, out var field) && field.ExpressionKind == DatasetExpressionKind.RowFormula)
		{
			foreach (var refKey in DatasetFormulaEngine.ExtractReferencedKeys(field.Formula))
				EnsureNoFormulaCycle(refKey, byKey, visiting);
		}

		visiting.Remove(currentKey);
	}

        private bool TryGetJsonColumn(string rootKey, string sourcePath, out Type entityType, out PropertyInfo property, out string error)
        {
            entityType = typeof(object);
            property = null!;
            error = string.Empty;
            if (string.IsNullOrWhiteSpace(rootKey) || string.IsNullOrWhiteSpace(sourcePath))
            {
                error = "A registered table and JSON column are required.";
                return false;
            }

            try
            {
                var descriptor = _catalog.GetRootDescriptor(_serviceProvider, rootKey);
                entityType = descriptor.EntityType;
                var field = descriptor.AvailableFields.FirstOrDefault(f =>
                    string.Equals(f.SourcePath, sourcePath, StringComparison.OrdinalIgnoreCase)
                    && !f.IsComputed && f.JoinDepth == 0);
                property = entityType.GetProperty(sourcePath, BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase)!;
                if (field == null || property == null || property.PropertyType != typeof(string))
                {
                    error = "Choose a direct string column from the selected registered table.";
                    return false;
                }
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        private IQueryable BuildNonNullStringQuery(IQueryable source, Type entityType, PropertyInfo property)
        {
            var parameter = Expression.Parameter(entityType, "row");
            var member = Expression.Property(parameter, property);
            var predicate = Expression.Lambda(Expression.NotEqual(member, Expression.Constant(null, typeof(string))), parameter);
            var filtered = ApplyPredicate(source, entityType, predicate);
            return ApplyTake(filtered, entityType, 100);
        }

        private static IQueryable ApplyPredicate(IQueryable source, Type entityType, LambdaExpression predicate)
        {
            var where = typeof(Queryable).GetMethods(BindingFlags.Public | BindingFlags.Static)
                .Single(m => m.Name == nameof(Queryable.Where) && m.IsGenericMethodDefinition && m.GetParameters().Length == 2
                    && m.GetParameters()[1].ParameterType.GetGenericArguments()[0].GetGenericArguments().Length == 2)
                .MakeGenericMethod(entityType);
            return source.Provider.CreateQuery(Expression.Call(null, where, source.Expression, Expression.Quote(predicate)));
        }

        private static IQueryable ApplyTake(IQueryable source, Type entityType, int count)
        {
            var take = typeof(Queryable).GetMethods(BindingFlags.Public | BindingFlags.Static)
                .Single(m => m.Name == nameof(Queryable.Take) && m.IsGenericMethodDefinition && m.GetParameters().Length == 2
                    && m.GetParameters()[1].ParameterType == typeof(int))
                .MakeGenericMethod(entityType);
            return source.Provider.CreateQuery(Expression.Call(null, take, source.Expression, Expression.Constant(count)));
        }

        private static async Task<List<object>> ToObjectListAsync(IQueryable source, Type entityType, CancellationToken cancellationToken)
        {
            var toList = typeof(EntityFrameworkQueryableExtensions).GetMethods(BindingFlags.Public | BindingFlags.Static)
                .Single(m => m.Name == nameof(EntityFrameworkQueryableExtensions.ToListAsync)
                    && m.IsGenericMethodDefinition && m.GetParameters().Length == 2)
                .MakeGenericMethod(entityType);
            var task = (Task)toList.Invoke(null, new object[] { source, cancellationToken })!;
            await task.ConfigureAwait(false);
            var list = (IEnumerable)task.GetType().GetProperty("Result")!.GetValue(task)!;
            return list.Cast<object>().ToList();
        }

        private static LambdaExpression? BuildPrimaryKeyPredicate(Type entityType, IReadOnlyList<string> keyNames, string rowToken)
        {
            try
            {
                var json = Encoding.UTF8.GetString(FromBase64Url(rowToken));
                var key = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(json);
                if (key == null || keyNames.Count == 0 || keyNames.Any(name => !key.ContainsKey(name)))
                    return null;

                var parameter = Expression.Parameter(entityType, "row");
                Expression? body = null;
                foreach (var name in keyNames)
                {
                    var property = entityType.GetProperty(name, BindingFlags.Public | BindingFlags.Instance);
                    if (property == null) return null;
                    var element = key[name];
                    object? value = element.ValueKind == JsonValueKind.Null
                        ? null
                        : JsonSerializer.Deserialize(element.GetRawText(), property.PropertyType);
                    Expression constant = value == null
                        ? Expression.Constant(null, property.PropertyType)
                        : Expression.Convert(Expression.Constant(value, Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType), property.PropertyType);
                    var equals = Expression.Equal(Expression.Property(parameter, property), constant);
                    body = body == null ? equals : Expression.AndAlso(body, equals);
                }

                return Expression.Lambda(body!, parameter);
            }
            catch
            {
                return null;
            }
        }

        private static string EncodeRowKey(Dictionary<string, object?> key)
        {
            var token = Convert.ToBase64String(JsonSerializer.SerializeToUtf8Bytes(key))
                .TrimEnd('=')
                .Replace('+', '-')
                .Replace('/', '_');
            return token;
        }

        private static byte[] FromBase64Url(string value)
        {
            var normalized = value.Replace('-', '+').Replace('_', '/');
            normalized += (normalized.Length % 4) switch { 2 => "==", 3 => "=", _ => string.Empty };
            return Convert.FromBase64String(normalized);
        }

        private static string? FindDisplayValue(object entity, Type entityType, IReadOnlyList<string> keyNames, string jsonColumn)
        {
            var preferred = entityType.GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .Where(p => p.PropertyType == typeof(string)
                    && !keyNames.Contains(p.Name, StringComparer.OrdinalIgnoreCase)
                    && !string.Equals(p.Name, jsonColumn, StringComparison.OrdinalIgnoreCase))
                .OrderBy(p => Regex.IsMatch(p.Name, "name|title|label|form|code", RegexOptions.IgnoreCase) ? 0 : 1)
                .ThenBy(p => p.Name);
            foreach (var candidate in preferred)
            {
                var value = candidate.GetValue(entity) as string;
                if (!string.IsNullOrWhiteSpace(value)) return value.Trim();
            }
            return null;
        }

        private static bool LooksLikeSurveyJsSchema(JsonElement root)
        {
            var questionTypes = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "text", "comment", "radiogroup", "dropdown", "checkbox", "tagbox", "boolean",
                "rating", "ranking", "imagepicker", "file", "signaturepad", "expression", "html",
                "multipletext", "matrix", "matrixdropdown", "matrixdynamic", "panel", "paneldynamic"
            };

            return ContainsQuestion(root);

            bool ContainsQuestion(JsonElement element)
            {
                if (element.ValueKind == JsonValueKind.Array)
                    return element.EnumerateArray().Any(ContainsQuestion);
                if (element.ValueKind != JsonValueKind.Object)
                    return false;

                var hasAnswerName = element.TryGetProperty("name", out _) || element.TryGetProperty("valueName", out _);
                if (hasAnswerName && TryGetString(element, "type", out var type) && questionTypes.Contains(type))
                    return true;

                return element.EnumerateObject().Any(property =>
                    property.Value.ValueKind is JsonValueKind.Object or JsonValueKind.Array && ContainsQuestion(property.Value));
            }

            static bool TryGetString(JsonElement element, string propertyName, out string value)
            {
                value = string.Empty;
                if (!element.TryGetProperty(propertyName, out var property) || property.ValueKind != JsonValueKind.String)
                    return false;
                value = property.GetString() ?? string.Empty;
                return value.Length > 0;
            }
        }

        private static List<JsonSchemaDiscoveredFieldDto> DiscoverSurveyFields(JsonElement schema)
        {
            var fields = new List<JsonSchemaDiscoveredFieldDto>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            Visit(schema, fields, seen);
            return fields;

            static void Visit(JsonElement element, List<JsonSchemaDiscoveredFieldDto> output, HashSet<string> visited)
            {
                if (element.ValueKind == JsonValueKind.Array)
                {
                    foreach (var item in element.EnumerateArray()) Visit(item, output, visited);
                    return;
                }
                if (element.ValueKind != JsonValueKind.Object) return;

                var type = GetString(element, "type");
                // SurveyJS stores each answer under valueName, or name when valueName is absent.
                // Panel/page nesting describes the schema layout; it does not add prefixes to answer keys.
                // Treat the answer key as one JSON property, including when its name contains dots.
                var answerKey = GetString(element, "valueName") ?? GetString(element, "name");

                if (!string.IsNullOrWhiteSpace(answerKey) && !string.IsNullOrWhiteSpace(type)
                    && !string.Equals(type, "panel", StringComparison.OrdinalIgnoreCase)
                    && !string.Equals(type, "paneldynamic", StringComparison.OrdinalIgnoreCase))
                {
                    var key = answerKey.Trim();
                    if (visited.Add(key))
                    {
                        var (dataType, role) = GetSurveyDataType(type, GetString(element, "inputType"));
                        var label = GetString(element, "title") ?? GetString(element, "label") ?? key;
                        output.Add(new JsonSchemaDiscoveredFieldDto
                        {
                            Name = key,
                            Label = label,
                            JsonPath = ToJsonPath(key),
                            DataType = dataType,
                            Role = role
                        });
                    }
                }

                foreach (var property in element.EnumerateObject())
                {
                    if (property.Value.ValueKind is JsonValueKind.Object or JsonValueKind.Array)
                        Visit(property.Value, output, visited);
                }
            }

            static string? GetString(JsonElement element, string name)
            {
                if (!element.TryGetProperty(name, out var value)) return null;
                if (value.ValueKind == JsonValueKind.String) return value.GetString();
                if (value.ValueKind == JsonValueKind.Object && value.TryGetProperty("default", out var fallback) && fallback.ValueKind == JsonValueKind.String)
                    return fallback.GetString();
                return null;
            }

            static string ToJsonPath(string key) => "$." + JsonSerializer.Serialize(key);

            static (string DataType, string Role) GetSurveyDataType(string type, string? inputType)
            {
                var normalized = (inputType ?? string.Empty).ToLowerInvariant();
                if (normalized.Contains("date")) return ("date", "Date");
                if (normalized is "number" or "range") return ("number", "Dimension");
                if (string.Equals(type, "boolean", StringComparison.OrdinalIgnoreCase)) return ("boolean", "Dimension");
                if (string.Equals(type, "rating", StringComparison.OrdinalIgnoreCase)) return ("number", "Dimension");
                return ("string", "Dimension");
            }
        }

        private static List<JsonSchemaDiscoveredFieldDto> DiscoverDataFields(JsonElement data)
        {
            var fields = new Dictionary<string, InferredJsonField>(StringComparer.OrdinalIgnoreCase);
            Visit(data, "$", "Value", 0);

            return fields.Values.Select(field =>
            {
                var dataType = InferDataType(field);
                var isIdentifier = Regex.IsMatch(field.Name, @"(^|[_\s])(id|code|key|no)$|(?:id|code|key|no)$", RegexOptions.IgnoreCase);
                var role = dataType switch
                {
                    "date" => "Date",
                    "number" when !isIdentifier => "Metric",
                    _ => "Dimension"
                };

                return new JsonSchemaDiscoveredFieldDto
                {
                    Name = field.Name,
                    Label = HumanizeJsonFieldName(field.Name),
                    JsonPath = field.JsonPath,
                    DataType = dataType,
                    Role = role
                };
            }).ToList();

            void Visit(JsonElement element, string path, string fieldName, int depth)
            {
                if (depth > 32) return;

                if (element.ValueKind == JsonValueKind.Object)
                {
                    foreach (var property in element.EnumerateObject())
                    {
                        var propertyPath = $"{path}.{JsonSerializer.Serialize(property.Name)}";
                        Visit(property.Value, propertyPath, property.Name, depth + 1);
                    }
                    return;
                }

                if (element.ValueKind == JsonValueKind.Array)
                {
                    // JSON_VALUE requires a scalar path. Use index zero as the representative
                    // path for repeated object arrays, while merging their observed properties.
                    foreach (var item in element.EnumerateArray())
                        Visit(item, $"{path}[0]", fieldName, depth + 1);
                    return;
                }

                if (!fields.TryGetValue(path, out var inferred))
                {
                    inferred = new InferredJsonField(fieldName, path);
                    fields[path] = inferred;
                }
                inferred.Add(element);
            }
        }

        private static string InferDataType(InferredJsonField field)
        {
            var observed = field.Values.Where(value => value.ValueKind != JsonValueKind.Null).ToList();
            if (observed.Count == 0)
            {
                if (Regex.IsMatch(field.Name, @"date|time|on$", RegexOptions.IgnoreCase)) return "date";
                if (Regex.IsMatch(field.Name, @"amount|fee|price|cost|total|count|quantity|rate|percent|percentage", RegexOptions.IgnoreCase)) return "number";
                if (Regex.IsMatch(field.Name, @"^(is|has|can)[A-Z_]|^(is|has|can)[a-z]", RegexOptions.IgnoreCase)) return "boolean";
                return "string";
            }

            if (observed.All(value => value.ValueKind is JsonValueKind.True or JsonValueKind.False)) return "boolean";
            if (observed.All(value => value.ValueKind == JsonValueKind.Number)) return "number";
            if (observed.All(value => value.ValueKind == JsonValueKind.String))
            {
                var texts = observed.Select(value => value.GetString() ?? string.Empty).ToList();
                if (texts.All(IsIsoDateValue) ||
                    Regex.IsMatch(field.Name, @"date|time|on$", RegexOptions.IgnoreCase) && texts.All(IsDateValue))
                    return "date";
            }

            return "string";
        }

        private static bool IsIsoDateValue(string value) =>
            Regex.IsMatch(value, @"^\d{4}-\d{2}-\d{2}(?:[T ].*)?$") && IsDateValue(value);

        private static bool IsDateValue(string value) =>
            DateTime.TryParse(value, System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.RoundtripKind, out _);

        private static string HumanizeJsonFieldName(string name)
        {
            var spaced = Regex.Replace(name, @"([a-z0-9])([A-Z])", "$1 $2").Replace('_', ' ').Replace('-', ' ');
            return string.IsNullOrWhiteSpace(spaced) ? name : char.ToUpperInvariant(spaced[0]) + spaced[1..];
        }

        private sealed class InferredJsonField(string name, string jsonPath)
        {
            public string Name { get; } = name;
            public string JsonPath { get; } = jsonPath;
            public List<JsonElement> Values { get; } = [];
            public void Add(JsonElement value) => Values.Add(value);
        }


	private static DatasetDefinitionViewModel MapToViewModel(DatasetDefinition entity)
	{
		var fields = string.IsNullOrWhiteSpace(entity.FieldsConfiguration)
			? new List<DatasetFieldMapping>()
			: JsonSerializer.Deserialize<List<DatasetFieldMapping>>(entity.FieldsConfiguration, JsonOpts) ?? new();

		var baseFilters = string.IsNullOrWhiteSpace(entity.BaseFiltersConfiguration)
			? new List<DatasetBaseFilter>()
			: JsonSerializer.Deserialize<List<DatasetBaseFilter>>(entity.BaseFiltersConfiguration, JsonOpts) ?? new();

		var joins = string.IsNullOrWhiteSpace(entity.JoinsConfiguration)
			? new List<DatasetJoinDefinition>()
			: JsonSerializer.Deserialize<List<DatasetJoinDefinition>>(entity.JoinsConfiguration, JsonOpts) ?? new();

		return new DatasetDefinitionViewModel
		{
			DatasetDefinitionID = entity.DatasetDefinitionID,
			DatasetKey = entity.DatasetKey,
			DisplayName = entity.Name,
			Description = entity.Description,
			DomainRootKey = entity.DomainRootKey,
			Fields = fields,
			Joins = joins,
			BaseFilters = baseFilters,
			IsActive = entity.IsActive,
			UpdatedOn = entity.TransDate,
		};
	}
}
