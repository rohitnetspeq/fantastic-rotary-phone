using System.Reflection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.Extensions.DependencyInjection;
using ATOGRegistration.DynamicDashboard.Contracts;
using ATOGRegistration.DynamicDashboard.Contracts.DTOs.DynamicReport;
using ATOGRegistration.DynamicDashboard.Data;

namespace ATOGRegistration.DynamicDashboard.Services
{
	public sealed class DomainCatalogRegistry : IDomainCatalogRegistry
	{
		private volatile IModel? _unifiedModel;

		private sealed class ContextRegistration
		{
			public required string ModulePrefix { get; init; }
			public required string ModuleDisplayName { get; init; }
			public required Type DbContextType { get; init; }
			public required Func<IServiceProvider, DbContext> DbContextFactory { get; init; }
			public Func<Type, bool>? EntityFilter { get; init; }
			public required int MaxNavigationDepth { get; init; }
		}

		private sealed class ResolvedRootEntry
		{
			public required DomainRootDescriptor Descriptor { get; init; }
			public required Func<IServiceProvider, DbContext> DbContextFactory { get; init; }
			public required MethodInfo SetMethod { get; init; }
		}

		private readonly List<ContextRegistration> _contextRegistrations = new();
		private readonly object _initLock = new();
		private volatile Dictionary<string, ResolvedRootEntry>? _resolvedRoots;

		private static readonly MethodInfo DbContextSetMethod = typeof(DbContext)
			.GetMethods(BindingFlags.Public | BindingFlags.Instance)
			.Single(m => m.Name == nameof(DbContext.Set) && m.IsGenericMethodDefinition && m.GetParameters().Length == 0);

		private static readonly MethodInfo AsNoTrackingMethod = typeof(EntityFrameworkQueryableExtensions)
			.GetMethods(BindingFlags.Public | BindingFlags.Static)
			.Single(m => m.Name == nameof(EntityFrameworkQueryableExtensions.AsNoTracking) && m.IsGenericMethodDefinition);

		public void RegisterDbContext<TDbContext>(
			string modulePrefix,
			string? moduleDisplayName = null,
			Func<Type, bool>? entityFilter = null,
			int maxNavigationDepth = 3
		)
			where TDbContext : DbContext
		{
			if (string.IsNullOrWhiteSpace(modulePrefix))
				throw new ArgumentException("Module prefix cannot be empty.", nameof(modulePrefix));

			_contextRegistrations.Add(
				new ContextRegistration
				{
					ModulePrefix = modulePrefix.Trim(),
					ModuleDisplayName = string.IsNullOrWhiteSpace(moduleDisplayName) ? modulePrefix.Trim() : moduleDisplayName.Trim(),
					DbContextType = typeof(TDbContext),
					DbContextFactory = sp => sp.GetRequiredService<TDbContext>(),
					EntityFilter = entityFilter,
					MaxNavigationDepth = Math.Clamp(maxNavigationDepth, 1, 5),
				}
			);

			_resolvedRoots = null;
		}

		public IReadOnlyCollection<DomainRootDescriptor> GetRegisteredRoots(IServiceProvider serviceProvider)
		{
			var map = EnsureInitialized(serviceProvider);
			return map.Values.Select(x => x.Descriptor).OrderBy(x => x.ModuleName).ThenBy(x => x.DisplayName).ToList();
		}

		public DomainRootDescriptor GetRootDescriptor(IServiceProvider serviceProvider, string rootKey)
		{
			var map = EnsureInitialized(serviceProvider);
			if (!map.TryGetValue(rootKey, out var entry))
				throw new InvalidOperationException($"Domain root '{rootKey}' is not registered in DomainCatalogRegistry.");
			return entry.Descriptor;
		}

		public Type GetRootEntityType(IServiceProvider serviceProvider, string rootKey)
		{
			var map = EnsureInitialized(serviceProvider);
			if (!map.TryGetValue(rootKey, out var entry))
				throw new InvalidOperationException($"Domain root '{rootKey}' is not registered in DomainCatalogRegistry.");
			return entry.Descriptor.EntityType;
		}

		public IReadOnlyList<string> GetRootPrimaryKeyPropertyNames(IServiceProvider serviceProvider, string rootKey)
		{
			var map = EnsureInitialized(serviceProvider);
			if (!map.TryGetValue(rootKey, out var entry))
				throw new InvalidOperationException($"Domain root '{rootKey}' is not registered in DomainCatalogRegistry.");

			var db = entry.DbContextFactory(serviceProvider);
			return db.Model.FindEntityType(entry.Descriptor.EntityType)?.FindPrimaryKey()?.Properties.Select(p => p.Name).ToArray()
				?? Array.Empty<string>();
		}

		public IQueryable CreateRootQuery(IServiceProvider serviceProvider, string rootKey)
		{
			var map = EnsureInitialized(serviceProvider);
			if (!map.TryGetValue(rootKey, out var entry))
				throw new InvalidOperationException($"Domain root '{rootKey}' is not registered in DomainCatalogRegistry.");

			var db = entry.DbContextFactory(serviceProvider);
			var queryable = (IQueryable)entry.SetMethod.Invoke(db, null)!;
			var noTrackingMethod = AsNoTrackingMethod.MakeGenericMethod(entry.Descriptor.EntityType);
			return (IQueryable)noTrackingMethod.Invoke(null, new object[] { queryable })!;
		}

		public IQueryable<TEntity> CreateRootQuery<TEntity>(IServiceProvider serviceProvider, string rootKey)
			where TEntity : class
		{
			return (IQueryable<TEntity>)CreateRootQuery(serviceProvider, rootKey);
		}

		public IQueryable CreateUnifiedQuery(IServiceProvider serviceProvider, string rootKey)
		{
			var map = EnsureInitialized(serviceProvider);
			if (!map.TryGetValue(rootKey, out var entry))
				throw new InvalidOperationException($"Domain root '{rootKey}' is not registered in DomainCatalogRegistry.");

			var unifiedDb = GetOrCreateUnifiedDbContext(serviceProvider);
			var queryable = (IQueryable)entry.SetMethod.Invoke(unifiedDb, null)!;
			var noTrackingMethod = AsNoTrackingMethod.MakeGenericMethod(entry.Descriptor.EntityType);
			return (IQueryable)noTrackingMethod.Invoke(null, new object[] { queryable })!;
		}

		private Dictionary<string, ResolvedRootEntry> EnsureInitialized(IServiceProvider serviceProvider)
		{
			var existing = _resolvedRoots;
			if (existing != null)
				return existing;

			lock (_initLock)
			{
				if (_resolvedRoots != null)
					return _resolvedRoots;

				var built = new Dictionary<string, ResolvedRootEntry>(StringComparer.OrdinalIgnoreCase);

				foreach (var ctxReg in _contextRegistrations)
				{
					var db = ctxReg.DbContextFactory(serviceProvider);
					var entityTypes = db
						.Model.GetEntityTypes()
						.Where(et =>
							!et.IsOwned()
							&& !et.IsPropertyBag
							&& et.ClrType != null
							&& !IsDashboardInternalEntity(et)
							&& et.FindPrimaryKey() != null
							&& string.IsNullOrWhiteSpace(et.GetViewName())
							&& !string.IsNullOrWhiteSpace(et.GetTableName())
						);

					foreach (var et in entityTypes)
					{
						if (ctxReg.EntityFilter != null && !ctxReg.EntityFilter(et.ClrType))
							continue;

						string rootKey = $"{ctxReg.ModulePrefix}.{et.ClrType.Name}";
						string entityDisplay = Humanize(et.ClrType.Name);

						var fields = BuildFieldsForEntity(et, ctxReg.MaxNavigationDepth);

						var descriptor = new DomainRootDescriptor
						{
							RootKey = rootKey,
							ModuleName = ctxReg.ModuleDisplayName,
							EntityName = et.ClrType.Name,
							DisplayName = $"{ctxReg.ModuleDisplayName} — {entityDisplay}",
							SchemaName = et.GetSchema() ?? et.GetViewSchema(),
							TableName = et.GetTableName() ?? et.GetViewName(),
							EntityType = et.ClrType,
							MaxNavigationDepth = ctxReg.MaxNavigationDepth,
							AvailableFields = fields,
						};

						built[rootKey] = new ResolvedRootEntry
						{
							Descriptor = descriptor,
							DbContextFactory = ctxReg.DbContextFactory,
							SetMethod = DbContextSetMethod.MakeGenericMethod(et.ClrType),
						};
					}
				}

				_resolvedRoots = built;
				return built;
			}
		}

		private static bool IsDashboardInternalEntity(IEntityType et)
		{
			var schema = et.GetSchema() ?? et.GetViewSchema();
			if (string.Equals(schema, "dashboard", StringComparison.OrdinalIgnoreCase))
				return true;

			var ns = et.ClrType.Namespace ?? string.Empty;
			return ns.StartsWith("ATOGRegistration.DynamicDashboard", StringComparison.OrdinalIgnoreCase);
		}

		private static List<DomainFieldNode> BuildFieldsForEntity(IEntityType rootEntityType, int maxDepth)
		{
			var fields = new List<DomainFieldNode>
			{
				// Universal count metric available on every root
				new DomainFieldNode
				{
					SourcePath = "$const:1",
					SuggestedKey = "RecordCount",
					DisplayLabel = "Record Count",
					GroupPath = "Built-In Metrics",
					DataType = "number",
					RecommendedRole = DomainFieldRole.Metric,
					IsComputed = true,
					JoinDepth = 0,
				},
			};

			var visitedTypes = new HashSet<IEntityType> { rootEntityType };
			WalkEntityType(
				entityType: rootEntityType,
				currentPathPrefix: string.Empty,
				currentGroupPrefix: "Base Entity",
				currentKeyPrefix: string.Empty,
				depth: 0,
				maxDepth: maxDepth,
				visitedTypes: visitedTypes,
				output: fields
			);

			return fields;
		}

		private DynamicReportingDbContext GetOrCreateUnifiedDbContext(IServiceProvider serviceProvider)
		{
			var model = _unifiedModel;
			if (model == null)
			{
				lock (_initLock)
				{
					model = _unifiedModel;
					if (model == null)
					{
						var contexts = _contextRegistrations.Select(r => r.DbContextFactory(serviceProvider)).ToList();

						model = DynamicReportingModelBuilder.BuildMergedModel(contexts);
						_unifiedModel = model;
					}
				}
			}

			var dashboardDb = serviceProvider.GetRequiredService<DynamicDashboardDbContext>();
			string connStr =
				dashboardDb.Database.GetConnectionString()
				?? throw new InvalidOperationException(
					"SQL Server connection string could not be resolved from DynamicDashboardDbContext."
				);

			var options = new DbContextOptionsBuilder<DynamicReportingDbContext>()
				.UseSqlServer(connStr)
				.UseModel(model)
				.UseQueryTrackingBehavior(QueryTrackingBehavior.NoTracking)
				.Options;

			return new DynamicReportingDbContext(options);
		}

		private static void WalkEntityType(
			IEntityType entityType,
			string currentPathPrefix,
			string currentGroupPrefix,
			string currentKeyPrefix,
			int depth,
			int maxDepth,
			HashSet<IEntityType> visitedTypes,
			List<DomainFieldNode> output
		)
		{
			foreach (var prop in entityType.GetProperties())
			{
				if (prop.IsShadowProperty())
					continue;

				// Keep FK columns at depth == 0 so they can be used as LocalKey / ForeignKey in joins;
				// only hide raw FK IDs when traversing deeper navigation properties.
				if (prop.IsForeignKey() && depth > 0)
					continue;

				// Hide surrogate PKs on joined navigation entities
				if (prop.IsPrimaryKey() && depth > 0)
					continue;

				string fullPath = string.IsNullOrEmpty(currentPathPrefix) ? prop.Name : $"{currentPathPrefix}.{prop.Name}";

				var (dataType, role) = ClassifyClrType(prop.ClrType);
				if (prop.IsPrimaryKey() && depth == 0)
					role = DomainFieldRole.Dimension;

				string suggestedKey = string.IsNullOrEmpty(currentKeyPrefix) ? prop.Name : $"{currentKeyPrefix}{prop.Name}";

				output.Add(
					new DomainFieldNode
					{
						SourcePath = fullPath,
						SuggestedKey = suggestedKey,
						DisplayLabel = string.IsNullOrEmpty(currentKeyPrefix)
							? Humanize(prop.Name)
							: $"{Humanize(currentKeyPrefix)} — {Humanize(prop.Name)}",
						GroupPath = currentGroupPrefix,
						DataType = dataType,
						RecommendedRole = role,
						IsComputed = false,
						JoinDepth = depth,
					}
				);
			}

			if (depth >= maxDepth)
				return;

			foreach (var nav in entityType.GetNavigations())
			{
				var targetEntityType = nav.TargetEntityType;
				if (visitedTypes.Contains(targetEntityType))
					continue;

				if (!nav.IsCollection)
				{
					// Standard Many-to-One / One-to-One reference navigation
					string nextPath = string.IsNullOrEmpty(currentPathPrefix) ? nav.Name : $"{currentPathPrefix}.{nav.Name}";

					string nextGroup = depth == 0 ? Humanize(nav.Name) : $"{currentGroupPrefix} > {Humanize(nav.Name)}";

					string nextKeyPrefix = $"{currentKeyPrefix}{nav.Name}";

					visitedTypes.Add(targetEntityType);
					WalkEntityType(
						entityType: targetEntityType,
						currentPathPrefix: nextPath,
						currentGroupPrefix: nextGroup,
						currentKeyPrefix: nextKeyPrefix,
						depth: depth + 1,
						maxDepth: maxDepth,
						visitedTypes: visitedTypes,
						output: output
					);
					visitedTypes.Remove(targetEntityType);
				}
				else if (IsScdType2HistoryEntity(targetEntityType))
				{
					// Auto-detect SCD Type 2 history collections (EffectiveFrom / EffectiveTo)
					// Emits paths like: "School.LocationHistories[Effective].District.DistrictName"
					string nextPath = string.IsNullOrEmpty(currentPathPrefix)
						? $"{nav.Name}[Effective]"
						: $"{currentPathPrefix}.{nav.Name}[Effective]";

					string nextGroup =
						depth == 0 ? $"{Humanize(nav.Name)} (Effective)" : $"{currentGroupPrefix} > {Humanize(nav.Name)} (Effective)";

					visitedTypes.Add(targetEntityType);
					WalkEntityType(
						entityType: targetEntityType,
						currentPathPrefix: nextPath,
						currentGroupPrefix: nextGroup,
						currentKeyPrefix: currentKeyPrefix,
						depth: depth + 1,
						maxDepth: maxDepth,
						visitedTypes: visitedTypes,
						output: output
					);
					visitedTypes.Remove(targetEntityType);
				}
			}
		}

		private static bool IsScdType2HistoryEntity(IEntityType entityType)
		{
			bool hasFrom = entityType.FindProperty("EffectiveFrom") != null;
			bool hasTo = entityType.FindProperty("EffectiveTo") != null;
			return hasFrom && hasTo;
		}

		private static (string DataType, DomainFieldRole Role) ClassifyClrType(Type clrType)
		{
			var t = Nullable.GetUnderlyingType(clrType) ?? clrType;

			if (t == typeof(string) || t.IsEnum)
				return ("string", DomainFieldRole.Dimension);

			if (t == typeof(bool))
				return ("boolean", DomainFieldRole.Dimension);

			if (t == typeof(DateTime) || t == typeof(DateOnly) || t == typeof(DateTimeOffset))
				return ("date", DomainFieldRole.Date);

			if (
				t == typeof(int)
				|| t == typeof(long)
				|| t == typeof(decimal)
				|| t == typeof(double)
				|| t == typeof(float)
				|| t == typeof(short)
			)
				return ("number", DomainFieldRole.Metric);

			return ("string", DomainFieldRole.Dimension);
		}

		private static string Humanize(string value)
		{
			if (string.IsNullOrWhiteSpace(value))
				return string.Empty;
			var chars = new List<char>(value.Length + 6);
			for (int i = 0; i < value.Length; i++)
			{
				char c = value[i];
				if (i > 0 && char.IsUpper(c) && !char.IsUpper(value[i - 1]))
					chars.Add(' ');
				chars.Add(i == 0 ? char.ToUpperInvariant(c) : c);
			}
			return new string(chars.ToArray());
		}
	}
}
