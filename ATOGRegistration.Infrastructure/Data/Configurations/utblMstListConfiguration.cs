using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ATOGRegistration.Domain.Entities;

namespace ATOGRegistration.Infrastructure.Data.Configurations
{
    public class utblMstListConfiguration : IEntityTypeConfiguration<utblMstList>
    {
        public void Configure(EntityTypeBuilder<utblMstList> entity)
        {
            entity.ToTable("utblMstLists", "dbo");
            entity.HasKey(x => x.ListID);
            entity.Property(x => x.ListID).ValueGeneratedOnAdd();
            entity.Property(x => x.Code).HasMaxLength(50).IsRequired();
            entity.Property(x => x.Name).HasMaxLength(100).IsRequired();
            entity.Property(x => x.ParentMaster).HasMaxLength(50);
            entity.Property(x => x.BuiltIn).HasMaxLength(50);
            entity.Property(x => x.LastUpdatedBy).HasMaxLength(128).IsRequired();
            entity.Property(x => x.IsActive).HasDefaultValue(true);
            entity.HasIndex(x => x.Code).IsUnique();

            entity.HasOne(x => x.ParentList)
                .WithMany()
                .HasForeignKey(x => x.ParentListID)
                .OnDelete(DeleteBehavior.Restrict);
        }
    }

    public class utblMstListItemConfiguration : IEntityTypeConfiguration<utblMstListItem>
    {
        public void Configure(EntityTypeBuilder<utblMstListItem> entity)
        {
            entity.ToTable("utblMstListItems", "dbo");
            entity.HasKey(x => x.ItemID);
            entity.Property(x => x.ItemID).ValueGeneratedOnAdd();
            entity.Property(x => x.Code).HasMaxLength(50);
            entity.Property(x => x.Name).HasMaxLength(200).IsRequired();
            entity.Property(x => x.LastUpdatedBy).HasMaxLength(128).IsRequired();
            entity.Property(x => x.IsActive).HasDefaultValue(true);
            entity.HasIndex(x => new { x.ListID, x.ParentItemID });
            entity.HasIndex(x => new { x.ListID, x.ParentMasterItemID });
            entity.HasIndex(x => new { x.ListID, x.Code }).IsUnique().HasFilter("[Code] IS NOT NULL");
            // Long lists: search and the active filter, by name
            entity.HasIndex(x => new { x.ListID, x.IsActive, x.Name });

            entity.HasOne(x => x.List)
                .WithMany()
                .HasForeignKey(x => x.ListID)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(x => x.ParentItem)
                .WithMany()
                .HasForeignKey(x => x.ParentItemID)
                .OnDelete(DeleteBehavior.Restrict);
        }
    }

    public class utblMstListManagerConfiguration : IEntityTypeConfiguration<utblMstListManager>
    {
        public void Configure(EntityTypeBuilder<utblMstListManager> entity)
        {
            entity.ToTable("utblMstListManagers", "dbo");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.RoleName).HasMaxLength(256);
            entity.Property(x => x.UserId).HasMaxLength(128);
            entity.Property(x => x.CreatedBy).HasMaxLength(128).IsRequired();
            entity.HasIndex(x => x.ListID);
            entity.HasIndex(x => x.UserId);
            entity.HasIndex(x => x.RoleName);

            entity.HasOne(x => x.List)
                .WithMany()
                .HasForeignKey(x => x.ListID)
                .OnDelete(DeleteBehavior.Cascade);
        }
    }

    public class utblFormDocumentRuleConfiguration : IEntityTypeConfiguration<utblFormDocumentRule>
    {
        public void Configure(EntityTypeBuilder<utblFormDocumentRule> entity)
        {
            entity.ToTable("utblFormDocumentRules", "dbo");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.ServiceCode).HasMaxLength(50).IsRequired();
            entity.Property(x => x.DocumentCode).HasMaxLength(50);
            entity.Property(x => x.DocumentName).HasMaxLength(200);
            entity.Property(x => x.Description).HasMaxLength(500);
            entity.Property(x => x.TemplatePath).HasMaxLength(500);
            entity.Property(x => x.TemplateName).HasMaxLength(200);
            entity.Property(x => x.Condition).HasMaxLength(1000);
            entity.Property(x => x.ItemsQuestion).HasMaxLength(100);
            entity.Property(x => x.ItemsList).HasMaxLength(100);
            entity.Property(x => x.ItemsAttribute).HasMaxLength(100);
            entity.Property(x => x.LastUpdatedBy).HasMaxLength(128).IsRequired();
            entity.Property(x => x.IsActive).HasDefaultValue(true);
            entity.HasIndex(x => x.ServiceCode);
        }
    }
}
