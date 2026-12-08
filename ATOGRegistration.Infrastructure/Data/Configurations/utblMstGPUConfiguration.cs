using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ATOGRegistration.Domain.Entities;

namespace ATOGRegistration.Infrastructure.Data.Configurations
{
    public class utblMstGPUConfiguration : IEntityTypeConfiguration<utblMstGPU>
    {
        public void Configure(EntityTypeBuilder<utblMstGPU> entity)
        {
            entity.ToTable("utblMstGPUs", "dbo");

            entity.HasKey(x => x.GPUID);

            entity.Property(x => x.GPUID)
                .ValueGeneratedOnAdd();

            entity.Property(x => x.GPUName)
                .HasMaxLength(50)
                .IsUnicode(false)
                .IsRequired();

            entity.Property(x => x.LastUpdatedBy)
                .HasMaxLength(128)
                .IsRequired();

            entity.Property(x => x.TransDate)
                .IsRequired()
                .HasDefaultValueSql("sysutcdatetime()")
                .ValueGeneratedOnAdd();

            entity.Property(x => x.IsActive)
                .HasDefaultValue(true)
                .IsRequired();

            entity.HasOne(x => x.District)
                .WithMany(x => x.GPUs)
                .HasForeignKey(x => x.DistrictID)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(x => x.Block)
                .WithMany(x => x.GPUs)
                .HasForeignKey(x => x.BlockID)
                .OnDelete(DeleteBehavior.Restrict);
        }
    }
}
