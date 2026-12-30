using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ATOGRegistration.Domain.Entities;

namespace ATOGRegistration.Infrastructure.Data.Configurations
{
    public class utblUserProfileConfiguration : IEntityTypeConfiguration<utblUserProfile>
    {
        public void Configure(EntityTypeBuilder<utblUserProfile> entity)
        {
            entity.ToTable("utblUserProfiles");
            entity.HasKey(e => e.UserId);
            entity.Property(e => e.UserId).HasMaxLength(450).ValueGeneratedNever();
            entity.Property(e => e.Name).HasMaxLength(200).IsRequired();
            entity.Property(e => e.UserName).HasMaxLength(256);
            entity.Property(e => e.Email).HasMaxLength(256);
            entity.Property(e => e.PhoneNumber).HasMaxLength(20);
            entity.Property(e => e.CreatedOn).HasColumnType("datetime2(7)").HasDefaultValueSql("SYSUTCDATETIME()");
            entity.Property(e => e.LastSignInOn).HasColumnType("datetime2(7)");
        }
    }
}
