using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ATOGRegistration.DynamicDashboard.Data.Entities;

namespace ATOGRegistration.DynamicDashboard.Data.Configurations
{
    internal class WidgetConfiguration : IEntityTypeConfiguration<Widget>
    {
        public void Configure(EntityTypeBuilder<Widget> builder)
        {
            builder.ToTable("Widgets", "dashboard", table =>
            {
                table.HasCheckConstraint(
                    "CK_Widgets_DefaultConfig_IsJson",
                    "[DefaultConfig] IS NULL OR ISJSON([DefaultConfig]) = 1");
            });

            builder.HasKey(x => x.WidgetID);

            builder.Property(x => x.WidgetName)
                .HasMaxLength(200)
                .IsRequired();

            builder.Property(x => x.Description)
            .HasMaxLength(1000);

            builder.Property(x => x.WidgetType)
                .HasColumnType("varchar(50)")
                .IsRequired();

            builder.Property(x => x.DefaultConfig)
                .HasColumnType("nvarchar(max)");

            builder.Property(x => x.IsActive)
                .HasDefaultValue(true);

            builder.Property(x => x.TransData)
                .HasColumnType("datetime2(7)")
                .HasDefaultValueSql("GETUTCDATE()");

            builder.Property(x => x.LastUpdatedBy)
                .HasMaxLength(450);

            builder.HasOne(x => x.DataProvider)
                .WithMany(x => x.Widgets)
                .HasForeignKey(x => x.DataProviderID)
                .OnDelete(DeleteBehavior.Restrict);
        }
    }
}
