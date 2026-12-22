using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ATOGRegistration.Workflow.Models.Entities;

namespace ATOGRegistration.Workflow.Data.Configurations
{
    public class utblWfInstanceConfiguration : IEntityTypeConfiguration<utblWfInstance>
    {
        public void Configure(EntityTypeBuilder<utblWfInstance> entity)
        {
            entity.ToTable("utblWfInstances");
            entity.HasKey(x => x.Id);

            entity.Property(x => x.SubjectId).HasMaxLength(450).IsRequired();
            entity.Property(x => x.SubjectNumber).HasMaxLength(100);
            entity.Property(x => x.ApplicantUserId).HasMaxLength(450).IsRequired();
            entity.Property(x => x.CurrentNodeId).HasMaxLength(100).IsRequired();
            entity.Property(x => x.CurrentNodeName).HasMaxLength(200);
            entity.Property(x => x.ApprovedById).HasMaxLength(450);
            entity.Property(x => x.StartedById).HasMaxLength(450).IsRequired();
            entity.Property(x => x.StartedOn).HasDefaultValueSql("GETUTCDATE()");
            entity.Property(x => x.RowVersion).IsRowVersion();

            entity.HasOne(x => x.Service)
                .WithMany(s => s.Instances)
                .HasForeignKey(x => x.ServiceId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(x => x.Definition)
                .WithMany(d => d.Instances)
                .HasForeignKey(x => x.DefinitionId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne<utblWfStatus>()
                .WithMany()
                .HasForeignKey(x => x.StatusId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasIndex(x => x.SubjectId);
            entity.HasIndex(x => new { x.ServiceId, x.Status });
            entity.HasIndex(x => x.ApplicantUserId);
        }
    }

    public class utblWfTaskConfiguration : IEntityTypeConfiguration<utblWfTask>
    {
        public void Configure(EntityTypeBuilder<utblWfTask> entity)
        {
            entity.ToTable("utblWfTasks");
            entity.Property(x => x.JurisdictionPath).HasMaxLength(400);
            entity.HasIndex(x => x.JurisdictionLevelId);
            entity.HasKey(x => x.Id);

            entity.Property(x => x.NodeId).HasMaxLength(100).IsRequired();
            entity.Property(x => x.NodeName).HasMaxLength(200);
            entity.Property(x => x.AssignedToId).HasMaxLength(450);
            entity.Property(x => x.AssignedRoles).HasMaxLength(1000);
            entity.Property(x => x.AssignedPermission).HasMaxLength(200);
            entity.Property(x => x.AssignedOrgUnits).HasMaxLength(1000);
            entity.Property(x => x.AssignedDesignations).HasMaxLength(1000);
            entity.Property(x => x.ClaimedById).HasMaxLength(450);
            entity.Property(x => x.CompletedById).HasMaxLength(450);
            entity.Property(x => x.ActionKey).HasMaxLength(100);
            entity.Property(x => x.TargetNodeId).HasMaxLength(100);
            entity.Property(x => x.ExternalRef).HasMaxLength(200);
            entity.Property(x => x.IdempotencyKey).HasMaxLength(100);
            entity.Property(x => x.CreatedOn).HasDefaultValueSql("GETUTCDATE()");
            entity.Property(x => x.RowVersion).IsRowVersion();

            entity.HasOne(x => x.Instance)
                .WithMany(i => i.Tasks)
                .HasForeignKey(x => x.InstanceId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(x => x.ParentTask)
                .WithMany()
                .HasForeignKey(x => x.ParentTaskId)
                .OnDelete(DeleteBehavior.Restrict);

            // Waiting periods the background worker moves on
            entity.HasIndex(x => new { x.IsTimer, x.Status, x.ElapsesOn })
                .HasDatabaseName("IX_utblWfTasks_Timers")
                .HasFilter("[IsTimer] = 1");

            // Inbox queries: pool tasks by zone, and personal tasks
            entity.HasIndex(x => new { x.Status, x.ZoneLevel, x.DistrictID, x.BlockID, x.GPUID })
                .HasDatabaseName("IX_utblWfTasks_Inbox_Zone");
            entity.HasIndex(x => new { x.AssignedToId, x.Status })
                .HasDatabaseName("IX_utblWfTasks_Inbox_User");
            entity.HasIndex(x => new { x.InstanceId, x.Status });
            entity.HasIndex(x => new { x.Status, x.DueOn })
                .HasDatabaseName("IX_utblWfTasks_Sla");

            entity.HasIndex(x => x.IdempotencyKey)
                .IsUnique()
                .HasFilter("[IdempotencyKey] IS NOT NULL");
        }
    }

    public class utblWfAuditLogConfiguration : IEntityTypeConfiguration<utblWfAuditLog>
    {
        public void Configure(EntityTypeBuilder<utblWfAuditLog> entity)
        {
            entity.ToTable("utblWfAuditLogs");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).ValueGeneratedOnAdd();

            entity.Property(x => x.EventType).HasMaxLength(50).IsRequired();
            entity.Property(x => x.FromNodeId).HasMaxLength(100);
            entity.Property(x => x.ToNodeId).HasMaxLength(100);
            entity.Property(x => x.ActionKey).HasMaxLength(100);
            entity.Property(x => x.ActionLabel).HasMaxLength(200);
            entity.Property(x => x.ActorId).HasMaxLength(450);
            entity.Property(x => x.ActorName).HasMaxLength(200);
            entity.Property(x => x.IPAddress).HasMaxLength(50);
            entity.Property(x => x.PerformedOn).HasDefaultValueSql("GETUTCDATE()");

            entity.HasOne(x => x.Instance)
                .WithMany(i => i.AuditLogs)
                .HasForeignKey(x => x.InstanceId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasIndex(x => new { x.InstanceId, x.PerformedOn });
            entity.HasIndex(x => x.ActorId);
        }
    }

    public class utblWfDocumentCheckConfiguration : IEntityTypeConfiguration<utblWfDocumentCheck>
    {
        public void Configure(EntityTypeBuilder<utblWfDocumentCheck> entity)
        {
            entity.ToTable("utblWfDocumentChecks");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).ValueGeneratedOnAdd();
            entity.Property(x => x.NodeId).HasMaxLength(100).IsRequired();
            entity.Property(x => x.FieldName).HasMaxLength(200).IsRequired();
            entity.Property(x => x.Fingerprint).HasMaxLength(64).IsRequired();
            entity.Property(x => x.Status).HasMaxLength(50);
            entity.Property(x => x.Remarks).HasMaxLength(1000);
            entity.Property(x => x.CheckedById).HasMaxLength(450).IsRequired();
            entity.Property(x => x.CheckedByName).HasMaxLength(200);
            entity.HasIndex(x => new { x.InstanceId, x.NodeId });
        }
    }

    public class utblWfAppointmentConfiguration : IEntityTypeConfiguration<utblWfAppointment>
    {
        public void Configure(EntityTypeBuilder<utblWfAppointment> entity)
        {
            entity.ToTable("utblWfAppointments");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).ValueGeneratedOnAdd();
            entity.Property(x => x.SubjectId).HasMaxLength(100).IsRequired();
            entity.Property(x => x.SubjectNumber).HasMaxLength(100);
            entity.Property(x => x.NodeId).HasMaxLength(100).IsRequired();
            entity.Property(x => x.ActionKey).HasMaxLength(100).IsRequired();
            entity.Property(x => x.Title).HasMaxLength(200).IsRequired();
            entity.Property(x => x.OfficerId).HasMaxLength(450).IsRequired();
            entity.Property(x => x.OfficerName).HasMaxLength(200);
            entity.Property(x => x.BookedById).HasMaxLength(450).IsRequired();
            entity.Property(x => x.BookedByName).HasMaxLength(200);
            entity.Property(x => x.CancelReason).HasMaxLength(500);
            entity.HasIndex(x => new { x.OfficerId, x.StartsOn });
            entity.HasIndex(x => x.InstanceId);
        }
    }

    public class utblWfOtpChallengeConfiguration : IEntityTypeConfiguration<utblWfOtpChallenge>
    {
        public void Configure(EntityTypeBuilder<utblWfOtpChallenge> entity)
        {
            entity.ToTable("utblWfOtpChallenges");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.ActionKey).HasMaxLength(100).IsRequired();
            entity.Property(x => x.UserId).HasMaxLength(450).IsRequired();
            entity.Property(x => x.Channel).HasMaxLength(50).IsRequired();
            entity.Property(x => x.CodeHash).HasMaxLength(100);
            entity.Property(x => x.ProviderReference).HasMaxLength(200);
            entity.Property(x => x.SentTo).HasMaxLength(200);
            entity.HasIndex(x => new { x.TaskId, x.ActionKey, x.UserId });
        }
    }

    public class utblWfOutboxConfiguration : IEntityTypeConfiguration<utblWfOutbox>
    {
        public void Configure(EntityTypeBuilder<utblWfOutbox> entity)
        {
            entity.ToTable("utblWfOutbox");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).ValueGeneratedOnAdd();

            entity.Property(x => x.EventType).HasMaxLength(100).IsRequired();
            entity.Property(x => x.PayloadJson).IsRequired();
            entity.Property(x => x.LastError).HasMaxLength(2000);
            entity.Property(x => x.CreatedOn).HasDefaultValueSql("GETUTCDATE()");

            entity.HasIndex(x => new { x.Status, x.NextAttemptOn });
        }
    }
}
