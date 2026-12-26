using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ATOGRegistration.Workflow.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddProcessingLocations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "LocationId",
                table: "utblWfTasks",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "OfficeId",
                table: "utblWfTasks",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "OnJurisdictionChange",
                table: "utblWfServices",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "OnJurisdictionChange",
                table: "utblWfServiceDistrictWorkflows",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "LocationId",
                table: "utblWfInstances",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "OfficeId",
                table: "utblWfInstances",
                type: "int",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "utblWfLocationOffices",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    DistrictID = table.Column<long>(type: "bigint", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    SortOrder = table.Column<int>(type: "int", nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    CreatedOn = table.Column<DateTime>(type: "datetime2", nullable: false, defaultValueSql: "GETUTCDATE()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_utblWfLocationOffices", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "utblWfLocations",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    OfficeId = table.Column<int>(type: "int", nullable: false),
                    Code = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    Name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    SortOrder = table.Column<int>(type: "int", nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    CreatedOn = table.Column<DateTime>(type: "datetime2", nullable: false, defaultValueSql: "GETUTCDATE()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_utblWfLocations", x => x.Id);
                    table.ForeignKey(
                        name: "FK_utblWfLocations_utblWfLocationOffices_OfficeId",
                        column: x => x.OfficeId,
                        principalTable: "utblWfLocationOffices",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "utblWfServiceLocations",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ServiceId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    LocationId = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_utblWfServiceLocations", x => x.Id);
                    table.ForeignKey(
                        name: "FK_utblWfServiceLocations_utblWfLocations_LocationId",
                        column: x => x.LocationId,
                        principalTable: "utblWfLocations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_utblWfServiceLocations_utblWfServices_ServiceId",
                        column: x => x.ServiceId,
                        principalTable: "utblWfServices",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "utblWfUserLocations",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    UserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    OfficeId = table.Column<int>(type: "int", nullable: true),
                    LocationId = table.Column<int>(type: "int", nullable: true),
                    CreatedById = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: true),
                    CreatedOn = table.Column<DateTime>(type: "datetime2", nullable: false, defaultValueSql: "GETUTCDATE()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_utblWfUserLocations", x => x.Id);
                    table.CheckConstraint("CK_utblWfUserLocations_OneTarget", "(OfficeId IS NULL AND LocationId IS NOT NULL) OR (OfficeId IS NOT NULL AND LocationId IS NULL)");
                    table.ForeignKey(
                        name: "FK_utblWfUserLocations_utblWfLocationOffices_OfficeId",
                        column: x => x.OfficeId,
                        principalTable: "utblWfLocationOffices",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_utblWfUserLocations_utblWfLocations_LocationId",
                        column: x => x.LocationId,
                        principalTable: "utblWfLocations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_utblWfLocationOffices_DistrictID_Name",
                table: "utblWfLocationOffices",
                columns: new[] { "DistrictID", "Name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_utblWfLocations_Code",
                table: "utblWfLocations",
                column: "Code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_utblWfLocations_OfficeId",
                table: "utblWfLocations",
                column: "OfficeId");

            migrationBuilder.CreateIndex(
                name: "IX_utblWfServiceLocations_LocationId",
                table: "utblWfServiceLocations",
                column: "LocationId");

            migrationBuilder.CreateIndex(
                name: "IX_utblWfServiceLocations_ServiceId_LocationId",
                table: "utblWfServiceLocations",
                columns: new[] { "ServiceId", "LocationId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_utblWfUserLocations_LocationId",
                table: "utblWfUserLocations",
                column: "LocationId");

            migrationBuilder.CreateIndex(
                name: "IX_utblWfUserLocations_OfficeId",
                table: "utblWfUserLocations",
                column: "OfficeId");

            migrationBuilder.CreateIndex(
                name: "IX_utblWfUserLocations_UserId",
                table: "utblWfUserLocations",
                column: "UserId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "utblWfServiceLocations");

            migrationBuilder.DropTable(
                name: "utblWfUserLocations");

            migrationBuilder.DropTable(
                name: "utblWfLocations");

            migrationBuilder.DropTable(
                name: "utblWfLocationOffices");

            migrationBuilder.DropColumn(
                name: "LocationId",
                table: "utblWfTasks");

            migrationBuilder.DropColumn(
                name: "OfficeId",
                table: "utblWfTasks");

            migrationBuilder.DropColumn(
                name: "OnJurisdictionChange",
                table: "utblWfServices");

            migrationBuilder.DropColumn(
                name: "OnJurisdictionChange",
                table: "utblWfServiceDistrictWorkflows");

            migrationBuilder.DropColumn(
                name: "LocationId",
                table: "utblWfInstances");

            migrationBuilder.DropColumn(
                name: "OfficeId",
                table: "utblWfInstances");
        }
    }
}
