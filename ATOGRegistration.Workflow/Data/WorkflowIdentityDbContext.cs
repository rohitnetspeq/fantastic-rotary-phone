using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Options;
using System.Text.RegularExpressions;

namespace ATOGRegistration.Workflow.Data
{
    /// <summary>
    /// Where the host's ASP.NET Identity tables are (configuration section "Workflow:Directory:Identity").
    /// Only the standard Identity columns are required; a display name and an "active" flag column are optional.
    /// </summary>
    public class WorkflowIdentityDirectoryOptions
    {
        public const string SectionName = "Workflow:Directory:Identity";

        /// <summary>Empty for databases without schemas (tests).</summary>
        public string Schema { get; set; } = "dbo";
        public string UsersTable { get; set; } = "AspNetUsers";
        public string RolesTable { get; set; } = "AspNetRoles";
        public string UserRolesTable { get; set; } = "AspNetUserRoles";

        /// <summary>Column with the user's full name (e.g. ProfileName); UserName when empty.</summary>
        public string? DisplayNameColumn { get; set; }

        /// <summary>Bit column that disables a user when 0 (e.g. IsActive); every user is active when empty.</summary>
        public string? IsActiveColumn { get; set; }

        /// <summary>Treat users locked out (LockoutEnd in the future) as inactive. SQL Server only.</summary>
        public bool RespectLockout { get; set; } = true;
    }

    public sealed class IdentityUserRow
    {
        public string Id { get; set; } = string.Empty;
        public string? UserName { get; set; }
        public string? Email { get; set; }
        public string? PhoneNumber { get; set; }
        public string? DisplayName { get; set; }
        public bool IsActive { get; set; }
    }

    public sealed class IdentityRoleRow
    {
        public string Id { get; set; } = string.Empty;
        public string? Name { get; set; }
    }

    public sealed class IdentityUserRoleRow
    {
        public string UserId { get; set; } = string.Empty;
        public string RoleId { get; set; } = string.Empty;
    }

    /// <summary>Read-only view of the host's ASP.NET Identity users and roles (no migrations).</summary>
    public class WorkflowIdentityDbContext : DbContext
    {
        private static readonly Regex Identifier = new("^[A-Za-z_][A-Za-z0-9_]*$", RegexOptions.Compiled);

        private readonly WorkflowIdentityDirectoryOptions _options;

        public WorkflowIdentityDbContext(DbContextOptions<WorkflowIdentityDbContext> options, IOptions<WorkflowIdentityDirectoryOptions> directoryOptions)
            : base(options)
        {
            _options = directoryOptions.Value;
        }

        public DbSet<IdentityUserRow> Users { get; set; } = null!;
        public DbSet<IdentityRoleRow> Roles { get; set; } = null!;
        public DbSet<IdentityUserRoleRow> UserRoles { get; set; } = null!;

        /// <summary>The model depends on the configured table and column names.</summary>
        internal string ModelKey =>
            string.Join("|", _options.Schema, _options.UsersTable, _options.RolesTable, _options.UserRolesTable,
                _options.DisplayNameColumn, _options.IsActiveColumn, _options.RespectLockout);

        protected override void OnModelCreating(ModelBuilder builder)
        {
            var schema = string.IsNullOrWhiteSpace(_options.Schema) ? null : Name(_options.Schema);
            string Table(string table) => schema == null ? $"[{Name(table)}]" : $"[{schema}].[{Name(table)}]";

            var displayName = string.IsNullOrWhiteSpace(_options.DisplayNameColumn) ? "[UserName]" : $"[{Name(_options.DisplayNameColumn)}]";
            var active = string.IsNullOrWhiteSpace(_options.IsActiveColumn) ? "1=1" : $"[{Name(_options.IsActiveColumn)}] = 1";
            if (_options.RespectLockout)
                active += " AND ([LockoutEnd] IS NULL OR [LockoutEnd] < SYSDATETIMEOFFSET())";

            builder.Entity<IdentityUserRow>(entity =>
            {
                entity.HasKey(x => x.Id);
                entity.ToSqlQuery(
                    $"SELECT [Id], [UserName], [Email], [PhoneNumber], {displayName} AS [DisplayName], " +
                    $"CAST(CASE WHEN {active} THEN 1 ELSE 0 END AS bit) AS [IsActive] FROM {Table(_options.UsersTable)}");
            });

            builder.Entity<IdentityRoleRow>(entity =>
            {
                entity.HasKey(x => x.Id);
                entity.ToTable(Name(_options.RolesTable), schema, t => t.ExcludeFromMigrations());
            });

            builder.Entity<IdentityUserRoleRow>(entity =>
            {
                entity.HasKey(x => new { x.UserId, x.RoleId });
                entity.ToTable(Name(_options.UserRolesTable), schema, t => t.ExcludeFromMigrations());
            });
        }

        private static string Name(string value) =>
            Identifier.IsMatch(value) ? value : throw new InvalidOperationException($"'{value}' is not a valid table or column name ({WorkflowIdentityDirectoryOptions.SectionName}).");
    }

    /// <summary>Keeps one EF model per table/column configuration.</summary>
    internal sealed class WorkflowIdentityModelCacheKeyFactory : IModelCacheKeyFactory
    {
        public object Create(DbContext context, bool designTime) =>
            context is WorkflowIdentityDbContext identity
                ? (context.GetType(), identity.ModelKey, designTime)
                : (context.GetType(), designTime);
    }
}
