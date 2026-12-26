using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ATOGRegistration.Workflow.Models.Entities;

namespace ATOGRegistration.Workflow.Data.Configurations
{
    public class utblWfOrgUnitConfiguration : IEntityTypeConfiguration<utblWfOrgUnit>
    {
        public void Configure(EntityTypeBuilder<utblWfOrgUnit> entity)
        {
            entity.ToTable("utblWfOrgUnits");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Code).HasMaxLength(50).IsRequired();
            entity.Property(x => x.Name).HasMaxLength(200).IsRequired();
            entity.Property(x => x.Kind).HasMaxLength(50);
            entity.Property(x => x.MasterCode).HasMaxLength(100);
            entity.Property(x => x.MasterItemId).HasMaxLength(50);
            entity.Property(x => x.CreatedOn).HasDefaultValueSql("GETUTCDATE()");
            entity.HasIndex(x => x.Code).IsUnique();
            entity.HasIndex(x => x.ParentId);
            entity.HasIndex(x => new { x.MasterCode, x.MasterItemId });

            entity.HasOne(x => x.Parent)
                .WithMany()
                .HasForeignKey(x => x.ParentId)
                .OnDelete(DeleteBehavior.Restrict);
        }
    }

    public class utblWfDesignationConfiguration : IEntityTypeConfiguration<utblWfDesignation>
    {
        public void Configure(EntityTypeBuilder<utblWfDesignation> entity)
        {
            entity.ToTable("utblWfDesignations");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Code).HasMaxLength(50).IsRequired();
            entity.Property(x => x.Name).HasMaxLength(200).IsRequired();
            entity.Property(x => x.MasterItemId).HasMaxLength(50);
            entity.Property(x => x.CreatedOn).HasDefaultValueSql("GETUTCDATE()");
            entity.HasIndex(x => x.Code).IsUnique();
        }
    }

    public class utblWfUserPostingConfiguration : IEntityTypeConfiguration<utblWfUserPosting>
    {
        public void Configure(EntityTypeBuilder<utblWfUserPosting> entity)
        {
            entity.ToTable("utblWfUserPostings");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.UserId).HasMaxLength(450).IsRequired();
            entity.Property(x => x.CreatedById).HasMaxLength(450);
            entity.Property(x => x.CreatedOn).HasDefaultValueSql("GETUTCDATE()");
            entity.HasIndex(x => x.UserId);
            entity.HasIndex(x => x.OrgUnitId);
            entity.HasIndex(x => x.DesignationId);

            // Users live in the host or the built-in directory, so there is no foreign key to them
            entity.HasOne(x => x.OrgUnit)
                .WithMany()
                .HasForeignKey(x => x.OrgUnitId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(x => x.Designation)
                .WithMany()
                .HasForeignKey(x => x.DesignationId)
                .OnDelete(DeleteBehavior.Restrict);
        }
    }
}
