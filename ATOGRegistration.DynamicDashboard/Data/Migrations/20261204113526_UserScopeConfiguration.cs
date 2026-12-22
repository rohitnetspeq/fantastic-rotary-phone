using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ATOGRegistration.DynamicDashboard.Data.Migrations
{
    /// <inheritdoc />
    public partial class UserScopeConfiguration : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ScopeConfiguration",
                schema: "dashboard",
                table: "Datasets",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_DynamicDashboardDatasets_ScopeConfiguration_IsJson",
                schema: "dashboard",
                table: "Datasets",
                sql: "[ScopeConfiguration] IS NULL OR ISJSON([ScopeConfiguration]) = 1");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_DynamicDashboardDatasets_ScopeConfiguration_IsJson",
                schema: "dashboard",
                table: "Datasets");

            migrationBuilder.DropColumn(
                name: "ScopeConfiguration",
                schema: "dashboard",
                table: "Datasets");
        }
    }
}
