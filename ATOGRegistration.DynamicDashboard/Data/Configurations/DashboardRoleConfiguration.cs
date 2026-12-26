using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ATOGRegistration.DynamicDashboard.Data.Entities;
namespace ATOGRegistration.DynamicDashboard.Data.Configurations
{
    internal class DashboardRoleConfiguration : IEntityTypeConfiguration<DashboardRole>
    {
        public void Configure(EntityTypeBuilder<DashboardRole> builder)
        {
            builder.ToTable("Roles", "dashboard");

            builder.HasKey(x => new { x.DashboardID, x.Role });

            builder.Property(x => x.Role)
                .HasMaxLength(256)
                .IsRequired();

            builder.HasOne(x => x.Dashboard)
                .WithMany(x => x.Roles)
                .HasForeignKey(x => x.DashboardID)
                .OnDelete(DeleteBehavior.Cascade);
        }
    }
}
