using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ATOGRegistration.DynamicDashboard.Data.Entities;

namespace ATOGRegistration.DynamicDashboard.Data.Configurations
{
    internal class DashboardConfiguration : IEntityTypeConfiguration<Dashboard>
    {
        public void Configure(EntityTypeBuilder<Dashboard> builder)
        {
            builder.ToTable("Dashboards", "dashboard", table =>
            {
                table.HasCheckConstraint("CK_Dashboards_FilterConfig_IsJson",
                    "[FilterConfig] IS NULL OR ISJSON([FilterConfig]) = 1");
            });

            builder.HasKey(x => x.DashboardID);

            builder.Property(x => x.DashboardName)
                .HasMaxLength(200)
                .IsRequired();

            builder.HasAlternateKey(x => x.DashboardName)
                .HasName("UQ_Dashboards_DashboardName");

            builder.Property(x => x.DisplayName)
                .HasMaxLength(200)
                .IsRequired();

            builder.Property(x => x.Description)
                .HasMaxLength(1000);

            builder.Property(x => x.FilterConfig)
                .HasColumnType("nvarchar(max)");

            builder.Property(x => x.IsActive)
                .HasDefaultValue(true);

            builder.Property(x => x.TransDate)
                .HasColumnType("datetime2(7)")
                .HasDefaultValueSql("GETUTCDATE()");

            builder.Property(x => x.LastUpdatedBy)
                .HasMaxLength(450);
        }
    }
}
