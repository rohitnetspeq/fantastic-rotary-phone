using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ATOGRegistration.Licensing.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddCalendarRenewalRules : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "GraceEndsOnDay",
                table: "utblLicSettings",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "GraceMonths",
                table: "utblLicSettings",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "RenewalOpensMonthsBefore",
                table: "utblLicSettings",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "RenewalOpensOnDay",
                table: "utblLicSettings",
                type: "int",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "GraceEndsOnDay",
                table: "utblLicSettings");

            migrationBuilder.DropColumn(
                name: "GraceMonths",
                table: "utblLicSettings");

            migrationBuilder.DropColumn(
                name: "RenewalOpensMonthsBefore",
                table: "utblLicSettings");

            migrationBuilder.DropColumn(
                name: "RenewalOpensOnDay",
                table: "utblLicSettings");
        }
    }
}
