using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ATOGRegistration.DynamicDashboard.Data.Migrations
{
    /// <inheritdoc />
    public partial class InitialDynamicDashboard : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "dashboard");

            migrationBuilder.CreateTable(
                name: "Dashboards",
                schema: "dashboard",
                columns: table => new
                {
                    DashboardID = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    DashboardName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    DisplayName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Description = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    IsActive = table.Column<bool>(type: "bit", nullable: false, defaultValue: true),
                    TransDate = table.Column<DateTime>(type: "datetime2(7)", nullable: false, defaultValueSql: "GETUTCDATE()"),
                    LastUpdatedBy = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Dashboards", x => x.DashboardID);
                    table.UniqueConstraint("UQ_Dashboards_DashboardName", x => x.DashboardName);
                });

            migrationBuilder.CreateTable(
                name: "DataProviders",
                schema: "dashboard",
                columns: table => new
                {
                    DataProviderID = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    DataProviderKey = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Description = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    DataSource = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false, defaultValue: true),
                    SupportedFilters = table.Column<string>(type: "nvarchar(max)", nullable: false, defaultValueSql: "(N'[]')"),
                    TransDate = table.Column<DateTime>(type: "datetime2(7)", nullable: false, defaultValueSql: "GETUTCDATE()"),
                    LastUpdatedBy = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DataProviders", x => x.DataProviderID);
                    table.UniqueConstraint("UQ_DataProviders_DataProviderKey", x => x.DataProviderKey);
                    table.CheckConstraint("CK_DataProviders_SupportedFilters_IsJson", "ISJSON([SupportedFilters]) = 1");
                });

            migrationBuilder.CreateTable(
                name: "Roles",
                schema: "dashboard",
                columns: table => new
                {
                    DashboardID = table.Column<long>(type: "bigint", nullable: false),
                    RoleID = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Roles", x => new { x.DashboardID, x.RoleID });
                    table.ForeignKey(
                        name: "FK_Roles_Dashboards_DashboardID",
                        column: x => x.DashboardID,
                        principalSchema: "dashboard",
                        principalTable: "Dashboards",
                        principalColumn: "DashboardID",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "Widgets",
                schema: "dashboard",
                columns: table => new
                {
                    WidgetID = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    WidgetName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Description = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    DataProviderID = table.Column<long>(type: "bigint", nullable: false),
                    WidgetType = table.Column<string>(type: "varchar(50)", nullable: false),
                    DefaultConfig = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    IsActive = table.Column<bool>(type: "bit", nullable: false, defaultValue: true),
                    TransData = table.Column<DateTime>(type: "datetime2(7)", nullable: false, defaultValueSql: "GETUTCDATE()"),
                    LastUpdatedBy = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Widgets", x => x.WidgetID);
                    table.CheckConstraint("CK_Widgets_DefaultConfig_IsJson", "[DefaultConfig] IS NULL OR ISJSON([DefaultConfig]) = 1");
                    table.ForeignKey(
                        name: "FK_Widgets_DataProviders_DataProviderID",
                        column: x => x.DataProviderID,
                        principalSchema: "dashboard",
                        principalTable: "DataProviders",
                        principalColumn: "DataProviderID",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "WidgetInstances",
                schema: "dashboard",
                columns: table => new
                {
                    DashboardWidgetID = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    DashboardID = table.Column<long>(type: "bigint", nullable: false),
                    WidgetID = table.Column<long>(type: "bigint", nullable: false),
                    OverrideConfig = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    TransDate = table.Column<DateTime>(type: "datetime2(7)", nullable: false, defaultValueSql: "GETUTCDATE()"),
                    LastUpdatedBy = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WidgetInstances", x => x.DashboardWidgetID);
                    table.CheckConstraint("CK_WidgetInstances_OverrideConfig_IsJson", "[OverrideConfig] IS NULL OR ISJSON([OverrideConfig]) = 1");
                    table.ForeignKey(
                        name: "FK_WidgetInstances_Dashboards_DashboardID",
                        column: x => x.DashboardID,
                        principalSchema: "dashboard",
                        principalTable: "Dashboards",
                        principalColumn: "DashboardID",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_WidgetInstances_Widgets_WidgetID",
                        column: x => x.WidgetID,
                        principalSchema: "dashboard",
                        principalTable: "Widgets",
                        principalColumn: "WidgetID",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "WidgetPlacements",
                schema: "dashboard",
                columns: table => new
                {
                    DashboardWidgetPlacementID = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    DashboardWidgetID = table.Column<long>(type: "bigint", nullable: false),
                    ScopeType = table.Column<byte>(type: "tinyint", nullable: false),
                    UserID = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: true),
                    GridX = table.Column<int>(type: "int", nullable: false, defaultValue: 0),
                    GridY = table.Column<int>(type: "int", nullable: false, defaultValue: 0),
                    GridWidth = table.Column<int>(type: "int", nullable: false, defaultValue: 4),
                    GridHeight = table.Column<int>(type: "int", nullable: false, defaultValue: 2),
                    TransDate = table.Column<DateTime>(type: "datetime2(7)", nullable: false, defaultValueSql: "GETUTCDATE()"),
                    LastUpdatedBy = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WidgetPlacements", x => x.DashboardWidgetPlacementID);
                    table.CheckConstraint("CK_WidgetPlacements_Position", "[GridX] >= 0 AND [GridY] >= 0 AND [GridWidth] > 0 AND [GridHeight] > 0");
                    table.CheckConstraint("CK_WidgetPlacements_Scope", "([ScopeType] = 1 AND [UserID] IS NULL) OR ([ScopeType] = 2 AND [UserID] IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_WidgetPlacements_WidgetInstances_DashboardWidgetID",
                        column: x => x.DashboardWidgetID,
                        principalSchema: "dashboard",
                        principalTable: "WidgetInstances",
                        principalColumn: "DashboardWidgetID",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_WidgetPlacements_DashboardWidgetID",
                schema: "dashboard",
                table: "WidgetPlacements",
                column: "DashboardWidgetID");

            migrationBuilder.CreateIndex(
                name: "IX_WidgetInstances_DashboardID",
                schema: "dashboard",
                table: "WidgetInstances",
                column: "DashboardID");

            migrationBuilder.CreateIndex(
                name: "IX_WidgetInstances_WidgetID",
                schema: "dashboard",
                table: "WidgetInstances",
                column: "WidgetID");

            migrationBuilder.CreateIndex(
                name: "IX_Widgets_DataProviderID",
                schema: "dashboard",
                table: "Widgets",
                column: "DataProviderID");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Roles",
                schema: "dashboard");

            migrationBuilder.DropTable(
                name: "WidgetPlacements",
                schema: "dashboard");

            migrationBuilder.DropTable(
                name: "WidgetInstances",
                schema: "dashboard");

            migrationBuilder.DropTable(
                name: "Dashboards",
                schema: "dashboard");

            migrationBuilder.DropTable(
                name: "Widgets",
                schema: "dashboard");

            migrationBuilder.DropTable(
                name: "DataProviders",
                schema: "dashboard");
        }
    }
}
