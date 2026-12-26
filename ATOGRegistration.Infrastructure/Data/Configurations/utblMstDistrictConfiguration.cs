namespace ATOGRegistration.Infrastructure.Data.Configurations
{
    using Microsoft.EntityFrameworkCore;
    using Microsoft.EntityFrameworkCore.Metadata.Builders;
    using ATOGRegistration.Domain.Entities;

    public class utblMstDistrictConfiguration : IEntityTypeConfiguration<utblMstDistrict>
    {
        public void Configure(EntityTypeBuilder<utblMstDistrict> entity)
        {
            entity.ToTable("utblMstDistricts", "dbo");

            entity.HasKey(x => x.DistrictID);

            entity.Property(x => x.DistrictID)
                .ValueGeneratedOnAdd();

            entity.Property(x => x.DistrictName)
                .HasMaxLength(50)
                .IsUnicode(false)
                .IsRequired();

            entity.Property(x => x.LastUpdatedBy)
                .HasMaxLength(128)
                .IsRequired();

            entity.Property(x => x.TransDate)
                .IsRequired();

            entity.Property(x => x.IsActive)
                .HasDefaultValue(true)
                .IsRequired();
        }
    }
}
