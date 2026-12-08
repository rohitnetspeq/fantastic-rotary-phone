using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ATOGRegistration.Domain.Entities.Permission;

namespace ATOGRegistration.Infrastructure.Data.Configurations
{
    /// <summary>Matches the existing utblAppPermissions table.</summary>
    public class utblAppPermissionConfiguration : IEntityTypeConfiguration<utblAppPermission>
    {
        public void Configure(EntityTypeBuilder<utblAppPermission> builder)
        {
            builder.ToTable("utblAppPermissions");
            builder.HasKey(x => x.PermissionID);
            builder.Property(x => x.PermissionKey).HasColumnType("varchar(128)").IsRequired();
            builder.Property(x => x.Description).IsRequired();
            builder.Property(x => x.Category).HasMaxLength(256).IsRequired();
        }
    }
}
