using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ATOGRegistration.Workflow.Data.Migrations
{
    /// <summary>
    /// Processing offices and locations become ordinary jurisdiction levels backed by master lists (the host's migration
    /// of the same name copies them into utblMstLists): the Office / Location ids on applications and tasks go (their
    /// values are in utblWfInstanceJurisdictions), and what a service offers is kept per value at any level. The earlier
    /// tables (utblWfLocationOffices, utblWfLocations, utblWfServiceLocations, utblWfUserLocations) stay in the database,
    /// unused: the host's migration reads them.
    /// </summary>
    public partial class ProcessingLocationsToMasterLists : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "LocationId",
                table: "utblWfTasks");

            migrationBuilder.DropColumn(
                name: "OfficeId",
                table: "utblWfTasks");

            migrationBuilder.DropColumn(
                name: "LocationId",
                table: "utblWfInstances");

            migrationBuilder.DropColumn(
                name: "OfficeId",
                table: "utblWfInstances");

            migrationBuilder.CreateTable(
                name: "utblWfServiceOfferedValues",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ServiceId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ValueId = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_utblWfServiceOfferedValues", x => x.Id);
                    table.ForeignKey(
                        name: "FK_utblWfServiceOfferedValues_utblWfJurisdictionValues_ValueId",
                        column: x => x.ValueId,
                        principalTable: "utblWfJurisdictionValues",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_utblWfServiceOfferedValues_utblWfServices_ServiceId",
                        column: x => x.ServiceId,
                        principalTable: "utblWfServices",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            // The locations each service offered, as offered values of the location level (before the host's migration
            // gives the values their master list ids)
            migrationBuilder.Sql(@"
IF OBJECT_ID('dbo.utblWfServiceLocations') IS NOT NULL
    INSERT dbo.utblWfServiceOfferedValues (ServiceId, ValueId)
    SELECT DISTINCT s.ServiceId, v.Id
    FROM dbo.utblWfServiceLocations s
    JOIN dbo.utblWfJurisdictionLevels l ON l.MasterCode = 'processing-location'
    JOIN dbo.utblWfJurisdictionValues v ON v.LevelId = l.Id AND v.ExternalId = CAST(s.LocationId AS nvarchar(50));");

            migrationBuilder.UpdateData(
                table: "utblWfJurisdictionLevels",
                keyColumn: "Id",
                keyValue: 4,
                column: "LegacyLevel",
                value: null);

            migrationBuilder.UpdateData(
                table: "utblWfJurisdictionLevels",
                keyColumn: "Id",
                keyValue: 5,
                column: "LegacyLevel",
                value: null);

            migrationBuilder.CreateIndex(
                name: "IX_utblWfServiceOfferedValues_ServiceId_ValueId",
                table: "utblWfServiceOfferedValues",
                columns: new[] { "ServiceId", "ValueId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_utblWfServiceOfferedValues_ValueId",
                table: "utblWfServiceOfferedValues",
                column: "ValueId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "utblWfServiceOfferedValues");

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

            migrationBuilder.UpdateData(
                table: "utblWfJurisdictionLevels",
                keyColumn: "Id",
                keyValue: 4,
                column: "LegacyLevel",
                value: (byte)4);

            migrationBuilder.UpdateData(
                table: "utblWfJurisdictionLevels",
                keyColumn: "Id",
                keyValue: 5,
                column: "LegacyLevel",
                value: (byte)5);
        }
    }
}
