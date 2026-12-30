using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ATOGRegistration.Domain.Entities;

namespace ATOGRegistration.Infrastructure.Data.Configurations
{
    /// <summary>Matches the existing utblGenAuditLogs table (varchar columns, datetime, nullable text).</summary>
    public class utblGenAuditLogConfiguration : IEntityTypeConfiguration<utblGenAuditLog>
    {
        public void Configure(EntityTypeBuilder<utblGenAuditLog> builder)
        {
            builder.ToTable("utblGenAuditLogs");
            builder.HasKey(x => x.AuditLogID);
            builder.Property(x => x.AuditLogID).HasColumnType("varchar(128)");
            builder.Property(x => x.TimeStamp).HasColumnType("datetime");
            builder.Property(x => x.SourceName).HasColumnType("varchar(128)").IsRequired(false);
            builder.Property(x => x.IDCode).HasColumnType("varchar(128)").IsRequired(false);
            builder.Property(x => x.Action).HasColumnType("varchar(max)").IsRequired(false);
            builder.Property(x => x.Status).HasColumnType("varchar(128)").IsRequired(false);
            builder.Property(x => x.IPAddress).HasColumnType("varchar(50)").IsRequired(false);
            builder.Property(x => x.ActionTakenBy).HasMaxLength(450).IsRequired(false);
            builder.Property(x => x.ActionTakenByName).HasColumnType("varchar(128)").IsRequired(false);
        }
    }
}
