using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ATOGRegistration.Workflow.Models.Entities;

namespace ATOGRegistration.Workflow.Data.Configurations
{
    public class utblWfServiceConfiguration : IEntityTypeConfiguration<utblWfService>
    {
        public void Configure(EntityTypeBuilder<utblWfService> entity)
        {
            entity.ToTable("utblWfServices");
            entity.HasKey(x => x.Id);

            entity.Property(x => x.Code).HasMaxLength(50).IsRequired();
            entity.Property(x => x.Name).HasMaxLength(200).IsRequired();
            entity.Property(x => x.Description).HasMaxLength(1000);
            entity.Property(x => x.FormId).HasMaxLength(450);
            entity.Property(x => x.WorkflowCode).HasMaxLength(50).IsRequired();
            entity.Property(x => x.OnJurisdictionChange).HasMaxLength(20);
            entity.Property(x => x.CreatedById).HasMaxLength(450).IsRequired();
            entity.Property(x => x.LastModifiedById).HasMaxLength(450);
            entity.Property(x => x.CreatedOn).HasDefaultValueSql("GETUTCDATE()");

            entity.HasIndex(x => x.Code).IsUnique();
            entity.HasIndex(x => x.FormId);
        }
    }

    public class utblWfServiceDistrictWorkflowConfiguration : IEntityTypeConfiguration<utblWfServiceDistrictWorkflow>
    {
        public void Configure(EntityTypeBuilder<utblWfServiceDistrictWorkflow> entity)
        {
            entity.ToTable("utblWfServiceDistrictWorkflows");
            entity.HasKey(x => x.Id);

            entity.Property(x => x.WorkflowCode).HasMaxLength(50).IsRequired();
            entity.Property(x => x.OnJurisdictionChange).HasMaxLength(20);
            entity.Property(x => x.CreatedById).HasMaxLength(450).IsRequired();
            entity.Property(x => x.CreatedOn).HasDefaultValueSql("GETUTCDATE()");

            entity.HasOne(x => x.Service)
                .WithMany(s => s.DistrictWorkflows)
                .HasForeignKey(x => x.ServiceId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasIndex(x => new { x.ServiceId, x.DistrictID }).IsUnique();
            entity.HasIndex(x => x.WorkflowCode);
        }
    }

    public class utblWfDefinitionConfiguration : IEntityTypeConfiguration<utblWfDefinition>
    {
        public void Configure(EntityTypeBuilder<utblWfDefinition> entity)
        {
            entity.ToTable("utblWfDefinitions");
            entity.HasKey(x => x.Id);

            entity.Property(x => x.Code).HasMaxLength(50).IsRequired();
            entity.Property(x => x.Name).HasMaxLength(200).IsRequired();
            entity.Property(x => x.Description).HasMaxLength(1000);
            entity.Property(x => x.DefinitionJson).IsRequired();
            entity.Property(x => x.CreatedById).HasMaxLength(450).IsRequired();
            entity.Property(x => x.LastModifiedById).HasMaxLength(450);
            entity.Property(x => x.PublishedById).HasMaxLength(450);
            entity.Property(x => x.CreatedOn).HasDefaultValueSql("GETUTCDATE()");
            entity.Property(x => x.RowVersion).IsRowVersion();

            entity.HasIndex(x => new { x.Code, x.Version }).IsUnique();

            // Only one published version per code can be the one new instances start on
            entity.HasIndex(x => x.Code)
                .IsUnique()
                .HasFilter("[IsLatestPublished] = 1")
                .HasDatabaseName("UX_utblWfDefinitions_Code_LatestPublished");
        }
    }
}
