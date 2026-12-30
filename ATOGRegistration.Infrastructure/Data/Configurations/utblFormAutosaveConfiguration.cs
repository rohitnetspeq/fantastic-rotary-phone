using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ATOGRegistration.Domain.Entities;

namespace ATOGRegistration.Infrastructure.Data.Configurations
{
    public class utblFormAutosaveConfiguration : IEntityTypeConfiguration<utblFormAutosave>
    {
        public void Configure(EntityTypeBuilder<utblFormAutosave> entity)
        {
            entity.ToTable("utblFormAutosaves");

            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).ValueGeneratedOnAdd();

            entity.Property(x => x.UserId).HasMaxLength(450).IsRequired();
            entity.Property(x => x.Scope).HasMaxLength(200).IsRequired();
            entity.Property(x => x.DataJson).IsRequired();
            entity.Property(x => x.SavedOn).IsRequired();

            // One draft per user and form being filled
            entity.HasIndex(x => new { x.UserId, x.Scope }).IsUnique();
        }
    }
}
