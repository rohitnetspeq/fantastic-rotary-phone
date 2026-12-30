using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ATOGRegistration.Infrastructure.Data.Migrations
{
    /// <summary>
    /// Sikkim GO is the only source of people: the ASP.NET Identity tables leave the model, every foreign key from this
    /// application's tables to AspNetUsers is dropped (a Citizen or VLE has no AspNetUsers row), and utblUserProfiles
    /// keeps the names and contacts Sikkim GO gives at sign-in. Edited by hand: the AspNet* tables and their rows are
    /// NOT dropped (archive or drop them separately, per environment), and the foreign keys are found by what they
    /// reference, since their names differ between databases and some may already be gone.
    /// </summary>
    public partial class SsoUserProfiles : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
IF OBJECT_ID(N'dbo.AspNetUsers', N'U') IS NOT NULL
BEGIN
    DECLARE @sql nvarchar(max) = N'';
    SELECT @sql += N'ALTER TABLE ' + QUOTENAME(OBJECT_SCHEMA_NAME(fk.parent_object_id)) + N'.' + QUOTENAME(OBJECT_NAME(fk.parent_object_id))
                 + N' DROP CONSTRAINT ' + QUOTENAME(fk.name) + N';' + NCHAR(10)
    FROM sys.foreign_keys fk
    WHERE fk.referenced_object_id = OBJECT_ID(N'dbo.AspNetUsers')
      AND OBJECT_NAME(fk.parent_object_id) NOT LIKE N'AspNet%';
    IF @sql <> N'' EXEC sys.sp_executesql @sql;
END");

            migrationBuilder.CreateTable(
                name: "utblUserProfiles",
                columns: table => new
                {
                    UserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    Name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    UserName = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                    Email = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                    PhoneNumber = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                    CreatedOn = table.Column<DateTime>(type: "datetime2(7)", nullable: false, defaultValueSql: "SYSUTCDATETIME()"),
                    LastSignInOn = table.Column<DateTime>(type: "datetime2(7)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_utblUserProfiles", x => x.UserId);
                });

            // Names already known: the old accounts (their ids are Sikkim GO's sub since the SSO migration), then officers
            // of the synced directory who never had one. Overwritten at each person's next sign-in.
            migrationBuilder.Sql(@"
IF OBJECT_ID(N'dbo.AspNetUsers', N'U') IS NOT NULL
BEGIN
    DECLARE @copy nvarchar(max) = N'
    INSERT INTO dbo.utblUserProfiles (UserId, Name, UserName, Email, PhoneNumber)
    SELECT u.Id,
           LEFT(COALESCE(NULLIF(LTRIM(RTRIM(' + CASE WHEN COL_LENGTH(N'dbo.AspNetUsers', N'ProfileName') IS NOT NULL THEN N'u.ProfileName' ELSE N'NULL' END + N')), N''''), u.UserName, u.Email, u.Id), 200),
           LEFT(u.UserName, 256), LEFT(u.Email, 256), LEFT(u.PhoneNumber, 20)
    FROM dbo.AspNetUsers u
    WHERE NOT EXISTS (SELECT 1 FROM dbo.utblUserProfiles p WHERE p.UserId = u.Id)';
    EXEC sys.sp_executesql @copy;
END

IF OBJECT_ID(N'dbo.utblWfUsers', N'U') IS NOT NULL
    EXEC sys.sp_executesql N'
    INSERT INTO dbo.utblUserProfiles (UserId, Name, Email, PhoneNumber)
    SELECT w.Id, LEFT(COALESCE(NULLIF(LTRIM(RTRIM(w.DisplayName)), N''''), w.Email, w.Id), 200), LEFT(w.Email, 256), LEFT(w.Mobile, 20)
    FROM dbo.utblWfUsers w
    WHERE NOT EXISTS (SELECT 1 FROM dbo.utblUserProfiles p WHERE p.UserId = w.Id)';");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // The dropped foreign keys are not restored: rows written since (Citizens, VLEs) have no AspNetUsers row.
            migrationBuilder.DropTable(
                name: "utblUserProfiles");
        }
    }
}
