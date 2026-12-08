using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using ATOGRegistration.DynamicDashboard.Data;

namespace ATOGRegistration.DynamicDashboard.Extensions
{
	internal sealed class DynamicReportingDbContextExtension : IDbContextOptionsExtension
	{
		private DbContextOptionsExtensionInfo? _info;

		public DbContextOptionsExtensionInfo Info => _info ??= new ExtensionInfo(this);

		public void ApplyServices(IServiceCollection services)
		{
			// Decorate EF Core's RelationalModelCustomizer so it runs after the host's OnModelCreating
			var existingDescriptor = services.LastOrDefault(d => d.ServiceType == typeof(IModelCustomizer));

			if (existingDescriptor?.ImplementationType != null)
			{
				var innerType = existingDescriptor.ImplementationType;
				services.Add(
					new ServiceDescriptor(
						typeof(IModelCustomizer),
						sp => new JsonFunctionModelCustomizer((IModelCustomizer)ActivatorUtilities.CreateInstance(sp, innerType)),
						existingDescriptor.Lifetime
					)
				);
			}
			else
			{
				services.AddSingleton<IModelCustomizer, FallbackJsonFunctionModelCustomizer>();
			}
		}

		public void Validate(IDbContextOptions options) { }

		private sealed class JsonFunctionModelCustomizer : IModelCustomizer
		{
			private readonly IModelCustomizer _inner;

			public JsonFunctionModelCustomizer(IModelCustomizer inner) => _inner = inner;

			public void Customize(ModelBuilder modelBuilder, DbContext context)
			{
				_inner.Customize(modelBuilder, context);
				RegisterJsonFunctions(modelBuilder);
			}
		}

		private sealed class FallbackJsonFunctionModelCustomizer : RelationalModelCustomizer
		{
			public FallbackJsonFunctionModelCustomizer(ModelCustomizerDependencies dependencies)
				: base(dependencies) { }

			public override void Customize(ModelBuilder modelBuilder, DbContext context)
			{
				base.Customize(modelBuilder, context);
				RegisterJsonFunctions(modelBuilder);
			}
		}

		private static void RegisterJsonFunctions(ModelBuilder modelBuilder)
		{
			SqlJsonFunctions.Register(modelBuilder);
		}

		private sealed class ExtensionInfo : DbContextOptionsExtensionInfo
		{
			public ExtensionInfo(IDbContextOptionsExtension extension)
				: base(extension) { }

			public override bool IsDatabaseProvider => false;

			public override string LogFragment => "using DynamicReportingJsonFunctions ";

			public override int GetServiceProviderHashCode() => 0;

			public override bool ShouldUseSameServiceProvider(DbContextOptionsExtensionInfo other) => other is ExtensionInfo;

			public override void PopulateDebugInfo(IDictionary<string, string> debugInfo) =>
				debugInfo["DynamicReporting:JsonFunctions"] = "1";
		}
	}
}
