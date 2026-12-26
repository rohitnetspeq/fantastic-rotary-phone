using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ATOGRegistration.DynamicDashboard.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddReportingModule : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "DynamicDashboardReports",
                schema: "dashboard",
                columns: table => new
                {
                    ReportID = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ReportKey = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Description = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    DataProviderID = table.Column<long>(type: "bigint", nullable: false),
                    TableConfiguration = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    AggregationConfiguration = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    SummaryConfiguration = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    IsActive = table.Column<bool>(type: "bit", nullable: false, defaultValue: true),
                    DisplayOrder = table.Column<int>(type: "int", nullable: false, defaultValue: 0),
                    TransDate = table.Column<DateTime>(type: "datetime2", nullable: false, defaultValueSql: "GETUTCDATE()"),
                    LastUpdatedBy = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DynamicDashboardReports", x => x.ReportID);
                    table.CheckConstraint("CK_DynamicDashboardReports_AggregationConfiguration_IsJson", "[AggregationConfiguration] IS NULL OR ISJSON([AggregationConfiguration]) = 1");
                    table.CheckConstraint("CK_DynamicDashboardReports_SummaryConfiguration_IsJson", "[SummaryConfiguration] IS NULL OR ISJSON([SummaryConfiguration]) = 1");
                    table.CheckConstraint("CK_DynamicDashboardReports_TableConfiguration_IsJson", "ISJSON([TableConfiguration]) = 1");
                    table.ForeignKey(
                        name: "FK_DynamicDashboardReports_DataProviders_DataProviderID",
                        column: x => x.DataProviderID,
                        principalSchema: "dashboard",
                        principalTable: "DataProviders",
                        principalColumn: "DataProviderID",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "DynamicDashboardReportAccess",
                schema: "dashboard",
                columns: table => new
                {
                    ReportAccessID = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ReportID = table.Column<long>(type: "bigint", nullable: false),
                    AccessType = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    SubjectID = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    TransDate = table.Column<DateTime>(type: "datetime2", nullable: false, defaultValueSql: "GETUTCDATE()"),
                    LastUpdatedBy = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DynamicDashboardReportAccess", x => x.ReportAccessID);
                    table.CheckConstraint("CK_DynamicDashboardReportAccess_AccessType", "[AccessType] IN ('Role', 'User')");
                    table.ForeignKey(
                        name: "FK_DynamicDashboardReportAccess_DynamicDashboardReports_ReportID",
                        column: x => x.ReportID,
                        principalSchema: "dashboard",
                        principalTable: "DynamicDashboardReports",
                        principalColumn: "ReportID",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_DynamicDashboardReportAccess_ReportID_AccessType_SubjectID",
                schema: "dashboard",
                table: "DynamicDashboardReportAccess",
                columns: new[] { "ReportID", "AccessType", "SubjectID" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DynamicDashboardReports_DataProviderID",
                schema: "dashboard",
                table: "DynamicDashboardReports",
                column: "DataProviderID");

            migrationBuilder.CreateIndex(
                name: "IX_DynamicDashboardReports_IsActive_DisplayOrder",
                schema: "dashboard",
                table: "DynamicDashboardReports",
                columns: new[] { "IsActive", "DisplayOrder" });

            migrationBuilder.CreateIndex(
                name: "IX_DynamicDashboardReports_ReportKey",
                schema: "dashboard",
                table: "DynamicDashboardReports",
                column: "ReportKey",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "DynamicDashboardReportAccess",
                schema: "dashboard");

            migrationBuilder.DropTable(
                name: "DynamicDashboardReports",
                schema: "dashboard");
        }
    }
}
