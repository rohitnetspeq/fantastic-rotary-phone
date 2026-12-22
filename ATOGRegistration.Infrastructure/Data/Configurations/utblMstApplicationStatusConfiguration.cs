using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ATOGRegistration.Domain.Entities;

namespace ATOGRegistration.Infrastructure.Data.Configurations
{
    /// <summary>Table created by Data/Scripts/20261016_ApplicationStatusMaster.sql.</summary>
    public class utblMstApplicationStatusConfiguration : IEntityTypeConfiguration<utblMstApplicationStatus>
    {
        public void Configure(EntityTypeBuilder<utblMstApplicationStatus> builder)
        {
            builder.ToTable("utblMstApplicationStatuses");
            builder.HasKey(x => x.StatusID);
            builder.Property(x => x.StatusID).ValueGeneratedOnAdd();
            builder.Property(x => x.Name).HasMaxLength(100).IsRequired();
            builder.HasIndex(x => x.Name).IsUnique();
            builder.Property(x => x.Color).HasMaxLength(20).IsRequired();
            builder.Property(x => x.CreatedById).HasMaxLength(450);
            builder.Property(x => x.LastModifiedById).HasMaxLength(450);
        }
    }
}
