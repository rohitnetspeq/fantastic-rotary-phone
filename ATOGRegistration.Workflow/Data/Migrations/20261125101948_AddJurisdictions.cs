using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace ATOGRegistration.Workflow.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddJurisdictions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "utblWfJurisdictionLevels",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Code = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    Name = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    ParentLevelId = table.Column<int>(type: "int", nullable: true),
                    LegacyLevel = table.Column<byte>(type: "tinyint", nullable: true),
                    Source = table.Column<byte>(type: "tinyint", nullable: false),
                    SortOrder = table.Column<int>(type: "int", nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    CreatedOn = table.Column<DateTime>(type: "datetime2", nullable: false, defaultValueSql: "GETUTCDATE()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_utblWfJurisdictionLevels", x => x.Id);
                    table.ForeignKey(
                        name: "FK_utblWfJurisdictionLevels_utblWfJurisdictionLevels_ParentLevelId",
                        column: x => x.ParentLevelId,
                        principalTable: "utblWfJurisdictionLevels",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "utblWfJurisdictionValues",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    LevelId = table.Column<int>(type: "int", nullable: false),
                    ParentId = table.Column<long>(type: "bigint", nullable: true),
                    Code = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    Name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    ExternalId = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    SortOrder = table.Column<int>(type: "int", nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    CreatedOn = table.Column<DateTime>(type: "datetime2", nullable: false, defaultValueSql: "GETUTCDATE()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_utblWfJurisdictionValues", x => x.Id);
                    table.ForeignKey(
                        name: "FK_utblWfJurisdictionValues_utblWfJurisdictionLevels_LevelId",
                        column: x => x.LevelId,
                        principalTable: "utblWfJurisdictionLevels",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_utblWfJurisdictionValues_utblWfJurisdictionValues_ParentId",
                        column: x => x.ParentId,
                        principalTable: "utblWfJurisdictionValues",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "utblWfInstanceJurisdictions",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    InstanceId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    LevelId = table.Column<int>(type: "int", nullable: false),
                    ValueId = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_utblWfInstanceJurisdictions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_utblWfInstanceJurisdictions_utblWfInstances_InstanceId",
                        column: x => x.InstanceId,
                        principalTable: "utblWfInstances",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_utblWfInstanceJurisdictions_utblWfJurisdictionValues_ValueId",
                        column: x => x.ValueId,
                        principalTable: "utblWfJurisdictionValues",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "utblWfUserJurisdictions",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    UserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    ValueId = table.Column<long>(type: "bigint", nullable: false),
                    CreatedById = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: true),
                    CreatedOn = table.Column<DateTime>(type: "datetime2", nullable: false, defaultValueSql: "GETUTCDATE()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_utblWfUserJurisdictions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_utblWfUserJurisdictions_utblWfJurisdictionValues_ValueId",
                        column: x => x.ValueId,
                        principalTable: "utblWfJurisdictionValues",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.InsertData(
                table: "utblWfJurisdictionLevels",
                columns: new[] { "Id", "Code", "CreatedOn", "IsActive", "LegacyLevel", "Name", "ParentLevelId", "SortOrder", "Source" },
                values: new object[,]
                {
                    { 1, "district", new DateTime(2026, 11, 25, 0, 0, 0, 0, DateTimeKind.Utc), true, (byte)1, "District", null, 10, (byte)1 },
                    { 2, "block", new DateTime(2026, 11, 25, 0, 0, 0, 0, DateTimeKind.Utc), true, (byte)2, "Block", 1, 20, (byte)2 },
                    { 4, "office", new DateTime(2026, 11, 25, 0, 0, 0, 0, DateTimeKind.Utc), true, (byte)4, "Office (to be issued from)", 1, 40, (byte)0 },
                    { 3, "gpu", new DateTime(2026, 11, 25, 0, 0, 0, 0, DateTimeKind.Utc), true, (byte)3, "GPU", 2, 30, (byte)3 },
                    { 5, "location", new DateTime(2026, 11, 25, 0, 0, 0, 0, DateTimeKind.Utc), true, (byte)5, "Location code", 4, 50, (byte)0 }
                });

            migrationBuilder.CreateIndex(
                name: "IX_utblWfInstanceJurisdictions_InstanceId_LevelId",
                table: "utblWfInstanceJurisdictions",
                columns: new[] { "InstanceId", "LevelId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_utblWfInstanceJurisdictions_ValueId",
                table: "utblWfInstanceJurisdictions",
                column: "ValueId");

            migrationBuilder.CreateIndex(
                name: "IX_utblWfJurisdictionLevels_Code",
                table: "utblWfJurisdictionLevels",
                column: "Code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_utblWfJurisdictionLevels_LegacyLevel",
                table: "utblWfJurisdictionLevels",
                column: "LegacyLevel",
                unique: true,
                filter: "[LegacyLevel] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_utblWfJurisdictionLevels_ParentLevelId",
                table: "utblWfJurisdictionLevels",
                column: "ParentLevelId");

            migrationBuilder.CreateIndex(
                name: "IX_utblWfJurisdictionValues_LevelId_Code",
                table: "utblWfJurisdictionValues",
                columns: new[] { "LevelId", "Code" },
                unique: true,
                filter: "[Code] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_utblWfJurisdictionValues_LevelId_ExternalId",
                table: "utblWfJurisdictionValues",
                columns: new[] { "LevelId", "ExternalId" },
                unique: true,
                filter: "[ExternalId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_utblWfJurisdictionValues_LevelId_ParentId",
                table: "utblWfJurisdictionValues",
                columns: new[] { "LevelId", "ParentId" });

            migrationBuilder.CreateIndex(
                name: "IX_utblWfJurisdictionValues_ParentId",
                table: "utblWfJurisdictionValues",
                column: "ParentId");

            migrationBuilder.CreateIndex(
                name: "IX_utblWfUserJurisdictions_UserId_ValueId",
                table: "utblWfUserJurisdictions",
                columns: new[] { "UserId", "ValueId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_utblWfUserJurisdictions_ValueId",
                table: "utblWfUserJurisdictions",
                column: "ValueId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "utblWfInstanceJurisdictions");

            migrationBuilder.DropTable(
                name: "utblWfUserJurisdictions");

            migrationBuilder.DropTable(
                name: "utblWfJurisdictionValues");

            migrationBuilder.DropTable(
                name: "utblWfJurisdictionLevels");
        }
    }
}
