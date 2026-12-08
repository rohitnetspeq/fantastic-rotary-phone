using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ATOGRegistration.DynamicDashboard.Data.Migrations
{
    /// <inheritdoc />
    public partial class ChangeAlternateKeysToUniqueIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropUniqueConstraint(
                name: "UQ_DataProviders_DataSource",
                schema: "dashboard",
                table: "DataProviders");

            migrationBuilder.CreateIndex(
                name: "UQ_DataProviders_DataSource",
                schema: "dashboard",
                table: "DataProviders",
                column: "DataSource",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "UQ_DataProviders_DataSource",
                schema: "dashboard",
                table: "DataProviders");

            migrationBuilder.AddUniqueConstraint(
                name: "UQ_DataProviders_DataSource",
                schema: "dashboard",
                table: "DataProviders",
                column: "DataSource");
        }
    }
}
