using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ATOGRegistration.Domain.Entities;

namespace ATOGRegistration.Infrastructure.Data.Configurations
{
    public class utblMstCaregiverTypeConfiguration
    : IEntityTypeConfiguration<utblMstCaregiverType>
    {
        public void Configure(EntityTypeBuilder<utblMstCaregiverType> builder)
        {
            builder.ToTable("utblMstCaregiverTypes");

            builder.HasKey(x => x.CaregiverTypeID);

            builder.Property(x => x.CaregiverTypeID)
                .ValueGeneratedOnAdd();

            builder.Property(x => x.Name)
                .HasMaxLength(255)
                .IsUnicode(false)
                .IsRequired();

            builder.Property(x => x.IsPaid)
                .HasDefaultValue(true)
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
