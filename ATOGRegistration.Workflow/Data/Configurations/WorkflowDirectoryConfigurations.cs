using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ATOGRegistration.Workflow.Models.Constants;
using ATOGRegistration.Workflow.Models.Entities;
using ATOGRegistration.Workflow.Models.Enums;

namespace ATOGRegistration.Workflow.Data.Configurations
{
    public class utblWfStatusConfiguration : IEntityTypeConfiguration<utblWfStatus>
    {
        public void Configure(EntityTypeBuilder<utblWfStatus> entity)
        {
            entity.ToTable("utblWfStatuses");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).UseIdentityColumn(WorkflowStatusDefaults.FirstCustomId, 1);

            entity.Property(x => x.Name).HasMaxLength(100).IsRequired();
            entity.Property(x => x.Color).HasMaxLength(20).IsRequired();
            entity.Property(x => x.CreatedById).HasMaxLength(450);
            entity.Property(x => x.LastModifiedById).HasMaxLength(450);
            entity.Property(x => x.CreatedOn).HasDefaultValueSql("GETUTCDATE()");

            entity.HasOne(x => x.Service)
                .WithMany()
                .HasForeignKey(x => x.ServiceId)
                .OnDelete(DeleteBehavior.Restrict);

            // A name is used once among the shared statuses and once per service
            entity.HasIndex(x => new { x.ServiceId, x.Name }).IsUnique();

            var seededOn = new DateTime(2026, 10, 17, 0, 0, 0, DateTimeKind.Utc);
            entity.HasData(Enum.GetValues<WfStatus>().Select(status => new utblWfStatus
            {
                Id = (int)status,
                Name = WorkflowStatusDefaults.Name(status),
                Category = status,
                Color = WorkflowStatusDefaults.Color(status),
                SortOrder = (int)status * 10,
                IsSystem = true,
                IsActive = true,
                CreatedOn = seededOn
            }));
        }
    }

    public class utblWfUserConfiguration : IEntityTypeConfiguration<utblWfUser>
    {
        public void Configure(EntityTypeBuilder<utblWfUser> entity)
        {
            entity.ToTable("utblWfUsers");
            entity.HasKey(x => x.Id);

            entity.Property(x => x.Id).HasMaxLength(450);
            entity.Property(x => x.DisplayName).HasMaxLength(200).IsRequired();
            entity.Property(x => x.Email).HasMaxLength(256);
            entity.Property(x => x.Mobile).HasMaxLength(20);
            entity.Property(x => x.CreatedOn).HasDefaultValueSql("GETUTCDATE()");

            entity.HasIndex(x => x.Email);
            entity.HasIndex(x => x.DisplayName);
        }
    }

    public class utblWfRoleConfiguration : IEntityTypeConfiguration<utblWfRole>
    {
        public void Configure(EntityTypeBuilder<utblWfRole> entity)
        {
            entity.ToTable("utblWfRoles");
            entity.HasKey(x => x.Id);

            entity.Property(x => x.Name).HasMaxLength(256).IsRequired();
            entity.Property(x => x.Description).HasMaxLength(500);
            entity.Property(x => x.ExternalId).HasMaxLength(450);
            entity.Property(x => x.CreatedOn).HasDefaultValueSql("GETUTCDATE()");

            entity.HasIndex(x => x.Name).IsUnique();
        }
    }

    public class utblWfUserRoleConfiguration : IEntityTypeConfiguration<utblWfUserRole>
    {
        public void Configure(EntityTypeBuilder<utblWfUserRole> entity)
        {
            entity.ToTable("utblWfUserRoles");
            entity.HasKey(x => new { x.UserId, x.RoleId });

            entity.Property(x => x.UserId).HasMaxLength(450);
            entity.Property(x => x.CreatedOn).HasDefaultValueSql("GETUTCDATE()");

            entity.HasOne(x => x.User)
                .WithMany(u => u.Roles)
                .HasForeignKey(x => x.UserId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(x => x.Role)
                .WithMany(r => r.Users)
                .HasForeignKey(x => x.RoleId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasIndex(x => x.RoleId);
        }
    }

    public class utblWfUserZoneConfiguration : IEntityTypeConfiguration<utblWfUserZone>
    {
        public void Configure(EntityTypeBuilder<utblWfUserZone> entity)
        {
            entity.ToTable("utblWfUserZones");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).ValueGeneratedOnAdd();

            entity.Property(x => x.UserId).HasMaxLength(450).IsRequired();
            entity.Property(x => x.CreatedById).HasMaxLength(450);
            entity.Property(x => x.CreatedOn).HasDefaultValueSql("GETUTCDATE()");

            entity.HasIndex(x => x.UserId);
            entity.HasIndex(x => new { x.ZoneLevel, x.DistrictID, x.BlockID, x.GPUID });
        }
    }

    public class utblWfDirectorySyncConfiguration : IEntityTypeConfiguration<utblWfDirectorySync>
    {
        public void Configure(EntityTypeBuilder<utblWfDirectorySync> entity)
        {
            entity.ToTable("utblWfDirectorySyncs");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).ValueGeneratedOnAdd();

            entity.Property(x => x.Message).HasMaxLength(2000);
            entity.Property(x => x.StartedById).HasMaxLength(450);
            entity.Property(x => x.StartedOn).HasDefaultValueSql("GETUTCDATE()");

            entity.HasIndex(x => x.StartedOn);
        }
    }
}
