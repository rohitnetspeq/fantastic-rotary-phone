using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ATOGRegistration.DynamicDashboard.Data.Entities;

namespace ATOGRegistration.DynamicDashboard.Data.Configurations
{
    internal class ReportDefinitionConfiguration : IEntityTypeConfiguration<ReportDefinition>
    {
        public void Configure(EntityTypeBuilder<ReportDefinition> builder)
        {
            builder.ToTable("Reports", "dashboard", table =>
            {
                table.HasCheckConstraint(
                    "CK_DynamicDashboardReports_TableConfiguration_IsJson",
                    "ISJSON([TableConfiguration]) = 1");

                table.HasCheckConstraint(
                    "CK_DynamicDashboardReports_AggregationConfiguration_IsJson",
                    "[AggregationConfiguration] IS NULL OR ISJSON([AggregationConfiguration]) = 1");

                table.HasCheckConstraint(
                    "CK_DynamicDashboardReports_SummaryConfiguration_IsJson",
                    "[SummaryConfiguration] IS NULL OR ISJSON([SummaryConfiguration]) = 1");
            });

            builder.HasKey(x => x.ReportID);

            builder.Property(x => x.ReportKey)
                .HasMaxLength(100)
                .IsRequired();

            builder.HasIndex(x => x.ReportKey)
                .IsUnique();

            builder.Property(x => x.Name)
                .HasMaxLength(200)
                .IsRequired();

            builder.Property(x => x.Description)
                .HasMaxLength(1000);

            builder.Property(x => x.TableConfiguration)
                .HasColumnType("nvarchar(max)")
                .IsRequired();

            builder.Property(x => x.AggregationConfiguration)
                .HasColumnType("nvarchar(max)");

            builder.Property(x => x.SummaryConfiguration)
                .HasColumnType("nvarchar(max)");

            builder.Property(x => x.IsActive)
                .HasDefaultValue(true);

            builder.Property(x => x.DisplayOrder)
                .HasDefaultValue(0);

            builder.Property(x => x.TransDate)
                .HasDefaultValueSql("GETUTCDATE()")
                .IsRequired();

            builder.Property(x => x.LastUpdatedBy)
                .HasMaxLength(256);

            builder.HasOne(x => x.DatasetDefinition)
                .WithMany(x => x.Reports)
                .HasForeignKey(x => x.DatasetDefinitionID)
                .OnDelete(DeleteBehavior.Restrict);

            builder.HasIndex(x => new { x.IsActive, x.DisplayOrder });
        }
    }
}
