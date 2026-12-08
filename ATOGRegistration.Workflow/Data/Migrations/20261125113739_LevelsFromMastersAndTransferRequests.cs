using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ATOGRegistration.Workflow.Data.Migrations
{
    /// <inheritdoc />
    public partial class LevelsFromMastersAndTransferRequests : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Source",
                table: "utblWfJurisdictionLevels");

            migrationBuilder.AddColumn<string>(
                name: "MasterCode",
                table: "utblWfJurisdictionLevels",
                type: "nvarchar(50)",
                maxLength: 50,
                nullable: false,
                defaultValue: "");

            migrationBuilder.CreateTable(
                name: "utblWfTransferRequests",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    InstanceId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TaskId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    NodeId = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    ActionKey = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    ActionLabel = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    ValuesJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    ChangesJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Remarks = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    RequestedById = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    RequestedByName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    RequestedOn = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ApproverMode = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    ApproverRoles = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    ApproverUserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: true),
                    ApproverLevelId = table.Column<int>(type: "int", nullable: true),
                    Status = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    DecidedById = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: true),
                    DecidedOn = table.Column<DateTime>(type: "datetime2", nullable: true),
                    DecisionRemarks = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_utblWfTransferRequests", x => x.Id);
                    table.ForeignKey(
                        name: "FK_utblWfTransferRequests_utblWfInstances_InstanceId",
                        column: x => x.InstanceId,
                        principalTable: "utblWfInstances",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.UpdateData(
                table: "utblWfJurisdictionLevels",
                keyColumn: "Id",
                keyValue: 1,
                column: "MasterCode",
                value: "district");

            migrationBuilder.UpdateData(
                table: "utblWfJurisdictionLevels",
                keyColumn: "Id",
                keyValue: 2,
                column: "MasterCode",
                value: "block");

            migrationBuilder.UpdateData(
                table: "utblWfJurisdictionLevels",
                keyColumn: "Id",
                keyValue: 3,
                column: "MasterCode",
                value: "gpu");

            migrationBuilder.UpdateData(
                table: "utblWfJurisdictionLevels",
                keyColumn: "Id",
                keyValue: 4,
                column: "MasterCode",
                value: "processing-office");

            migrationBuilder.UpdateData(
                table: "utblWfJurisdictionLevels",
                keyColumn: "Id",
                keyValue: 5,
                column: "MasterCode",
                value: "processing-location");

            migrationBuilder.CreateIndex(
                name: "IX_utblWfJurisdictionLevels_MasterCode",
                table: "utblWfJurisdictionLevels",
                column: "MasterCode",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_utblWfTransferRequests_InstanceId_Status",
                table: "utblWfTransferRequests",
                columns: new[] { "InstanceId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_utblWfTransferRequests_Status_ApproverUserId",
                table: "utblWfTransferRequests",
                columns: new[] { "Status", "ApproverUserId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "utblWfTransferRequests");

            migrationBuilder.DropIndex(
                name: "IX_utblWfJurisdictionLevels_MasterCode",
                table: "utblWfJurisdictionLevels");

            migrationBuilder.DropColumn(
                name: "MasterCode",
                table: "utblWfJurisdictionLevels");

            migrationBuilder.AddColumn<byte>(
                name: "Source",
                table: "utblWfJurisdictionLevels",
                type: "tinyint",
                nullable: false,
                defaultValue: (byte)0);

            migrationBuilder.UpdateData(
                table: "utblWfJurisdictionLevels",
                keyColumn: "Id",
                keyValue: 1,
                column: "Source",
                value: (byte)1);

            migrationBuilder.UpdateData(
                table: "utblWfJurisdictionLevels",
                keyColumn: "Id",
                keyValue: 2,
                column: "Source",
                value: (byte)2);

            migrationBuilder.UpdateData(
                table: "utblWfJurisdictionLevels",
                keyColumn: "Id",
                keyValue: 3,
                column: "Source",
                value: (byte)3);

            migrationBuilder.UpdateData(
                table: "utblWfJurisdictionLevels",
                keyColumn: "Id",
                keyValue: 4,
                column: "Source",
                value: (byte)0);

            migrationBuilder.UpdateData(
                table: "utblWfJurisdictionLevels",
                keyColumn: "Id",
                keyValue: 5,
                column: "Source",
                value: (byte)0);
        }
    }
}
