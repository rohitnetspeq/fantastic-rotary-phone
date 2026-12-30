using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ATOGRegistration.Domain.Entities;

namespace ATOGRegistration.Infrastructure.Data.Configurations
{
    public class utblAppHandoverConfiguration : IEntityTypeConfiguration<utblAppHandover>
    {
        public void Configure(EntityTypeBuilder<utblAppHandover> entity)
        {
            entity.ToTable("utblAppHandovers");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.ApplicationId).HasMaxLength(100).IsRequired();
            entity.Property(e => e.ApplicationNumber).HasMaxLength(100);
            entity.Property(e => e.RequestedById).HasMaxLength(450).IsRequired();
            entity.Property(e => e.RequestedByName).HasMaxLength(200);
            entity.Property(e => e.RequestedCscId).HasMaxLength(50);
            entity.Property(e => e.FromUserId).HasMaxLength(450).IsRequired();
            entity.Property(e => e.MobileMasked).HasMaxLength(20);
            entity.Property(e => e.CodeHash).HasMaxLength(64).IsRequired();
            entity.Property(e => e.Status).HasConversion<byte>();
            entity.HasIndex(e => new { e.ApplicationId, e.CreatedOn });
            entity.HasIndex(e => new { e.RequestedById, e.CreatedOn });
        }
    }
}
