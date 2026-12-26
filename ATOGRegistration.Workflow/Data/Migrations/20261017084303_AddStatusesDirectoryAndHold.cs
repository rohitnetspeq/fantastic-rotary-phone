using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace ATOGRegistration.Workflow.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddStatusesDirectoryAndHold : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "StatusId",
                table: "utblWfInstances",
                type: "int",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "utblWfDirectorySyncs",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    StartedOn = table.Column<DateTime>(type: "datetime2", nullable: false, defaultValueSql: "GETUTCDATE()"),
                    CompletedOn = table.Column<DateTime>(type: "datetime2", nullable: true),
                    Success = table.Column<bool>(type: "bit", nullable: false),
                    Roles = table.Column<int>(type: "int", nullable: false),
                    Users = table.Column<int>(type: "int", nullable: false),
                    RolesRemoved = table.Column<int>(type: "int", nullable: false),
                    Message = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    StartedById = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_utblWfDirectorySyncs", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "utblWfRoles",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Name = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: false),
                    Description = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    ExternalId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: true),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    Source = table.Column<byte>(type: "tinyint", nullable: false),
                    CreatedOn = table.Column<DateTime>(type: "datetime2", nullable: false, defaultValueSql: "GETUTCDATE()"),
                    LastSyncedOn = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_utblWfRoles", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "utblWfStatuses",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "100, 1"),
                    ServiceId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Name = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Category = table.Column<byte>(type: "tinyint", nullable: false),
                    Color = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    SortOrder = table.Column<int>(type: "int", nullable: false),
                    IsSystem = table.Column<bool>(type: "bit", nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    CreatedById = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: true),
                    CreatedOn = table.Column<DateTime>(type: "datetime2", nullable: false, defaultValueSql: "GETUTCDATE()"),
                    LastModifiedById = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: true),
                    LastModifiedOn = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_utblWfStatuses", x => x.Id);
                    table.ForeignKey(
                        name: "FK_utblWfStatuses_utblWfServices_ServiceId",
                        column: x => x.ServiceId,
                        principalTable: "utblWfServices",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "utblWfUsers",
                columns: table => new
                {
                    Id = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    DisplayName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Email = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                    Mobile = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    Source = table.Column<byte>(type: "tinyint", nullable: false),
                    CreatedOn = table.Column<DateTime>(type: "datetime2", nullable: false, defaultValueSql: "GETUTCDATE()"),
                    LastSignInOn = table.Column<DateTime>(type: "datetime2", nullable: true),
                    LastSyncedOn = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_utblWfUsers", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "utblWfUserZones",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    UserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    ZoneLevel = table.Column<byte>(type: "tinyint", nullable: false),
                    DistrictID = table.Column<long>(type: "bigint", nullable: true),
                    BlockID = table.Column<long>(type: "bigint", nullable: true),
                    GPUID = table.Column<long>(type: "bigint", nullable: true),
                    CreatedById = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: true),
                    CreatedOn = table.Column<DateTime>(type: "datetime2", nullable: false, defaultValueSql: "GETUTCDATE()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_utblWfUserZones", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "utblWfUserRoles",
                columns: table => new
                {
                    UserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    RoleId = table.Column<int>(type: "int", nullable: false),
                    Source = table.Column<byte>(type: "tinyint", nullable: false),
                    CreatedOn = table.Column<DateTime>(type: "datetime2", nullable: false, defaultValueSql: "GETUTCDATE()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_utblWfUserRoles", x => new { x.UserId, x.RoleId });
                    table.ForeignKey(
                        name: "FK_utblWfUserRoles_utblWfRoles_RoleId",
                        column: x => x.RoleId,
                        principalTable: "utblWfRoles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_utblWfUserRoles_utblWfUsers_UserId",
                        column: x => x.UserId,
                        principalTable: "utblWfUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.InsertData(
                table: "utblWfStatuses",
                columns: new[] { "Id", "Category", "Color", "CreatedById", "CreatedOn", "IsActive", "IsSystem", "LastModifiedById", "LastModifiedOn", "Name", "ServiceId", "SortOrder" },
                values: new object[,]
                {
                    { 1, (byte)1, "warning", null, new DateTime(2026, 10, 17, 0, 0, 0, 0, DateTimeKind.Utc), true, true, null, null, "Submitted", null, 10 },
                    { 2, (byte)2, "info", null, new DateTime(2026, 10, 17, 0, 0, 0, 0, DateTimeKind.Utc), true, true, null, null, "Under review", null, 20 },
                    { 3, (byte)3, "danger", null, new DateTime(2026, 10, 17, 0, 0, 0, 0, DateTimeKind.Utc), true, true, null, null, "Returned for correction", null, 30 },
                    { 4, (byte)4, "success", null, new DateTime(2026, 10, 17, 0, 0, 0, 0, DateTimeKind.Utc), true, true, null, null, "Approved", null, 40 },
                    { 5, (byte)5, "warning", null, new DateTime(2026, 10, 17, 0, 0, 0, 0, DateTimeKind.Utc), true, true, null, null, "Approved – payment pending", null, 50 },
                    { 6, (byte)6, "primary", null, new DateTime(2026, 10, 17, 0, 0, 0, 0, DateTimeKind.Utc), true, true, null, null, "Payment completed", null, 60 },
                    { 7, (byte)7, "info", null, new DateTime(2026, 10, 17, 0, 0, 0, 0, DateTimeKind.Utc), true, true, null, null, "Approved – certificate pending", null, 70 },
                    { 8, (byte)8, "success", null, new DateTime(2026, 10, 17, 0, 0, 0, 0, DateTimeKind.Utc), true, true, null, null, "Completed", null, 80 },
                    { 9, (byte)9, "danger", null, new DateTime(2026, 10, 17, 0, 0, 0, 0, DateTimeKind.Utc), true, true, null, null, "Rejected", null, 90 },
                    { 10, (byte)10, "dark", null, new DateTime(2026, 10, 17, 0, 0, 0, 0, DateTimeKind.Utc), true, true, null, null, "Withdrawn", null, 100 },
                    { 11, (byte)11, "dark", null, new DateTime(2026, 10, 17, 0, 0, 0, 0, DateTimeKind.Utc), true, true, null, null, "Cancelled", null, 110 },
                    { 12, (byte)12, "primary", null, new DateTime(2026, 10, 17, 0, 0, 0, 0, DateTimeKind.Utc), true, true, null, null, "In progress", null, 120 },
                    { 13, (byte)13, "purple", null, new DateTime(2026, 10, 17, 0, 0, 0, 0, DateTimeKind.Utc), true, true, null, null, "On hold", null, 130 }
                });

            // Existing applications show the built-in entry of their status (custom ids did not exist yet)
            migrationBuilder.Sql("UPDATE dbo.utblWfInstances SET StatusId = Status WHERE StatusId IS NULL;");

            migrationBuilder.CreateIndex(
                name: "IX_utblWfInstances_StatusId",
                table: "utblWfInstances",
                column: "StatusId");

            migrationBuilder.CreateIndex(
                name: "IX_utblWfDirectorySyncs_StartedOn",
                table: "utblWfDirectorySyncs",
                column: "StartedOn");

            migrationBuilder.CreateIndex(
                name: "IX_utblWfRoles_Name",
                table: "utblWfRoles",
                column: "Name",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_utblWfStatuses_ServiceId_Name",
                table: "utblWfStatuses",
                columns: new[] { "ServiceId", "Name" },
                unique: true,
                filter: "[ServiceId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_utblWfUserRoles_RoleId",
                table: "utblWfUserRoles",
                column: "RoleId");

            migrationBuilder.CreateIndex(
                name: "IX_utblWfUsers_DisplayName",
                table: "utblWfUsers",
                column: "DisplayName");

            migrationBuilder.CreateIndex(
                name: "IX_utblWfUsers_Email",
                table: "utblWfUsers",
                column: "Email");

            migrationBuilder.CreateIndex(
                name: "IX_utblWfUserZones_UserId",
                table: "utblWfUserZones",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_utblWfUserZones_ZoneLevel_DistrictID_BlockID_GPUID",
                table: "utblWfUserZones",
                columns: new[] { "ZoneLevel", "DistrictID", "BlockID", "GPUID" });

            migrationBuilder.AddForeignKey(
                name: "FK_utblWfInstances_utblWfStatuses_StatusId",
                table: "utblWfInstances",
                column: "StatusId",
                principalTable: "utblWfStatuses",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_utblWfInstances_utblWfStatuses_StatusId",
                table: "utblWfInstances");

            migrationBuilder.DropTable(
                name: "utblWfDirectorySyncs");

            migrationBuilder.DropTable(
                name: "utblWfStatuses");

            migrationBuilder.DropTable(
                name: "utblWfUserRoles");

            migrationBuilder.DropTable(
                name: "utblWfUserZones");

            migrationBuilder.DropTable(
                name: "utblWfRoles");

            migrationBuilder.DropTable(
                name: "utblWfUsers");

            migrationBuilder.DropIndex(
                name: "IX_utblWfInstances_StatusId",
                table: "utblWfInstances");

            migrationBuilder.DropColumn(
                name: "StatusId",
                table: "utblWfInstances");
        }
    }
}
