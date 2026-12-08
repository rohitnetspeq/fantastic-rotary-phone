using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ATOGRegistration.Domain.Entities;

namespace ATOGRegistration.Infrastructure.Data.Configurations
{
    public class utblOfficialZoneMappingConfiguration
    : IEntityTypeConfiguration<utblOfficialZoneMapping>
    {
        public void Configure(EntityTypeBuilder<utblOfficialZoneMapping> entity)
        {
            entity.ToTable("utblOfficialZoneMappings");

            entity.HasKey(x => x.OfficialZoneMappingID);

            entity.Property(x => x.OfficialZoneMappingID)
                .ValueGeneratedOnAdd();

            entity.Property(x => x.OfficialID)
                .HasMaxLength(450)
                .IsRequired();

            entity.Property(x => x.ZoneLevel)
                .IsRequired();

            entity.Property(x => x.DistrictID)
                .IsRequired(false);

            entity.Property(x => x.BlockID)
                .IsRequired(false);

            entity.Property(x => x.GPUID)
                .IsRequired(false);

            entity.Property(x => x.LastUpdatedBy)
                .HasMaxLength(450)
                .IsRequired(false);

            entity.Property(x => x.TransDate)
                .HasColumnType("datetime2(7)")
                .HasDefaultValueSql("GETUTCDATE()")
                .IsRequired();

            // Official
            entity.HasOne<IdentityUser>()
                .WithMany()
                .HasForeignKey(x => x.OfficialID)
                .OnDelete(DeleteBehavior.Cascade);

            // District
            entity.HasOne(x => x.District)
                .WithMany()
                .HasForeignKey(x => x.DistrictID)
                .HasConstraintName(
                    "FK_utblOfficialZoneMappings_utblMstDistricts_DistrictID")
                .OnDelete(DeleteBehavior.SetNull);

            // Block
            entity.HasOne(x => x.Block)
                .WithMany()
                .HasForeignKey(x => x.BlockID)
                .HasConstraintName(
                    "FK_utblOfficialZoneMappings_utblMstBlocks_BlockID")
                .OnDelete(DeleteBehavior.SetNull);

            // GPU
            entity.HasOne(x => x.GPU)
                .WithMany()
                .HasForeignKey(x => x.GPUID)
                .HasConstraintName(
                    "FK_utblOfficialZoneMappings_utblMstGPUs_GPUID")
                .OnDelete(DeleteBehavior.SetNull);
        }
    }
}
