using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ATOGRegistration.CMS.Models;

namespace ATOGRegistration.CMS.Data.Configurations
{
    public class WebsitePolicyConfiguration : IEntityTypeConfiguration<WebsitePolicy>
    {
        public void Configure(EntityTypeBuilder<WebsitePolicy> entity)
        {
            entity.ToTable("utblWebsitePolicies");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Key).HasMaxLength(40).IsRequired();
            entity.HasIndex(x => x.Key).IsUnique();
            entity.Property(x => x.DraftTitle).HasMaxLength(200).IsRequired();
            entity.Property(x => x.DraftHtml).IsRequired();
            entity.Property(x => x.PublishedTitle).HasMaxLength(200);
            entity.Property(x => x.UpdatedBy).HasMaxLength(450).IsRequired();
            entity.Property(x => x.PublishedBy).HasMaxLength(450);
            entity.Property(x => x.RowVersion).IsRowVersion();
        }
    }
}
