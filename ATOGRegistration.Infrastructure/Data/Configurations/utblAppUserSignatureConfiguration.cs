using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ATOGRegistration.Domain.Entities;

namespace ATOGRegistration.Infrastructure.Data.Configurations
{
    public class utblAppUserSignatureConfiguration : IEntityTypeConfiguration<utblAppUserSignature>
    {
        public void Configure(EntityTypeBuilder<utblAppUserSignature> entity)
        {
            entity.ToTable("utblAppUserSignatures");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.UserId).HasMaxLength(450).IsRequired();
            entity.Property(e => e.Kind).HasConversion<byte>();
            entity.Property(e => e.Image).IsRequired();
            entity.Property(e => e.ContentType).HasMaxLength(50).IsRequired();
            entity.Property(e => e.UploadedById).HasMaxLength(450).IsRequired();
            entity.Property(e => e.ReplacedById).HasMaxLength(450);
            // One image in use per officer and kind; the replaced ones stay
            entity.HasIndex(e => new { e.UserId, e.Kind }).IsUnique().HasFilter("[ReplacedOn] IS NULL");
        }
    }
}
