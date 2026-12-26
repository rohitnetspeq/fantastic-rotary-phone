using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ATOGRegistration.Infrastructure.Data.Migrations
{
    /// <summary>
    /// Brings the permission-matrix tables (menu items, permission catalog, permission groups) under migrations, and
    /// records FormEditDto's optional columns as nullable (a view mapping: no schema change).
    /// The tables were first created by hand on existing databases, so each one is created only when it is missing.
    /// </summary>
    public partial class AddPermissionGroupTablesAndNullableFormEditDto : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                IF OBJECT_ID(N'dbo.utblAppMenuItems', N'U') IS NULL
                BEGIN
                    CREATE TABLE [utblAppMenuItems] (
                        [MenuItemID] int NOT NULL IDENTITY,
                        [Context] nvarchar(50) NOT NULL,
                        [ParentMenuItemID] int NULL,
                        [Title] nvarchar(200) NOT NULL,
                        [Icon] nvarchar(100) NOT NULL,
                        [Area] nvarchar(100) NULL,
                        [Controller] nvarchar(100) NULL,
                        [Action] nvarchar(100) NULL,
                        [ComponentName] nvarchar(100) NULL,
                        [PermissionKey] nvarchar(150) NULL,
                        [FallbackRoles] nvarchar(300) NULL,
                        [SortOrder] int NOT NULL,
                        [IsActive] bit NOT NULL,
                        [CreatedAt] datetime2 NOT NULL,
                        [UpdatedAt] datetime2 NULL,
                        CONSTRAINT [PK_utblAppMenuItems] PRIMARY KEY ([MenuItemID])
                    );
                END
                """);

            migrationBuilder.Sql("""
                IF OBJECT_ID(N'dbo.utblAppPermissionCatalogs', N'U') IS NULL
                BEGIN
                    CREATE TABLE [utblAppPermissionCatalogs] (
                        [PermissionCatalogID] int NOT NULL IDENTITY,
                        [PermissionKey] nvarchar(150) NOT NULL,
                        [ModuleName] nvarchar(100) NOT NULL,
                        [DisplayName] nvarchar(200) NOT NULL,
                        [BusinessDescription] nvarchar(500) NULL,
                        [SortOrder] int NOT NULL,
                        [IsActive] bit NOT NULL,
                        [IsDisplayNameCustomized] bit NOT NULL,
                        [CreatedAt] datetime2 NOT NULL,
                        [UpdatedAt] datetime2 NULL,
                        CONSTRAINT [PK_utblAppPermissionCatalogs] PRIMARY KEY ([PermissionCatalogID])
                    );
                    CREATE UNIQUE INDEX [IX_utblAppPermissionCatalogs_PermissionKey] ON [utblAppPermissionCatalogs] ([PermissionKey]);
                END
                """);

            migrationBuilder.Sql("""
                IF OBJECT_ID(N'dbo.utblAppPermissionGroups', N'U') IS NULL
                BEGIN
                    CREATE TABLE [utblAppPermissionGroups] (
                        [GroupID] int NOT NULL IDENTITY,
                        [GroupName] nvarchar(150) NOT NULL,
                        [Description] nvarchar(500) NULL,
                        [IsActive] bit NOT NULL,
                        [CreatedBy] nvarchar(450) NULL,
                        [CreatedAt] datetime2 NOT NULL,
                        [UpdatedBy] nvarchar(450) NULL,
                        [UpdatedAt] datetime2 NULL,
                        CONSTRAINT [PK_utblAppPermissionGroups] PRIMARY KEY ([GroupID])
                    );
                    CREATE UNIQUE INDEX [IX_utblAppPermissionGroups_GroupName] ON [utblAppPermissionGroups] ([GroupName]);
                END
                """);

            migrationBuilder.Sql("""
                IF OBJECT_ID(N'dbo.utblAppPermissionGroupDetails', N'U') IS NULL
                BEGIN
                    CREATE TABLE [utblAppPermissionGroupDetails] (
                        [GroupDetailID] bigint NOT NULL IDENTITY,
                        [GroupID] int NOT NULL,
                        [PermissionKey] nvarchar(150) NOT NULL,
                        [CreatedAt] datetime2 NOT NULL,
                        CONSTRAINT [PK_utblAppPermissionGroupDetails] PRIMARY KEY ([GroupDetailID]),
                        CONSTRAINT [FK_utblAppPermissionGroupDetails_utblAppPermissionGroups_GroupID] FOREIGN KEY ([GroupID]) REFERENCES [utblAppPermissionGroups] ([GroupID]) ON DELETE CASCADE
                    );
                    CREATE UNIQUE INDEX [IX_utblAppPermissionGroupDetails_GroupID_PermissionKey] ON [utblAppPermissionGroupDetails] ([GroupID], [PermissionKey]);
                END
                """);

            migrationBuilder.Sql("""
                IF OBJECT_ID(N'dbo.utblAppUserPermissionGroups', N'U') IS NULL
                BEGIN
                    CREATE TABLE [utblAppUserPermissionGroups] (
                        [UserPermissionGroupID] bigint NOT NULL IDENTITY,
                        [UserId] nvarchar(450) NOT NULL,
                        [GroupID] int NOT NULL,
                        [GrantedBy] nvarchar(450) NULL,
                        [GrantedAt] datetime2 NOT NULL,
                        CONSTRAINT [PK_utblAppUserPermissionGroups] PRIMARY KEY ([UserPermissionGroupID]),
                        CONSTRAINT [FK_utblAppUserPermissionGroups_AspNetUsers_UserId] FOREIGN KEY ([UserId]) REFERENCES [AspNetUsers] ([Id]) ON DELETE CASCADE,
                        CONSTRAINT [FK_utblAppUserPermissionGroups_utblAppPermissionGroups_GroupID] FOREIGN KEY ([GroupID]) REFERENCES [utblAppPermissionGroups] ([GroupID]) ON DELETE NO ACTION
                    );
                    CREATE INDEX [IX_utblAppUserPermissionGroups_GroupID] ON [utblAppUserPermissionGroups] ([GroupID]);
                    CREATE UNIQUE INDEX [IX_utblAppUserPermissionGroups_UserId_GroupID] ON [utblAppUserPermissionGroups] ([UserId], [GroupID]);
                END
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Tables that already existed before this migration are dropped too: they hold the permission setup
            migrationBuilder.Sql("DROP TABLE IF EXISTS [utblAppMenuItems];");
            migrationBuilder.Sql("DROP TABLE IF EXISTS [utblAppPermissionCatalogs];");
            migrationBuilder.Sql("DROP TABLE IF EXISTS [utblAppPermissionGroupDetails];");
            migrationBuilder.Sql("DROP TABLE IF EXISTS [utblAppUserPermissionGroups];");
            migrationBuilder.Sql("DROP TABLE IF EXISTS [utblAppPermissionGroups];");
        }
    }
}
