using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ATOGRegistration.Licensing.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddExtensionRules : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ExtensionRulesJson",
                table: "utblLicSettings",
                type: "nvarchar(4000)",
                maxLength: 4000,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ExtensionRulesJson",
                table: "utblLicSettings");
        }
    }
}
