using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ATOGRegistration.DynamicDashboard.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddDashboardFilterConfig : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "FilterConfig",
                schema: "dashboard",
                table: "Dashboards",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_Dashboards_FilterConfig_IsJson",
                schema: "dashboard",
                table: "Dashboards",
                sql: "[FilterConfig] IS NULL OR ISJSON([FilterConfig]) = 1");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_Dashboards_FilterConfig_IsJson",
                schema: "dashboard",
                table: "Dashboards");

            migrationBuilder.DropColumn(
                name: "FilterConfig",
                schema: "dashboard",
                table: "Dashboards");
        }
    }
}
