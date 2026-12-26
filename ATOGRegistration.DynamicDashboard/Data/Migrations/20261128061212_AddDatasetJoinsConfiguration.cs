using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ATOGRegistration.DynamicDashboard.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddDatasetJoinsConfiguration : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "JoinsConfiguration",
                schema: "dashboard",
                table: "Datasets",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_DynamicDashboardDatasets_JoinsConfiguration_IsJson",
                schema: "dashboard",
                table: "Datasets",
                sql: "[JoinsConfiguration] IS NULL OR ISJSON([JoinsConfiguration]) = 1");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_DynamicDashboardDatasets_JoinsConfiguration_IsJson",
                schema: "dashboard",
                table: "Datasets");

            migrationBuilder.DropColumn(
                name: "JoinsConfiguration",
                schema: "dashboard",
                table: "Datasets");
        }
    }
}
