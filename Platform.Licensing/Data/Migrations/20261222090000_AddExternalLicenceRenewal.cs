using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Platform.Licensing.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddExternalLicenceRenewal : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ExternalRenewalEvidenceField",
                table: "utblLicSettings",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsExternalRenewal",
                table: "utblLicLicences",
                type: "bit",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ExternalRenewalEvidenceField",
                table: "utblLicSettings");

            migrationBuilder.DropColumn(
                name: "IsExternalRenewal",
                table: "utblLicLicences");
        }
    }
}
