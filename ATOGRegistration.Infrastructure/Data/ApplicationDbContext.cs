using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using ATOGRegistration.Application.DTOs;
using ATOGRegistration.Domain.Entities;
using ATOGRegistration.Domain.Entities.Permission;
using ATOGRegistration.Shared.Models;
using System.Reflection.Emit;
using ATOGRegistration.Workflow.Models.Entities;

namespace ATOGRegistration.Infrastructure.Data
{
    /// <summary>
    /// The application's only DbContext (and its unit of work): one SaveChangesAsync per business operation.
    /// The Workflow and Payment modules keep their own contexts. People are Sikkim GO's: there are no ASP.NET Identity
    /// tables in the model (the old AspNet* tables stay in existing databases, unused), and user id columns hold the
    /// sub without foreign keys; names come from utblUserProfiles.
    /// </summary>
    public class ApplicationDbContext : DbContext, IDataProtectionKeyContext
    {
        public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options)
           : base(options)
        {
            // dotnet ef only: data migrations may rewrite large rows (form answers with attached files) beyond the 30 s default
            if (EF.IsDesignTime)
                Database.SetCommandTimeout(TimeSpan.FromMinutes(15));
        }
        /// <summary>The Data Protection key ring (gateway secrets), shared by every API instance and developer machine.</summary>
        public DbSet<DataProtectionKey> DataProtectionKeys { get; set; } = null!;

        public DbSet<utblFormBuilderFormDefinition> utblFormBuilderFormDefinitions { get; set; } = null!;
        public DbSet<utblFormBuilderFormVersion> utblFormBuilderFormVersions { get; set; } = null!;
        public DbSet<utblFormBuilderApplication> utblFormBuilderApplications { get; set; } = null!;
        public DbSet<utblFormBuilderApplicationForm> utblFormBuilderApplicationForms { get; set; } = null!;
        public DbSet<utblFormBuilderFormSubmission> utblFormBuilderFormSubmissions { get; set; } = null!;
        public DbSet<utblFormAutosave> utblFormAutosaves { get; set; } = null!;
        public DbSet<utblGenSiteBranding> utblGenSiteBrandings { get; set; } = null!;
        public DbSet<utblUserProfile> utblUserProfiles { get; set; } = null!;
        public DbSet<utblAppHandover> utblAppHandovers { get; set; } = null!;
        public DbSet<utblAppUserSignature> utblAppUserSignatures { get; set; } = null!;
        public DbSet<utblFormBuilderFileAttachment> utblFormBuilderFileAttachments { get; set; } = null!;

        // Zones
        public DbSet<utblMstDistrict> utblMstDistricts { get; set; } = null!;
        public DbSet<utblMstBlock> utblMstBlocks { get; set; } = null!;
        public DbSet<utblMstList> utblMstLists { get; set; } = null!;
        public DbSet<utblMstListItem> utblMstListItems { get; set; } = null!;
        public DbSet<utblMstListManager> utblMstListManagers { get; set; } = null!;
        public DbSet<utblFormDocumentRule> utblFormDocumentRules { get; set; } = null!;
        public DbSet<utblMstGPU> utblMstGPUs { get; set; } = null!;
        public DbSet<utblMstDisabilityType> utblMstDisabilityTypes { get; set; } = null!;

        public DbSet<utblMstSurvey> utblMstSurveys { get; set; } = null!;
        /// <summary>
        /// The old official zone mappings: no longer read or written (officers' jurisdictions are the Jurisdictions
        /// mappings, utblWfUserJurisdictions). Kept in the model so no migration drops the data yet.
        /// </summary>
        public DbSet<utblOfficialZoneMapping> utblOfficialZoneMappings { get; set; } = null!;
        public DbSet<utblMstCaregiverType> utblMstCaregiverTypes { get; set; } = null!;
        public DbSet<utblMstPensionScheme> utblMstPensionSchemes { get; set; } = null!;
        public DbSet<utblMstService> utblMstServices { get; set; } = null!;
        public DbSet<utblMstApplicationStatus> utblMstApplicationStatuses { get; set; } = null!;

        public DbSet<utblRefreshToken> utblRefreshTokens { get; set; }

        // Employees, permissions, audit
        public DbSet<utblMstDesignation> utblMstDesignations { get; set; } = null!;
        public DbSet<utblEmployee> utblEmployees { get; set; } = null!;
        public DbSet<utblGenAuditLog> utblGenAuditLogs { get; set; } = null!;


        public DbSet<utblAppPermission> utblAppPermissions { get; set; } = null!;
        public DbSet<utblAppUserPermission> utblAppUserPermissions { get; set; } = null!;
        public DbSet<utblAppPermissionCatalog> utblAppPermissionCatalogs { get; set; } = null!;
        public DbSet<utblAppPermissionGroup> utblAppPermissionGroups { get; set; } = null!;
        public DbSet<utblAppPermissionGroupDetail> utblAppPermissionGroupDetails { get; set; } = null!;
        public DbSet<utblAppUserPermissionGroup> utblAppUserPermissionGroups { get; set; } = null!;
        public DbSet<utblAppMenuItem> utblAppMenuItems { get; set; } = null!;
        public DbSet<utblAppRoleDefaultGroup> utblAppRoleDefaultGroups { get; set; }


        // Result shapes of stored procedures / raw SQL (keyless, not tables: ignored by migrations)
        public DbSet<SPMessage> SPMessages { get; set; } = null!;
        public DbSet<DesignationListItemDto> DesignationListItemDtos { get; set; } = null!;
        public DbSet<EmployeeListItemDto> EmployeeListItemDtos { get; set; } = null!;
        public DbSet<FormDefinitionDto> FormDefinitionDtos { get; set; } = null!;
        public DbSet<ApplicationListItemDto> ApplicationListItemDtos { get; set; } = null!;
        public DbSet<FormEditDto> FormEditDtos { get; set; } = null!;


        public IQueryable<DashboardOfficerApplicationRow> DashboardOfficerApplications(string userId) => FromExpression(() => DashboardOfficerApplications(userId));

        protected override void OnModelCreating(ModelBuilder builder)
        {
            base.OnModelCreating(builder);

            builder.Entity<DataProtectionKey>().ToTable("utblDataProtectionKeys");
            builder.Entity<SPMessage>().ToView("SPMessage").HasNoKey();
            builder.Entity<DesignationListItemDto>().ToView("DesignationListItemDto").HasNoKey();
            builder.Entity<EmployeeListItemDto>().ToView("EmployeeListItemDto").HasNoKey();
            builder.Entity<FormDefinitionDto>().ToView("FormDefinitionDtos").HasNoKey();
            builder.Entity<ApplicationListItemDto>().ToView("ApplicationListItemDto").HasNoKey().Ignore(x => x.Workflow).Ignore(x => x.Licence);
            builder.Entity<FormEditDto>().ToView("FormEditDto").HasNoKey().Ignore(x => x.Licence).Ignore(x => x.Documents).Ignore(x => x.Print);

            builder.Entity<ApplicationExportDto>().HasNoKey().ToView(null);

            // Workflow owns these tables. Read-only mappings let the application list
            // compose LINQ across modules in the same SQL database, without migrations or writes.
            builder.Entity<utblWfInstance>(entity =>
            {
                entity.ToView("utblWfInstances", "dbo");
                entity.HasKey(x => x.Id);
                entity.Ignore(x => x.Service);
                entity.Ignore(x => x.Definition);
                entity.Ignore(x => x.Tasks);
                entity.Ignore(x => x.AuditLogs);
                entity.Property(x => x.SubjectId).HasMaxLength(450);
                entity.Property(x => x.ApplicantUserId).HasMaxLength(450);
            });
            builder.Entity<utblWfTask>(entity =>
            {
                entity.ToView("utblWfTasks", "dbo");
                entity.HasKey(x => x.Id);
                entity.Ignore(x => x.Instance);
                entity.Ignore(x => x.ParentTask);
                entity.Property(x => x.AssignedToId).HasMaxLength(450);
                entity.Property(x => x.ClaimedById).HasMaxLength(450);
            });
            builder.Entity<ApplicationQueueStatusRow>(entity =>
            {
                entity.ToView("utblWfStatuses", "dbo");
                entity.HasKey(x => x.Id);
            });

            builder.Entity<DashboardOfficerApplicationRow>()
            .HasNoKey()
            .ToView("DashboardOfficerApplicationRow");

            builder.HasDbFunction(
                typeof(ApplicationDbContext).GetMethod(
                    nameof(DashboardOfficerApplications),
                    new[] { typeof(string) })!)
                .HasName("udfDashboardOfficerApplications")
                .HasSchema("dbo")
                .HasParameter("userId")
                .HasStoreType("nvarchar(450)");

            // People's ids are Sikkim GO's sub: indexed, no foreign keys (there are no local accounts)
            builder.Entity<utblFormBuilderApplication>(entity =>
            {
                entity.Property(e => e.CreatedById).HasMaxLength(450);
                entity.Property(e => e.LastModifiedById).HasMaxLength(450);
                entity.HasIndex(e => e.CreatedById);
                entity.HasIndex(e => e.LastModifiedById);
            });
            builder.Entity<utblFormBuilderFormSubmission>(entity =>
            {
                entity.Property(e => e.SubmittedById).HasMaxLength(450);
                entity.Property(e => e.LastModifiedById).HasMaxLength(450);
                entity.HasIndex(e => e.SubmittedById);
                entity.HasIndex(e => e.LastModifiedById);
            });
            builder.Entity<utblFormBuilderFileAttachment>(entity =>
            {
                entity.Property(e => e.UploadedById).HasMaxLength(450);
                entity.HasIndex(e => e.UploadedById);
            });
            builder.Entity<utblFormBuilderFormDefinition>(entity =>
            {
                entity.Property(e => e.CreatedById).HasMaxLength(450);
                entity.Property(e => e.LastModifiedById).HasMaxLength(450);
                entity.HasIndex(e => e.CreatedById);
                entity.HasIndex(e => e.LastModifiedById);
            });

            builder.Entity<utblFormBuilderFormDefinition>(entity =>
            {
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Name).IsRequired().HasMaxLength(200);
                entity.Property(e => e.SchemaJson).IsRequired();
            });

            builder.Entity<utblFormBuilderApplication>(entity =>
            {
                entity.HasOne(x => x.District)
                    .WithMany(d => d.Applications)
                    .HasForeignKey(x => x.DistrictID)
                    .HasPrincipalKey(d => d.DistrictID)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasOne(x => x.Block)
                    .WithMany()
                    .HasForeignKey(x => x.BlockID)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasOne(x => x.GPU)
                    .WithMany()
                    .HasForeignKey(x => x.GPUID)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasOne(x => x.Survey)
                    .WithMany()
                    .HasForeignKey(x => x.SurveyID)
                    .OnDelete(DeleteBehavior.Restrict);

                // Column sizes of the existing table
                entity.Property(x => x.ApplicationNumber).HasMaxLength(50);
                entity.Property(x => x.ApplicationType).HasMaxLength(100);
                entity.Property(x => x.Name).HasColumnType("varchar(200)").IsRequired(false);
                entity.Property(x => x.Gender).HasColumnType("varchar(50)");
            });
            builder.Entity<utblFormBuilderFormSubmission>(entity =>
            {
                // WithMany(a => a.Forms): without the collection EF adds a second relationship and queries a
                // utblFormBuilderApplicationId column that does not exist
                entity.HasOne(x => x.Application)
                    .WithMany(a => a.Forms)
                    .HasForeignKey(x => x.ApplicationId)
                    .OnDelete(DeleteBehavior.Restrict);
            });
            builder.Entity<utblFormBuilderApplicationForm>().Property(x => x.ApplicationId).HasMaxLength(450);
            builder.Entity<utblFormBuilderFormVersion>().Property(x => x.CreatedById).HasMaxLength(450);
            builder.ApplyConfigurationsFromAssembly(typeof(ApplicationDbContext).Assembly);


            builder.Entity<utblAppPermissionCatalog>(entity =>
            {
                entity.HasKey(x => x.PermissionCatalogID);

                entity.HasIndex(x => x.PermissionKey)
                    .IsUnique();

                entity.Property(x => x.PermissionKey)
                    .HasMaxLength(150)
                    .IsRequired();

                entity.Property(x => x.ModuleName)
                    .HasMaxLength(100)
                    .IsRequired();

                entity.Property(x => x.DisplayName)
                    .HasMaxLength(200)
                    .IsRequired();

                entity.Property(x => x.BusinessDescription)
                    .HasMaxLength(500);
            });

            builder.Entity<utblAppPermissionGroup>(entity =>
            {
                entity.HasKey(x => x.GroupID);

                entity.HasIndex(x => x.GroupName)
                    .IsUnique();

                entity.Property(x => x.GroupName)
                    .HasMaxLength(150)
                    .IsRequired();

                entity.Property(x => x.Description)
                    .HasMaxLength(500);
            });

            builder.Entity<utblAppPermissionGroupDetail>(entity =>
            {
                entity.HasKey(x => x.GroupDetailID);

                entity.HasIndex(x => new { x.GroupID, x.PermissionKey })
                    .IsUnique();

                entity.Property(x => x.PermissionKey)
                    .HasMaxLength(150)
                    .IsRequired();

                entity.HasOne(x => x.Group)
                    .WithMany()
                    .HasForeignKey(x => x.GroupID)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            builder.Entity<utblAppUserPermissionGroup>(entity =>
            {
                entity.HasKey(x => x.UserPermissionGroupID);

                entity.HasIndex(x => new { x.UserId, x.GroupID })
                    .IsUnique();

                entity.Property(x => x.UserId)
                    .HasMaxLength(450)
                    .IsRequired();

                entity.HasOne(x => x.Group)
                    .WithMany()
                    .HasForeignKey(x => x.GroupID)
                    .OnDelete(DeleteBehavior.Restrict);
            });

        }

    }
}
