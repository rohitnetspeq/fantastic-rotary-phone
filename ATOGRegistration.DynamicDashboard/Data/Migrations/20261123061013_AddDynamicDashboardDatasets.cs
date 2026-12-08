using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ATOGRegistration.DynamicDashboard.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddDynamicDashboardDatasets : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_DynamicDashboardReports_DataProviders_DataProviderID",
                schema: "dashboard",
                table: "DynamicDashboardReports");

            migrationBuilder.RenameColumn(
                name: "DataProviderID",
                schema: "dashboard",
                table: "DynamicDashboardReports",
                newName: "DatasetDefinitionID");

            migrationBuilder.RenameIndex(
                name: "IX_DynamicDashboardReports_DataProviderID",
                schema: "dashboard",
                table: "DynamicDashboardReports",
                newName: "IX_DynamicDashboardReports_DatasetDefinitionID");

            migrationBuilder.CreateTable(
                name: "DynamicDashboardDatasets",
                schema: "dashboard",
                columns: table => new
                {
                    DatasetDefinitionID = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    DatasetKey = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                    Name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Description = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    DomainRootKey = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    FieldsConfiguration = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    BaseFiltersConfiguration = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    IsActive = table.Column<bool>(type: "bit", nullable: false, defaultValue: true),
                    TransDate = table.Column<DateTime>(type: "datetime2", nullable: false, defaultValueSql: "GETUTCDATE()"),
                    LastUpdatedBy = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DynamicDashboardDatasets", x => x.DatasetDefinitionID);
                    table.CheckConstraint("CK_DynamicDashboardDatasets_BaseFiltersConfiguration_IsJson", "[BaseFiltersConfiguration] IS NULL OR ISJSON([BaseFiltersConfiguration]) = 1");
                    table.CheckConstraint("CK_DynamicDashboardDatasets_FieldsConfiguration_IsJson", "ISJSON([FieldsConfiguration]) = 1");
                });

            migrationBuilder.CreateIndex(
                name: "IX_DynamicDashboardDatasets_DatasetKey",
                schema: "dashboard",
                table: "DynamicDashboardDatasets",
                column: "DatasetKey",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DynamicDashboardDatasets_IsActive_Name",
                schema: "dashboard",
                table: "DynamicDashboardDatasets",
                columns: new[] { "IsActive", "Name" });

            migrationBuilder.AddForeignKey(
                name: "FK_DynamicDashboardReports_DynamicDashboardDatasets_DatasetDefinitionID",
                schema: "dashboard",
                table: "DynamicDashboardReports",
                column: "DatasetDefinitionID",
                principalSchema: "dashboard",
                principalTable: "DynamicDashboardDatasets",
                principalColumn: "DatasetDefinitionID",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_DynamicDashboardReports_DynamicDashboardDatasets_DatasetDefinitionID",
                schema: "dashboard",
                table: "DynamicDashboardReports");

            migrationBuilder.DropTable(
                name: "DynamicDashboardDatasets",
                schema: "dashboard");

            migrationBuilder.RenameColumn(
                name: "DatasetDefinitionID",
                schema: "dashboard",
                table: "DynamicDashboardReports",
                newName: "DataProviderID");

            migrationBuilder.RenameIndex(
                name: "IX_DynamicDashboardReports_DatasetDefinitionID",
                schema: "dashboard",
                table: "DynamicDashboardReports",
                newName: "IX_DynamicDashboardReports_DataProviderID");

            migrationBuilder.AddForeignKey(
                name: "FK_DynamicDashboardReports_DataProviders_DataProviderID",
                schema: "dashboard",
                table: "DynamicDashboardReports",
                column: "DataProviderID",
                principalSchema: "dashboard",
                principalTable: "DataProviders",
                principalColumn: "DataProviderID",
                onDelete: ReferentialAction.Restrict);
        }
    }
}
