using Microsoft.EntityFrameworkCore;
using ATOGRegistration.Workflow.Models.Entities;

namespace ATOGRegistration.Workflow.Data
{
    /// <summary>
    /// Maps only the utblWf* tables. Lives in the same database (dbo) as the host application and uses the host
    /// connection string, so workflow changes and host status updates can share one SQL transaction.
    /// </summary>
    public class WorkflowDbContext : DbContext
    {
        public WorkflowDbContext(DbContextOptions<WorkflowDbContext> options)
            : base(options)
        {
        }

        public DbSet<utblWfService> utblWfServices { get; set; } = null!;
        public DbSet<utblWfServiceDistrictWorkflow> utblWfServiceDistrictWorkflows { get; set; } = null!;
        public DbSet<utblWfDefinition> utblWfDefinitions { get; set; } = null!;
        public DbSet<utblWfInstance> utblWfInstances { get; set; } = null!;
        public DbSet<utblWfTask> utblWfTasks { get; set; } = null!;
        public DbSet<utblWfAuditLog> utblWfAuditLogs { get; set; } = null!;
        public DbSet<utblWfOutbox> utblWfOutbox { get; set; } = null!;
        public DbSet<utblWfStatus> utblWfStatuses { get; set; } = null!;

        // Built-in directory (hosts whose users and roles are not in their own database, e.g. single sign-on)
        public DbSet<utblWfUser> utblWfUsers { get; set; } = null!;
        public DbSet<utblWfRole> utblWfRoles { get; set; } = null!;
        public DbSet<utblWfUserRole> utblWfUserRoles { get; set; } = null!;
        public DbSet<utblWfUserZone> utblWfUserZones { get; set; } = null!;
        public DbSet<utblWfDirectorySync> utblWfDirectorySyncs { get; set; } = null!;

        // Organisation: departments/sections, designations and users' postings (all directories; not from the sign-on server)
        public DbSet<utblWfOrgUnit> utblWfOrgUnits { get; set; } = null!;
        public DbSet<utblWfDesignation> utblWfDesignations { get; set; } = null!;
        public DbSet<utblWfUserPosting> utblWfUserPostings { get; set; } = null!;

        // Jurisdiction: levels (with parents), their values, officers' mappings, applications' values, the values each
        // service offers (each service's questions per level are its routing map). The earlier processing-location tables
        // (utblWfLocationOffices, utblWfLocations, utblWfServiceLocations, utblWfUserLocations) are kept in the database
        // but no longer used: offices and locations are master lists.
        public DbSet<utblWfJurisdictionLevel> utblWfJurisdictionLevels { get; set; } = null!;
        public DbSet<utblWfJurisdictionValue> utblWfJurisdictionValues { get; set; } = null!;
        public DbSet<utblWfUserJurisdiction> utblWfUserJurisdictions { get; set; } = null!;
        public DbSet<utblWfInstanceJurisdiction> utblWfInstanceJurisdictions { get; set; } = null!;
        public DbSet<utblWfServiceOfferedValue> utblWfServiceOfferedValues { get; set; } = null!;
        public DbSet<utblWfTransferRequest> utblWfTransferRequests { get; set; } = null!;
        public DbSet<utblWfOtpChallenge> utblWfOtpChallenges { get; set; } = null!;
        public DbSet<utblWfDocumentCheck> utblWfDocumentChecks { get; set; } = null!;
        public DbSet<utblWfAppointment> utblWfAppointments { get; set; } = null!;

        protected override void OnModelCreating(ModelBuilder builder)
        {
            base.OnModelCreating(builder);
            builder.ApplyConfigurationsFromAssembly(typeof(WorkflowDbContext).Assembly);
        }
    }
}
