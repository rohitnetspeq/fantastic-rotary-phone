using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ATOGRegistration.CMS.Models;

namespace ATOGRegistration.CMS.Data.Configurations
{
    public class LandingSectionConfiguration : IEntityTypeConfiguration<LandingSection>
    {
        public void Configure(EntityTypeBuilder<LandingSection> entity)
        {
            entity.ToTable("utblLandingSections");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).UseIdentityColumn();
            entity.Property(x => x.Key).HasMaxLength(40).IsRequired();
            entity.HasIndex(x => x.Key).IsUnique();
            entity.HasIndex(x => x.IsRequired).IsUnique().HasFilter("[IsRequired] = 1");
            entity.Property(x => x.UpdatedBy).HasMaxLength(450).IsRequired();
            entity.Property(x => x.PublishedBy).HasMaxLength(450);
            entity.Property(x => x.RowVersion).IsRowVersion();
            entity.HasOne<LandingSectionRevision>().WithMany()
                .HasForeignKey(x => new { x.Id, x.DraftRevisionId })
                .HasPrincipalKey(x => new { x.SectionId, x.Id })
                .OnDelete(DeleteBehavior.NoAction);
            entity.HasOne<LandingSectionRevision>().WithMany()
                .HasForeignKey(x => new { x.Id, x.PublishedRevisionId })
                .HasPrincipalKey(x => new { x.SectionId, x.Id })
                .OnDelete(DeleteBehavior.NoAction);
        }
    }

    public class LandingSectionRevisionConfiguration : IEntityTypeConfiguration<LandingSectionRevision>
    {
        public void Configure(EntityTypeBuilder<LandingSectionRevision> entity)
        {
            entity.ToTable("utblLandingSectionRevisions");
            entity.HasKey(x => x.Id);
            entity.HasAlternateKey(x => new { x.SectionId, x.Id });
            entity.HasOne(x => x.Section).WithMany(x => x.Revisions).HasForeignKey(x => x.SectionId).OnDelete(DeleteBehavior.Cascade);
            entity.Property(x => x.Title).HasMaxLength(200).IsRequired();
            entity.Property(x => x.Subtitle).HasMaxLength(500);
            entity.Property(x => x.Eyebrow).HasMaxLength(200);
            entity.Property(x => x.Layout).HasMaxLength(40).IsRequired();
            entity.Property(x => x.ContentJson).IsRequired();
            entity.Property(x => x.NavigationLabel).HasMaxLength(200);
            entity.Property(x => x.CreatedBy).HasMaxLength(450).IsRequired();
        }
    }

    public class LandingDetailPageRevisionConfiguration : IEntityTypeConfiguration<LandingDetailPageRevision>
    {
        public void Configure(EntityTypeBuilder<LandingDetailPageRevision> entity)
        {
            entity.ToTable("utblLandingDetailPageRevisions");
            entity.HasKey(x => x.Id);
            entity.HasOne(x => x.SectionRevision).WithMany(x => x.DetailPages).HasForeignKey(x => x.SectionRevisionId).OnDelete(DeleteBehavior.Cascade);
            entity.Property(x => x.Key).HasMaxLength(40).IsRequired();
            entity.HasIndex(x => new { x.SectionRevisionId, x.Key }).IsUnique();
            entity.Property(x => x.Title).HasMaxLength(200).IsRequired();
            entity.Property(x => x.Html).IsRequired();
        }
    }

    public class LandingAssetConfiguration : IEntityTypeConfiguration<LandingAsset>
    {
        public void Configure(EntityTypeBuilder<LandingAsset> entity)
        {
            entity.ToTable("utblLandingAssets");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Key).HasMaxLength(40).IsRequired();
            entity.HasIndex(x => x.Key).IsUnique();
            entity.Property(x => x.OriginalFileName).HasMaxLength(255).IsRequired();
            entity.Property(x => x.ContentType).HasMaxLength(150).IsRequired();
            entity.Property(x => x.PrivatePath).HasMaxLength(500).IsRequired();
            entity.Property(x => x.PublishedPath).HasMaxLength(500);
            entity.Property(x => x.CreatedBy).HasMaxLength(450).IsRequired();
        }
    }

    public class LandingRevisionAssetConfiguration : IEntityTypeConfiguration<LandingRevisionAsset>
    {
        public void Configure(EntityTypeBuilder<LandingRevisionAsset> entity)
        {
            entity.ToTable("utblLandingRevisionAssets");
            entity.HasKey(x => new { x.SectionRevisionId, x.AssetId });
            entity.HasOne(x => x.SectionRevision).WithMany(x => x.Assets).HasForeignKey(x => x.SectionRevisionId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(x => x.Asset).WithMany(x => x.Revisions).HasForeignKey(x => x.AssetId).OnDelete(DeleteBehavior.Restrict);
        }
    }
}
