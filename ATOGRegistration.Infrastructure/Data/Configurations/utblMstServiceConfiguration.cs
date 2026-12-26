using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ATOGRegistration.Domain.Entities;

namespace ATOGRegistration.Infrastructure.Data.Configurations
{
    public class utblMstServiceConfiguration
    : IEntityTypeConfiguration<utblMstService>
    {
        public void Configure(EntityTypeBuilder<utblMstService> builder)
        {
            builder.ToTable("utblMstServices");

            builder.HasKey(x => x.ServiceID);

            builder.Property(x => x.ServiceID)
                .ValueGeneratedOnAdd();

            builder.Property(x => x.Name)
                .HasMaxLength(255)
                .IsUnicode(false)
                .IsRequired();

            builder.Property(x => x.TransDate)
                .HasDefaultValueSql("sysutcdatetime()")
                .IsRequired();

            builder.Property(x => x.LastUpdatedBy)
                .HasMaxLength(450);

            builder.Property(x => x.IsActive)
                .HasDefaultValue(true)
                .IsRequired();
        }
    }
}
