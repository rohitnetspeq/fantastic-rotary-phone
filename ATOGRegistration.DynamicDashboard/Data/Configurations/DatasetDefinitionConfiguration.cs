using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ATOGRegistration.DynamicDashboard.Data.Entities;

namespace ATOGRegistration.DynamicDashboard.Data.Configurations
{
	internal class DatasetDefinitionConfiguration : IEntityTypeConfiguration<DatasetDefinition>
	{
		public void Configure(EntityTypeBuilder<DatasetDefinition> builder)
		{
			builder.ToTable(
				"Datasets",
				"dashboard",
				table =>
				{
					table.HasCheckConstraint("CK_DynamicDashboardDatasets_FieldsConfiguration_IsJson", "ISJSON([FieldsConfiguration]) = 1");

					table.HasCheckConstraint(
						"CK_DynamicDashboardDatasets_BaseFiltersConfiguration_IsJson",
						"[BaseFiltersConfiguration] IS NULL OR ISJSON([BaseFiltersConfiguration]) = 1"
					);

					table.HasCheckConstraint(
						"CK_DynamicDashboardDatasets_JoinsConfiguration_IsJson",
						"[JoinsConfiguration] IS NULL OR ISJSON([JoinsConfiguration]) = 1"
					);

					table.HasCheckConstraint(
						"CK_DynamicDashboardDatasets_ScopeConfiguration_IsJson","" +
						"[ScopeConfiguration] IS NULL OR ISJSON([ScopeConfiguration]) = 1"
					);
				}
			);

			builder.HasKey(x => x.DatasetDefinitionID);

			builder.Property(x => x.DatasetKey).HasMaxLength(120).IsRequired();

			builder.HasIndex(x => x.DatasetKey).IsUnique();

			builder.Property(x => x.Name).HasMaxLength(200).IsRequired();

			builder.Property(x => x.Description).HasMaxLength(1000);

			builder.Property(x => x.DomainRootKey).HasMaxLength(150).IsRequired();

			builder.Property(x => x.FieldsConfiguration).HasColumnType("nvarchar(max)").IsRequired();

			builder.Property(x => x.BaseFiltersConfiguration).HasColumnType("nvarchar(max)");

			builder.Property(x => x.JoinsConfiguration).HasColumnType("nvarchar(max)");

			builder.Property(x => x.ScopeConfiguration).HasColumnType("nvarchar(max)");

			builder.Property(x => x.IsActive).HasDefaultValue(true);

			builder.Property(x => x.TransDate).HasDefaultValueSql("GETUTCDATE()").IsRequired();

			builder.Property(x => x.LastUpdatedBy).HasMaxLength(256);

			builder.HasIndex(x => new { x.IsActive, x.Name });
		}
	}
}
