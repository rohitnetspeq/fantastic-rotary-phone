using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ATOGRegistration.Workflow.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddServiceDistrictWorkflows : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "utblWfServiceDistrictWorkflows",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ServiceId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    DistrictID = table.Column<long>(type: "bigint", nullable: false),
                    WorkflowCode = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    CreatedById = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    CreatedOn = table.Column<DateTime>(type: "datetime2", nullable: false, defaultValueSql: "GETUTCDATE()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_utblWfServiceDistrictWorkflows", x => x.Id);
                    table.ForeignKey(
                        name: "FK_utblWfServiceDistrictWorkflows_utblWfServices_ServiceId",
                        column: x => x.ServiceId,
                        principalTable: "utblWfServices",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_utblWfServiceDistrictWorkflows_ServiceId_DistrictID",
                table: "utblWfServiceDistrictWorkflows",
                columns: new[] { "ServiceId", "DistrictID" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_utblWfServiceDistrictWorkflows_WorkflowCode",
                table: "utblWfServiceDistrictWorkflows",
                column: "WorkflowCode");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "utblWfServiceDistrictWorkflows");
        }
    }
}
