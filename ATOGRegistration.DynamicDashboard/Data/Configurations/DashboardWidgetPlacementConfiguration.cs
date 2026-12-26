using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ATOGRegistration.DynamicDashboard.Data.Entities;

namespace ATOGRegistration.DynamicDashboard.Data.Configurations
{
    internal class DashboardWidgetPlacementConfiguration : IEntityTypeConfiguration<DashboardWidgetPlacement>
    {
        public void Configure(EntityTypeBuilder<DashboardWidgetPlacement> builder)
        {
            builder.ToTable("WidgetPlacements", "dashboard", table =>
            {
                table.HasCheckConstraint(
                    "CK_WidgetPlacements_Position",
                    "[GridX] >= 0 AND [GridY] >= 0 " +
                    "AND [GridWidth] > 0 AND [GridHeight] > 0");

                table.HasCheckConstraint(
                    "CK_WidgetPlacements_Scope",
                    "([ScopeType] = 1 AND [UserID] IS NULL) OR " +
                    "([ScopeType] = 2 AND [UserID] IS NOT NULL)");
            });

            builder.HasKey(x => x.DashboardWidgetPlacementID);

            builder.Property(x => x.ScopeType)
                .HasColumnType("tinyint")
                .IsRequired();

            builder.Property(x => x.UserID)
                .HasMaxLength(450);

            builder.Property(x => x.GridX)
                .HasDefaultValue(0);

            builder.Property(x => x.GridY)
                .HasDefaultValue(0);

            builder.Property(x => x.GridWidth)
                .HasDefaultValue(4);

            builder.Property(x => x.GridHeight)
                .HasDefaultValue(2);

            builder.Property(x => x.TransDate)
                .HasColumnType("datetime2(7)")
                .HasDefaultValueSql("GETUTCDATE()");

            builder.Property(x => x.LastUpdatedBy)
                .HasMaxLength(450);

            builder.HasOne(x => x.WidgetInstances)
                .WithMany(x => x.Placements)
                .HasForeignKey(x => x.DashboardWidgetID)
                .OnDelete(DeleteBehavior.Cascade);
        }
    }
}
