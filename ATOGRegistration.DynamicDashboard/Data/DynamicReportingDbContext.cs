using System.Collections;
using System.Reflection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata.Conventions;
using Microsoft.EntityFrameworkCore.Metadata.Conventions.Infrastructure;

namespace ATOGRegistration.DynamicDashboard.Data
{
	internal sealed class DynamicReportingDbContext : DbContext
	{
		public DynamicReportingDbContext(DbContextOptions<DynamicReportingDbContext> options)
			: base(options)
		{
			ChangeTracker.QueryTrackingBehavior = QueryTrackingBehavior.NoTracking;
			ChangeTracker.AutoDetectChangesEnabled = false;
		}
	}

	internal static class DynamicReportingModelBuilder
	{
		private static readonly HashSet<string> DiscoveryConventionNames = new(StringComparer.Ordinal)
		{
			"RelationshipDiscoveryConvention",
			"ComplexPropertyDiscoveryConvention",
			"PropertyDiscoveryConvention",
			"InversePropertyAttributeConvention",
			"ForeignKeyAttributeConvention",
		};

		private static void StripClrDiscoveryConventions(ConventionSet conventionSet)
		{
			foreach (var prop in typeof(ConventionSet).GetProperties())
			{
				if (!prop.PropertyType.IsGenericType || prop.PropertyType.GetGenericTypeDefinition() != typeof(List<>))
					continue;

				if (prop.GetValue(conventionSet) is not IList list)
					continue;

				for (int i = list.Count - 1; i >= 0; i--)
				{
					if (list[i] is { } c && DiscoveryConventionNames.Contains(c.GetType().Name))
						list.RemoveAt(i);
				}
			}
		}

		public static IModel BuildMergedModel(IEnumerable<DbContext> sourceContexts)
		{
			var contextList = sourceContexts.ToList();
			if (contextList.Count == 0)
				throw new InvalidOperationException("At least one source DbContext is required to build the unified reporting model.");

			// Preserve SQL Server relational & query translation conventions (TOP 1, OUTER APPLY, boolean comparisons)
			var conventionSet = contextList[0].GetService<IProviderConventionSetBuilder>().CreateConventionSet();
			StripClrDiscoveryConventions(conventionSet);

			var modelBuilder = new ModelBuilder(conventionSet);
			SqlJsonFunctions.Register(modelBuilder);

			var registeredClrTypes = new HashSet<Type>();
			var registeredTables = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

			foreach (var sourceDb in contextList)
			{
				foreach (var srcEntity in sourceDb.Model.GetEntityTypes())
				{
					if (srcEntity.IsOwned() || srcEntity.IsPropertyBag || srcEntity.ClrType == null)
						continue;

					var schema = srcEntity.GetSchema() ?? srcEntity.GetViewSchema();
					var pk = srcEntity.FindPrimaryKey();
					string? tableName = srcEntity.GetTableName();

					bool isNonReportable =
						string.Equals(schema, "dashboard", StringComparison.OrdinalIgnoreCase)
						|| !string.IsNullOrWhiteSpace(srcEntity.GetViewName())
						|| string.IsNullOrWhiteSpace(tableName)
						|| pk == null
						|| pk.Properties.Any(p => p.IsShadowProperty());

					if (isNonReportable)
					{
						// Explicitly blacklist views/DTOs (e.g. ApplicationListItemDto, SPMessage)
						// so EF conventions cannot auto-register them from DbSet<> or navigation properties.
						if (!registeredClrTypes.Contains(srcEntity.ClrType))
							modelBuilder.Ignore(srcEntity.ClrType);
						continue;
					}

					string objectKey = $"T:{srcEntity.GetSchema() ?? "dbo"}.{tableName}";
					if (!registeredTables.Add(objectKey))
					{
						if (!registeredClrTypes.Contains(srcEntity.ClrType))
							modelBuilder.Ignore(srcEntity.ClrType);
						continue;
					}

					if (!registeredClrTypes.Add(srcEntity.ClrType))
						continue;

					var entityBuilder = modelBuilder.Entity(srcEntity.ClrType);
					entityBuilder.ToTable(tableName!, srcEntity.GetSchema());

					foreach (var nav in srcEntity.GetNavigations())
					{
						entityBuilder.Ignore(nav.Name);
					}
					foreach (var skipNav in srcEntity.GetSkipNavigations())
					{
						entityBuilder.Ignore(skipNav.Name);
					}

					var storeObject = StoreObjectIdentifier.Table(tableName!, srcEntity.GetSchema());

					foreach (var srcProp in srcEntity.GetProperties())
					{
						if (srcProp.IsShadowProperty())
							continue;

						var propBuilder = entityBuilder.Property(srcProp.ClrType, srcProp.Name);

						string? colName = srcProp.GetColumnName(storeObject);
						if (!string.IsNullOrWhiteSpace(colName))
							propBuilder.HasColumnName(colName);

						string? colType = srcProp.GetColumnType(storeObject);
						if (!string.IsNullOrWhiteSpace(colType))
							propBuilder.HasColumnType(colType);

						var converter = srcProp.GetValueConverter();
						if (converter != null)
							propBuilder.HasConversion(converter);
					}

					entityBuilder.HasKey(pk.Properties.Select(p => p.Name).ToArray());
				}
			}

			return modelBuilder.FinalizeModel();
		}
	}
}
