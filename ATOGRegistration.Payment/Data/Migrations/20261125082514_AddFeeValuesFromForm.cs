using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ATOGRegistration.Payment.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddFeeValuesFromForm : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "AmountFormula",
                table: "utblPayFeeRules",
                type: "nvarchar(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MaxFormula",
                table: "utblPayFeeRules",
                type: "nvarchar(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MinFormula",
                table: "utblPayFeeRules",
                type: "nvarchar(2000)",
                maxLength: 2000,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "AmountFormula",
                table: "utblPayFeeRules");

            migrationBuilder.DropColumn(
                name: "MaxFormula",
                table: "utblPayFeeRules");

            migrationBuilder.DropColumn(
                name: "MinFormula",
                table: "utblPayFeeRules");
        }
    }
}
