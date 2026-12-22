using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ATOGRegistration.Payment.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddDynamicFeeLines : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<byte>(
                name: "AppliesTo",
                table: "utblPayFeeRules",
                type: "tinyint",
                nullable: false,
                defaultValue: (byte)0);

            migrationBuilder.AddColumn<string>(
                name: "AppliesWhen",
                table: "utblPayFeeRules",
                type: "nvarchar(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Code",
                table: "utblPayFeeRules",
                type: "nvarchar(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Formula",
                table: "utblPayFeeRules",
                type: "nvarchar(4000)",
                maxLength: 4000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RowsPath",
                table: "utblPayFeeRules",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TableJson",
                table: "utblPayFeeRules",
                type: "nvarchar(max)",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "AppliesTo",
                table: "utblPayFeeRules");

            migrationBuilder.DropColumn(
                name: "AppliesWhen",
                table: "utblPayFeeRules");

            migrationBuilder.DropColumn(
                name: "Code",
                table: "utblPayFeeRules");

            migrationBuilder.DropColumn(
                name: "Formula",
                table: "utblPayFeeRules");

            migrationBuilder.DropColumn(
                name: "RowsPath",
                table: "utblPayFeeRules");

            migrationBuilder.DropColumn(
                name: "TableJson",
                table: "utblPayFeeRules");
        }
    }
}
