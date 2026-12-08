using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ATOGRegistration.DynamicDashboard.Data.Migrations
{
    /// <inheritdoc />
    public partial class SimplifyDashboardTableNames : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_DashboardRoles_Dashboards_DashboardID",
                schema: "dashboard",
                table: "DashboardRoles");

            migrationBuilder.DropForeignKey(
                name: "FK_DashboardWidgetPlacements_DashboardWidgets_DashboardWidgetID",
                schema: "dashboard",
                table: "DashboardWidgetPlacements");

            migrationBuilder.DropForeignKey(
                name: "FK_DashboardWidgets_Dashboards_DashboardID",
                schema: "dashboard",
                table: "DashboardWidgets");

            migrationBuilder.DropForeignKey(
                name: "FK_DashboardWidgets_Widgets_WidgetID",
                schema: "dashboard",
                table: "DashboardWidgets");

            migrationBuilder.DropForeignKey(
                name: "FK_DynamicDashboardReportAccess_DynamicDashboardReports_ReportID",
                schema: "dashboard",
                table: "DynamicDashboardReportAccess");

            migrationBuilder.DropForeignKey(
                name: "FK_DynamicDashboardReports_DynamicDashboardDatasets_DatasetDefinitionID",
                schema: "dashboard",
                table: "DynamicDashboardReports");

            migrationBuilder.DropPrimaryKey(
                name: "PK_DynamicDashboardReports",
                schema: "dashboard",
                table: "DynamicDashboardReports");

            migrationBuilder.DropPrimaryKey(
                name: "PK_DynamicDashboardReportAccess",
                schema: "dashboard",
                table: "DynamicDashboardReportAccess");

            migrationBuilder.DropPrimaryKey(
                name: "PK_DynamicDashboardDatasets",
                schema: "dashboard",
                table: "DynamicDashboardDatasets");

            migrationBuilder.DropPrimaryKey(
                name: "PK_DashboardWidgets",
                schema: "dashboard",
                table: "DashboardWidgets");

            migrationBuilder.DropPrimaryKey(
                name: "PK_DashboardWidgetPlacements",
                schema: "dashboard",
                table: "DashboardWidgetPlacements");

            migrationBuilder.DropPrimaryKey(
                name: "PK_DashboardRoles",
                schema: "dashboard",
                table: "DashboardRoles");

            migrationBuilder.RenameTable(
                name: "DynamicDashboardReports",
                schema: "dashboard",
                newName: "Reports",
                newSchema: "dashboard");

            migrationBuilder.RenameTable(
                name: "DynamicDashboardReportAccess",
                schema: "dashboard",
                newName: "ReportAccess",
                newSchema: "dashboard");

            migrationBuilder.RenameTable(
                name: "DynamicDashboardDatasets",
                schema: "dashboard",
                newName: "Datasets",
                newSchema: "dashboard");

            migrationBuilder.RenameTable(
                name: "DashboardWidgets",
                schema: "dashboard",
                newName: "WidgetInstances",
                newSchema: "dashboard");

            migrationBuilder.RenameTable(
                name: "DashboardWidgetPlacements",
                schema: "dashboard",
                newName: "WidgetPlacements",
                newSchema: "dashboard");

            migrationBuilder.RenameTable(
                name: "DashboardRoles",
                schema: "dashboard",
                newName: "Roles",
                newSchema: "dashboard");

            migrationBuilder.RenameIndex(
                name: "IX_DynamicDashboardReports_ReportKey",
                schema: "dashboard",
                table: "Reports",
                newName: "IX_Reports_ReportKey");

            migrationBuilder.RenameIndex(
                name: "IX_DynamicDashboardReports_IsActive_DisplayOrder",
                schema: "dashboard",
                table: "Reports",
                newName: "IX_Reports_IsActive_DisplayOrder");

            migrationBuilder.RenameIndex(
                name: "IX_DynamicDashboardReports_DatasetDefinitionID",
                schema: "dashboard",
                table: "Reports",
                newName: "IX_Reports_DatasetDefinitionID");

            migrationBuilder.RenameIndex(
                name: "IX_DynamicDashboardReportAccess_ReportID_AccessType_SubjectID",
                schema: "dashboard",
                table: "ReportAccess",
                newName: "IX_ReportAccess_ReportID_AccessType_SubjectID");

            migrationBuilder.RenameIndex(
                name: "IX_DynamicDashboardDatasets_IsActive_Name",
                schema: "dashboard",
                table: "Datasets",
                newName: "IX_Datasets_IsActive_Name");

            migrationBuilder.RenameIndex(
                name: "IX_DynamicDashboardDatasets_DatasetKey",
                schema: "dashboard",
                table: "Datasets",
                newName: "IX_Datasets_DatasetKey");

            migrationBuilder.RenameIndex(
                name: "IX_DashboardWidgets_WidgetID",
                schema: "dashboard",
                table: "WidgetInstances",
                newName: "IX_WidgetInstances_WidgetID");

            migrationBuilder.RenameIndex(
                name: "IX_DashboardWidgets_DashboardID",
                schema: "dashboard",
                table: "WidgetInstances",
                newName: "IX_WidgetInstances_DashboardID");

            migrationBuilder.RenameIndex(
                name: "IX_DashboardWidgetPlacements_DashboardWidgetID",
                schema: "dashboard",
                table: "WidgetPlacements",
                newName: "IX_WidgetPlacements_DashboardWidgetID");

            migrationBuilder.AddPrimaryKey(
                name: "PK_Reports",
                schema: "dashboard",
                table: "Reports",
                column: "ReportID");

            migrationBuilder.AddPrimaryKey(
                name: "PK_ReportAccess",
                schema: "dashboard",
                table: "ReportAccess",
                column: "ReportAccessID");

            migrationBuilder.AddPrimaryKey(
                name: "PK_Datasets",
                schema: "dashboard",
                table: "Datasets",
                column: "DatasetDefinitionID");

            migrationBuilder.AddPrimaryKey(
                name: "PK_WidgetInstances",
                schema: "dashboard",
                table: "WidgetInstances",
                column: "DashboardWidgetID");

            migrationBuilder.AddPrimaryKey(
                name: "PK_WidgetPlacements",
                schema: "dashboard",
                table: "WidgetPlacements",
                column: "DashboardWidgetPlacementID");

            migrationBuilder.AddPrimaryKey(
                name: "PK_Roles",
                schema: "dashboard",
                table: "Roles",
                columns: new[] { "DashboardID", "Role" });

            migrationBuilder.AddForeignKey(
                name: "FK_ReportAccess_Reports_ReportID",
                schema: "dashboard",
                table: "ReportAccess",
                column: "ReportID",
                principalSchema: "dashboard",
                principalTable: "Reports",
                principalColumn: "ReportID",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_Reports_Datasets_DatasetDefinitionID",
                schema: "dashboard",
                table: "Reports",
                column: "DatasetDefinitionID",
                principalSchema: "dashboard",
                principalTable: "Datasets",
                principalColumn: "DatasetDefinitionID",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Roles_Dashboards_DashboardID",
                schema: "dashboard",
                table: "Roles",
                column: "DashboardID",
                principalSchema: "dashboard",
                principalTable: "Dashboards",
                principalColumn: "DashboardID",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_WidgetInstances_Dashboards_DashboardID",
                schema: "dashboard",
                table: "WidgetInstances",
                column: "DashboardID",
                principalSchema: "dashboard",
                principalTable: "Dashboards",
                principalColumn: "DashboardID",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_WidgetInstances_Widgets_WidgetID",
                schema: "dashboard",
                table: "WidgetInstances",
                column: "WidgetID",
                principalSchema: "dashboard",
                principalTable: "Widgets",
                principalColumn: "WidgetID",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_WidgetPlacements_WidgetInstances_DashboardWidgetID",
                schema: "dashboard",
                table: "WidgetPlacements",
                column: "DashboardWidgetID",
                principalSchema: "dashboard",
                principalTable: "WidgetInstances",
                principalColumn: "DashboardWidgetID",
                onDelete: ReferentialAction.Cascade);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_ReportAccess_Reports_ReportID",
                schema: "dashboard",
                table: "ReportAccess");

            migrationBuilder.DropForeignKey(
                name: "FK_Reports_Datasets_DatasetDefinitionID",
                schema: "dashboard",
                table: "Reports");

            migrationBuilder.DropForeignKey(
                name: "FK_Roles_Dashboards_DashboardID",
                schema: "dashboard",
                table: "Roles");

            migrationBuilder.DropForeignKey(
                name: "FK_WidgetInstances_Dashboards_DashboardID",
                schema: "dashboard",
                table: "WidgetInstances");

            migrationBuilder.DropForeignKey(
                name: "FK_WidgetInstances_Widgets_WidgetID",
                schema: "dashboard",
                table: "WidgetInstances");

            migrationBuilder.DropForeignKey(
                name: "FK_WidgetPlacements_WidgetInstances_DashboardWidgetID",
                schema: "dashboard",
                table: "WidgetPlacements");

            migrationBuilder.DropPrimaryKey(
                name: "PK_WidgetPlacements",
                schema: "dashboard",
                table: "WidgetPlacements");

            migrationBuilder.DropPrimaryKey(
                name: "PK_WidgetInstances",
                schema: "dashboard",
                table: "WidgetInstances");

            migrationBuilder.DropPrimaryKey(
                name: "PK_Roles",
                schema: "dashboard",
                table: "Roles");

            migrationBuilder.DropPrimaryKey(
                name: "PK_Reports",
                schema: "dashboard",
                table: "Reports");

            migrationBuilder.DropPrimaryKey(
                name: "PK_ReportAccess",
                schema: "dashboard",
                table: "ReportAccess");

            migrationBuilder.DropPrimaryKey(
                name: "PK_Datasets",
                schema: "dashboard",
                table: "Datasets");

            migrationBuilder.RenameTable(
                name: "WidgetPlacements",
                schema: "dashboard",
                newName: "DashboardWidgetPlacements",
                newSchema: "dashboard");

            migrationBuilder.RenameTable(
                name: "WidgetInstances",
                schema: "dashboard",
                newName: "DashboardWidgets",
                newSchema: "dashboard");

            migrationBuilder.RenameTable(
                name: "Roles",
                schema: "dashboard",
                newName: "DashboardRoles",
                newSchema: "dashboard");

            migrationBuilder.RenameTable(
                name: "Reports",
                schema: "dashboard",
                newName: "DynamicDashboardReports",
                newSchema: "dashboard");

            migrationBuilder.RenameTable(
                name: "ReportAccess",
                schema: "dashboard",
                newName: "DynamicDashboardReportAccess",
                newSchema: "dashboard");

            migrationBuilder.RenameTable(
                name: "Datasets",
                schema: "dashboard",
                newName: "DynamicDashboardDatasets",
                newSchema: "dashboard");

            migrationBuilder.RenameIndex(
                name: "IX_WidgetPlacements_DashboardWidgetID",
                schema: "dashboard",
                table: "DashboardWidgetPlacements",
                newName: "IX_DashboardWidgetPlacements_DashboardWidgetID");

            migrationBuilder.RenameIndex(
                name: "IX_WidgetInstances_WidgetID",
                schema: "dashboard",
                table: "DashboardWidgets",
                newName: "IX_DashboardWidgets_WidgetID");

            migrationBuilder.RenameIndex(
                name: "IX_WidgetInstances_DashboardID",
                schema: "dashboard",
                table: "DashboardWidgets",
                newName: "IX_DashboardWidgets_DashboardID");

            migrationBuilder.RenameIndex(
                name: "IX_Reports_ReportKey",
                schema: "dashboard",
                table: "DynamicDashboardReports",
                newName: "IX_DynamicDashboardReports_ReportKey");

            migrationBuilder.RenameIndex(
                name: "IX_Reports_IsActive_DisplayOrder",
                schema: "dashboard",
                table: "DynamicDashboardReports",
                newName: "IX_DynamicDashboardReports_IsActive_DisplayOrder");

            migrationBuilder.RenameIndex(
                name: "IX_Reports_DatasetDefinitionID",
                schema: "dashboard",
                table: "DynamicDashboardReports",
                newName: "IX_DynamicDashboardReports_DatasetDefinitionID");

            migrationBuilder.RenameIndex(
                name: "IX_ReportAccess_ReportID_AccessType_SubjectID",
                schema: "dashboard",
                table: "DynamicDashboardReportAccess",
                newName: "IX_DynamicDashboardReportAccess_ReportID_AccessType_SubjectID");

            migrationBuilder.RenameIndex(
                name: "IX_Datasets_IsActive_Name",
                schema: "dashboard",
                table: "DynamicDashboardDatasets",
                newName: "IX_DynamicDashboardDatasets_IsActive_Name");

            migrationBuilder.RenameIndex(
                name: "IX_Datasets_DatasetKey",
                schema: "dashboard",
                table: "DynamicDashboardDatasets",
                newName: "IX_DynamicDashboardDatasets_DatasetKey");

            migrationBuilder.AddPrimaryKey(
                name: "PK_DashboardWidgetPlacements",
                schema: "dashboard",
                table: "DashboardWidgetPlacements",
                column: "DashboardWidgetPlacementID");

            migrationBuilder.AddPrimaryKey(
                name: "PK_DashboardWidgets",
                schema: "dashboard",
                table: "DashboardWidgets",
                column: "DashboardWidgetID");

            migrationBuilder.AddPrimaryKey(
                name: "PK_DashboardRoles",
                schema: "dashboard",
                table: "DashboardRoles",
                columns: new[] { "DashboardID", "Role" });

            migrationBuilder.AddPrimaryKey(
                name: "PK_DynamicDashboardReports",
                schema: "dashboard",
                table: "DynamicDashboardReports",
                column: "ReportID");

            migrationBuilder.AddPrimaryKey(
                name: "PK_DynamicDashboardReportAccess",
                schema: "dashboard",
                table: "DynamicDashboardReportAccess",
                column: "ReportAccessID");

            migrationBuilder.AddPrimaryKey(
                name: "PK_DynamicDashboardDatasets",
                schema: "dashboard",
                table: "DynamicDashboardDatasets",
                column: "DatasetDefinitionID");

            migrationBuilder.AddForeignKey(
                name: "FK_DashboardRoles_Dashboards_DashboardID",
                schema: "dashboard",
                table: "DashboardRoles",
                column: "DashboardID",
                principalSchema: "dashboard",
                principalTable: "Dashboards",
                principalColumn: "DashboardID",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_DashboardWidgetPlacements_DashboardWidgets_DashboardWidgetID",
                schema: "dashboard",
                table: "DashboardWidgetPlacements",
                column: "DashboardWidgetID",
                principalSchema: "dashboard",
                principalTable: "DashboardWidgets",
                principalColumn: "DashboardWidgetID",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_DashboardWidgets_Dashboards_DashboardID",
                schema: "dashboard",
                table: "DashboardWidgets",
                column: "DashboardID",
                principalSchema: "dashboard",
                principalTable: "Dashboards",
                principalColumn: "DashboardID",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_DashboardWidgets_Widgets_WidgetID",
                schema: "dashboard",
                table: "DashboardWidgets",
                column: "WidgetID",
                principalSchema: "dashboard",
                principalTable: "Widgets",
                principalColumn: "WidgetID",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_DynamicDashboardReportAccess_DynamicDashboardReports_ReportID",
                schema: "dashboard",
                table: "DynamicDashboardReportAccess",
                column: "ReportID",
                principalSchema: "dashboard",
                principalTable: "DynamicDashboardReports",
                principalColumn: "ReportID",
                onDelete: ReferentialAction.Cascade);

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
    }
}
