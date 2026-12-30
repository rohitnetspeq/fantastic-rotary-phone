using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ATOGRegistration.Workflow.Models.Entities;
using ATOGRegistration.Workflow.Models.Enums;

namespace ATOGRegistration.Workflow.Data.Configurations
{
    public class utblWfJurisdictionLevelConfiguration : IEntityTypeConfiguration<utblWfJurisdictionLevel>
    {
        public void Configure(EntityTypeBuilder<utblWfJurisdictionLevel> entity)
        {
            entity.ToTable("utblWfJurisdictionLevels");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Code).HasMaxLength(50).IsRequired();
            entity.Property(x => x.Name).HasMaxLength(100).IsRequired();
            entity.Property(x => x.MasterCode).HasMaxLength(50).IsRequired();
            entity.Property(x => x.CreatedOn).HasDefaultValueSql("GETUTCDATE()");
            entity.HasIndex(x => x.Code).IsUnique();
            entity.HasIndex(x => x.MasterCode).IsUnique();
            entity.HasIndex(x => x.LegacyLevel).IsUnique().HasFilter("[LegacyLevel] IS NOT NULL");

            entity.HasOne(x => x.ParentLevel)
                .WithMany()
                .HasForeignKey(x => x.ParentLevelId)
                .OnDelete(DeleteBehavior.Restrict);

            // The levels existing workflows use: District → Block → GPU (the host's fixed masters), District → Office →
            // Location (the host's master lists "processing-office" and "processing-location")
            var created = new DateTime(2026, 11, 25, 0, 0, 0, DateTimeKind.Utc);
            entity.HasData(
                new utblWfJurisdictionLevel { Id = 1, Code = "district", Name = "District", LegacyLevel = WfZoneLevel.District, MasterCode = "district", SortOrder = 10, CreatedOn = created },
                new utblWfJurisdictionLevel { Id = 2, Code = "block", Name = "Block", ParentLevelId = 1, LegacyLevel = WfZoneLevel.Block, MasterCode = "block", SortOrder = 20, CreatedOn = created },
                new utblWfJurisdictionLevel { Id = 3, Code = "gpu", Name = "GPU", ParentLevelId = 2, LegacyLevel = WfZoneLevel.GPU, MasterCode = "gpu", SortOrder = 30, CreatedOn = created },
                new utblWfJurisdictionLevel { Id = 4, Code = "office", Name = "Office (to be issued from)", ParentLevelId = 1, MasterCode = "processing-office", SortOrder = 40, CreatedOn = created },
                new utblWfJurisdictionLevel { Id = 5, Code = "location", Name = "Location code", ParentLevelId = 4, MasterCode = "processing-location", SortOrder = 50, CreatedOn = created });
        }
    }

    public class utblWfJurisdictionValueConfiguration : IEntityTypeConfiguration<utblWfJurisdictionValue>
    {
        public void Configure(EntityTypeBuilder<utblWfJurisdictionValue> entity)
        {
            entity.ToTable("utblWfJurisdictionValues");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Code).HasMaxLength(50);
            entity.Property(x => x.Name).HasMaxLength(200).IsRequired();
            entity.Property(x => x.ExternalId).HasMaxLength(50);
            entity.Property(x => x.CreatedOn).HasDefaultValueSql("GETUTCDATE()");
            entity.HasIndex(x => new { x.LevelId, x.ParentId });
            entity.HasIndex(x => new { x.LevelId, x.ExternalId }).IsUnique().HasFilter("[ExternalId] IS NOT NULL");
            entity.HasIndex(x => new { x.LevelId, x.Code }).IsUnique().HasFilter("[Code] IS NOT NULL");

            entity.HasOne(x => x.Level)
                .WithMany()
                .HasForeignKey(x => x.LevelId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(x => x.Parent)
                .WithMany()
                .HasForeignKey(x => x.ParentId)
                .OnDelete(DeleteBehavior.Restrict);
        }
    }

    public class utblWfUserJurisdictionConfiguration : IEntityTypeConfiguration<utblWfUserJurisdiction>
    {
        public void Configure(EntityTypeBuilder<utblWfUserJurisdiction> entity)
        {
            entity.ToTable("utblWfUserJurisdictions");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.UserId).HasMaxLength(450).IsRequired();
            entity.Property(x => x.CreatedById).HasMaxLength(450);
            entity.Property(x => x.CreatedOn).HasDefaultValueSql("GETUTCDATE()");
            entity.HasIndex(x => new { x.UserId, x.ValueId }).IsUnique();
            entity.HasIndex(x => x.ValueId);

            // Users live in the host or the built-in directory, so there is no foreign key to them
            entity.HasOne(x => x.Value)
                .WithMany()
                .HasForeignKey(x => x.ValueId)
                .OnDelete(DeleteBehavior.Cascade);
        }
    }

    public class utblWfTransferRequestConfiguration : IEntityTypeConfiguration<utblWfTransferRequest>
    {
        public void Configure(EntityTypeBuilder<utblWfTransferRequest> entity)
        {
            entity.ToTable("utblWfTransferRequests");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.NodeId).HasMaxLength(100).IsRequired();
            entity.Property(x => x.ActionKey).HasMaxLength(100).IsRequired();
            entity.Property(x => x.ActionLabel).HasMaxLength(200).IsRequired();
            entity.Property(x => x.ValuesJson).IsRequired();
            entity.Property(x => x.ChangesJson).IsRequired();
            entity.Property(x => x.Remarks).HasMaxLength(2000);
            entity.Property(x => x.RequestedById).HasMaxLength(450).IsRequired();
            entity.Property(x => x.RequestedByName).HasMaxLength(200).IsRequired();
            entity.Property(x => x.ApproverMode).HasMaxLength(20).IsRequired();
            entity.Property(x => x.ApproverRoles).HasMaxLength(1000);
            entity.Property(x => x.ApproverUserId).HasMaxLength(450);
            entity.Property(x => x.Status).HasMaxLength(20).IsRequired();
            entity.Property(x => x.DecidedById).HasMaxLength(450);
            entity.Property(x => x.DecisionRemarks).HasMaxLength(2000);
            entity.HasIndex(x => new { x.InstanceId, x.Status });
            entity.HasIndex(x => new { x.Status, x.ApproverUserId });

            entity.HasOne<utblWfInstance>()
                .WithMany()
                .HasForeignKey(x => x.InstanceId)
                .OnDelete(DeleteBehavior.Cascade);
        }
    }

    public class utblWfServiceOfferedValueConfiguration : IEntityTypeConfiguration<utblWfServiceOfferedValue>
    {
        public void Configure(EntityTypeBuilder<utblWfServiceOfferedValue> entity)
        {
            entity.ToTable("utblWfServiceOfferedValues");
            entity.HasKey(x => x.Id);
            entity.HasIndex(x => new { x.ServiceId, x.ValueId }).IsUnique();
            entity.HasIndex(x => x.ValueId);

            entity.HasOne<utblWfService>()
                .WithMany()
                .HasForeignKey(x => x.ServiceId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(x => x.Value)
                .WithMany()
                .HasForeignKey(x => x.ValueId)
                .OnDelete(DeleteBehavior.Restrict);
        }
    }

    public class utblWfInstanceJurisdictionConfiguration : IEntityTypeConfiguration<utblWfInstanceJurisdiction>
    {
        public void Configure(EntityTypeBuilder<utblWfInstanceJurisdiction> entity)
        {
            entity.ToTable("utblWfInstanceJurisdictions");
            entity.HasKey(x => x.Id);
            entity.HasIndex(x => new { x.InstanceId, x.LevelId }).IsUnique();
            entity.HasIndex(x => x.ValueId);

            entity.HasOne<utblWfInstance>()
                .WithMany()
                .HasForeignKey(x => x.InstanceId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(x => x.Value)
                .WithMany()
                .HasForeignKey(x => x.ValueId)
                .OnDelete(DeleteBehavior.Restrict);
        }
    }
}
