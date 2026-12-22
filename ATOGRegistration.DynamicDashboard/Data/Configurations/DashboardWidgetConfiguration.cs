using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ATOGRegistration.DynamicDashboard.Data.Entities;

namespace ATOGRegistration.DynamicDashboard.Data.Configurations
{
    internal class DashboardWidgetConfiguration : IEntityTypeConfiguration<DashboardWidget>
    {
        public void Configure(EntityTypeBuilder<DashboardWidget> builder)
        {
            builder.ToTable("WidgetInstances", "dashboard", table =>
            {
                table.HasCheckConstraint(
                    "CK_WidgetInstances_OverrideConfig_IsJson",
                    "[OverrideConfig] IS NULL OR ISJSON([OverrideConfig]) = 1");
            });

            builder.HasKey(x => x.DashboardWidgetID);

            builder.Property(x => x.OverrideConfig)
                .HasColumnType("nvarchar(max)");

            builder.Property(x => x.TransDate)
                .HasColumnType("datetime2(7)")
                .HasDefaultValueSql("GETUTCDATE()");

            builder.Property(x => x.LastUpdatedBy)
                .HasMaxLength(450);

            builder.HasOne(x => x.Dashboard)
                .WithMany(x => x.Widgets)
                .HasForeignKey(x => x.DashboardID)
                .OnDelete(DeleteBehavior.Cascade);

            builder.HasOne(x => x.Widget)
                .WithMany(x => x.WidgetInstances)
                .HasForeignKey(x => x.WidgetID)
                .OnDelete(DeleteBehavior.Restrict);
        }
    }
}
