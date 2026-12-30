using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ATOGRegistration.Domain.Entities;

namespace ATOGRegistration.Infrastructure.Data.Configurations
{
    public class utblGenSiteBrandingConfiguration : IEntityTypeConfiguration<utblGenSiteBranding>
    {
        public void Configure(EntityTypeBuilder<utblGenSiteBranding> entity)
        {
            entity.ToTable("utblGenSiteBrandings");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).ValueGeneratedNever();
            entity.Property(e => e.ShortName).HasMaxLength(60).IsRequired();
            entity.Property(e => e.Tagline).HasMaxLength(120);
            entity.Property(e => e.FullName).HasMaxLength(200);
            entity.Property(e => e.DepartmentName).HasMaxLength(200);
            entity.Property(e => e.LoginDescription).HasMaxLength(1000);
            entity.Property(e => e.BrowserTitle).HasMaxLength(120);
            entity.Property(e => e.FooterText).HasMaxLength(200);
            entity.Property(e => e.LogoInitials).HasMaxLength(3);
            entity.Property(e => e.LogoContentType).HasMaxLength(50);
            entity.Property(e => e.LastModifiedById).HasMaxLength(450);
            entity.Property(e => e.LastModifiedOn).HasColumnType("datetime2");
        }
    }
}
