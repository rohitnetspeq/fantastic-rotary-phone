using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ATOGRegistration.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddDocumentRuleFormats : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "TemplateName",
                schema: "dbo",
                table: "utblFormDocumentRules",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TemplatePath",
                schema: "dbo",
                table: "utblFormDocumentRules",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "TemplateName",
                schema: "dbo",
                table: "utblFormDocumentRules");

            migrationBuilder.DropColumn(
                name: "TemplatePath",
                schema: "dbo",
                table: "utblFormDocumentRules");
        }
    }
}
