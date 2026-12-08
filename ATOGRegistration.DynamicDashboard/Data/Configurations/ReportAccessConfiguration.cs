using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ATOGRegistration.DynamicDashboard.Data.Entities;

namespace ATOGRegistration.DynamicDashboard.Data.Configurations
{
    internal class ReportAccessConfiguration : IEntityTypeConfiguration<ReportAccess>
    {
        public void Configure(EntityTypeBuilder<ReportAccess> builder)
        {
            builder.ToTable("ReportAccess", "dashboard",
                table => table.HasCheckConstraint(
                    "CK_DynamicDashboardReportAccess_AccessType",
                    "[AccessType] IN ('Role', 'User')"));

            builder.HasKey(x => x.ReportAccessID);

            builder.Property(x => x.AccessType)
                .HasMaxLength(20)
                .IsRequired();

            builder.Property(x => x.SubjectID)
                .HasMaxLength(150)
                .IsRequired();

            builder.Property(x => x.TransDate)
                .HasDefaultValueSql("GETUTCDATE()")
                .IsRequired();

            builder.Property(x => x.LastUpdatedBy)
                .HasMaxLength(256);

            builder.HasOne(x => x.Report)
                .WithMany(x => x.AccessRules)
                .HasForeignKey(x => x.ReportID)
                .OnDelete(DeleteBehavior.Cascade);

            builder.HasIndex(x => new
            {
                x.ReportID,
                x.AccessType,
                x.SubjectID
            }).IsUnique();
        }
    }
}
