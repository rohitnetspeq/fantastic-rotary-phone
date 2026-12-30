using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ATOGRegistration.Domain.Entities.Permission;

namespace ATOGRegistration.Infrastructure.Data.Configurations
{
    /// <summary>Matches the existing utblAppUserPermissions table (varchar keys, so lookups can use its indexes).</summary>
    public class utblAppUserPermissionConfiguration : IEntityTypeConfiguration<utblAppUserPermission>
    {
        public void Configure(EntityTypeBuilder<utblAppUserPermission> builder)
        {
            builder.ToTable("utblAppUserPermissions");
            builder.HasKey(x => x.Id);
            builder.Property(x => x.UserId).HasColumnType("varchar(128)").IsRequired();
            builder.Property(x => x.PermissionKey).HasColumnType("varchar(128)").IsRequired();
            builder.Property(x => x.GrantedBy).HasMaxLength(128).IsRequired();
            builder.Property(x => x.GrantedAt).HasColumnType("datetime");
        }
    }
}
