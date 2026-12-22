using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ATOGRegistration.Domain.Entities;

namespace ATOGRegistration.Infrastructure.Data.Configurations
{
    public class utblMstBlockConfiguration : IEntityTypeConfiguration<utblMstBlock>
    {
        public void Configure(EntityTypeBuilder<utblMstBlock> entity)
        {
            entity.ToTable("utblMstBlocks", "dbo");

            entity.HasKey(x => x.BlockID);

            entity.Property(x => x.BlockID)
                .ValueGeneratedOnAdd();

            entity.Property(x => x.BlockName)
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

            entity.HasOne(x => x.District)
                .WithMany(x => x.Blocks)
                .HasForeignKey(x => x.DistrictID)
                .OnDelete(DeleteBehavior.Restrict);
        }
    }
}
