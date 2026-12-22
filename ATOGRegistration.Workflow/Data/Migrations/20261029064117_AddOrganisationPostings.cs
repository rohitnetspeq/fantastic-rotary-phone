using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ATOGRegistration.Workflow.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddOrganisationPostings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "AssignedDesignations",
                table: "utblWfTasks",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "AssignedOrgUnits",
                table: "utblWfTasks",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "utblWfDesignations",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Code = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    Name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Level = table.Column<int>(type: "int", nullable: true),
                    SortOrder = table.Column<int>(type: "int", nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    CreatedOn = table.Column<DateTime>(type: "datetime2", nullable: false, defaultValueSql: "GETUTCDATE()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_utblWfDesignations", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "utblWfOrgUnits",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Code = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    Name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Kind = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    ParentId = table.Column<int>(type: "int", nullable: true),
                    SortOrder = table.Column<int>(type: "int", nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    CreatedOn = table.Column<DateTime>(type: "datetime2", nullable: false, defaultValueSql: "GETUTCDATE()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_utblWfOrgUnits", x => x.Id);
                    table.ForeignKey(
                        name: "FK_utblWfOrgUnits_utblWfOrgUnits_ParentId",
                        column: x => x.ParentId,
                        principalTable: "utblWfOrgUnits",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "utblWfUserPostings",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    UserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    OrgUnitId = table.Column<int>(type: "int", nullable: true),
                    DesignationId = table.Column<int>(type: "int", nullable: true),
                    IsPrimary = table.Column<bool>(type: "bit", nullable: false),
                    CreatedById = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: true),
                    CreatedOn = table.Column<DateTime>(type: "datetime2", nullable: false, defaultValueSql: "GETUTCDATE()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_utblWfUserPostings", x => x.Id);
                    table.ForeignKey(
                        name: "FK_utblWfUserPostings_utblWfDesignations_DesignationId",
                        column: x => x.DesignationId,
                        principalTable: "utblWfDesignations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_utblWfUserPostings_utblWfOrgUnits_OrgUnitId",
                        column: x => x.OrgUnitId,
                        principalTable: "utblWfOrgUnits",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_utblWfDesignations_Code",
                table: "utblWfDesignations",
                column: "Code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_utblWfOrgUnits_Code",
                table: "utblWfOrgUnits",
                column: "Code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_utblWfOrgUnits_ParentId",
                table: "utblWfOrgUnits",
                column: "ParentId");

            migrationBuilder.CreateIndex(
                name: "IX_utblWfUserPostings_DesignationId",
                table: "utblWfUserPostings",
                column: "DesignationId");

            migrationBuilder.CreateIndex(
                name: "IX_utblWfUserPostings_OrgUnitId",
                table: "utblWfUserPostings",
                column: "OrgUnitId");

            migrationBuilder.CreateIndex(
                name: "IX_utblWfUserPostings_UserId",
                table: "utblWfUserPostings",
                column: "UserId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "utblWfUserPostings");

            migrationBuilder.DropTable(
                name: "utblWfDesignations");

            migrationBuilder.DropTable(
                name: "utblWfOrgUnits");

            migrationBuilder.DropColumn(
                name: "AssignedDesignations",
                table: "utblWfTasks");

            migrationBuilder.DropColumn(
                name: "AssignedOrgUnits",
                table: "utblWfTasks");
        }
    }
}
