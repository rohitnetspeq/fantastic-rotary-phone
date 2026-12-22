using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ATOGRegistration.Domain.Entities;

namespace ATOGRegistration.Infrastructure.Data.Configurations
{
    public class utblMstDisabilityTypeConfiguration : IEntityTypeConfiguration<utblMstDisabilityType>
    {
        public void Configure(EntityTypeBuilder<utblMstDisabilityType> entity)
        {
            entity.ToTable("utblMstDisabilityTypes", "dbo");

            entity.HasKey(x => x.DisabilityTypeID);

            entity.Property(x => x.DisabilityTypeID)
                .ValueGeneratedOnAdd();

            entity.Property(x => x.Name)
                .HasMaxLength(50)
                .IsUnicode(false)
                .IsRequired();

            // Nullable in the database (rows from before it was filled in have none)
            entity.Property(x => x.LastUpdatedBy)
                .HasMaxLength(128);

            entity.Property(x => x.TransDate)
                .IsRequired();

            entity.Property(x => x.IsActive)
                .HasDefaultValue(true)
                .IsRequired();
        }
    }
}
