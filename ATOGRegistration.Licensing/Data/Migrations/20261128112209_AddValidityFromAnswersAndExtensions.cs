using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ATOGRegistration.Licensing.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddValidityFromAnswersAndExtensions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "DurationField",
                table: "utblLicSettings",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ExtensionDaysField",
                table: "utblLicSettings",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ExtensionFields",
                table: "utblLicSettings",
                type: "nvarchar(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ExtensionMaxCount",
                table: "utblLicSettings",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ExtensionMaxDays",
                table: "utblLicSettings",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ExtensionMaxField",
                table: "utblLicSettings",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ExtensionToField",
                table: "utblLicSettings",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "ExtensionsAllowed",
                table: "utblLicSettings",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "MaxValidDays",
                table: "utblLicSettings",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ValidFromField",
                table: "utblLicSettings",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ValidToField",
                table: "utblLicSettings",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ValidityRulesJson",
                table: "utblLicSettings",
                type: "nvarchar(4000)",
                maxLength: 4000,
                nullable: true);

            migrationBuilder.AddColumn<byte>(
                name: "AmendmentKind",
                table: "utblLicLicences",
                type: "tinyint",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ExtensionCount",
                table: "utblLicLicences",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "DurationField",
                table: "utblLicDocumentTypes",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "MaxValidDays",
                table: "utblLicDocumentTypes",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ValidFromField",
                table: "utblLicDocumentTypes",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ValidToField",
                table: "utblLicDocumentTypes",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ValidityRulesJson",
                table: "utblLicDocumentTypes",
                type: "nvarchar(4000)",
                maxLength: 4000,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "DurationField",
                table: "utblLicSettings");

            migrationBuilder.DropColumn(
                name: "ExtensionDaysField",
                table: "utblLicSettings");

            migrationBuilder.DropColumn(
                name: "ExtensionFields",
                table: "utblLicSettings");

            migrationBuilder.DropColumn(
                name: "ExtensionMaxCount",
                table: "utblLicSettings");

            migrationBuilder.DropColumn(
                name: "ExtensionMaxDays",
                table: "utblLicSettings");

            migrationBuilder.DropColumn(
                name: "ExtensionMaxField",
                table: "utblLicSettings");

            migrationBuilder.DropColumn(
                name: "ExtensionToField",
                table: "utblLicSettings");

            migrationBuilder.DropColumn(
                name: "ExtensionsAllowed",
                table: "utblLicSettings");

            migrationBuilder.DropColumn(
                name: "MaxValidDays",
                table: "utblLicSettings");

            migrationBuilder.DropColumn(
                name: "ValidFromField",
                table: "utblLicSettings");

            migrationBuilder.DropColumn(
                name: "ValidToField",
                table: "utblLicSettings");

            migrationBuilder.DropColumn(
                name: "ValidityRulesJson",
                table: "utblLicSettings");

            migrationBuilder.DropColumn(
                name: "AmendmentKind",
                table: "utblLicLicences");

            migrationBuilder.DropColumn(
                name: "ExtensionCount",
                table: "utblLicLicences");

            migrationBuilder.DropColumn(
                name: "DurationField",
                table: "utblLicDocumentTypes");

            migrationBuilder.DropColumn(
                name: "MaxValidDays",
                table: "utblLicDocumentTypes");

            migrationBuilder.DropColumn(
                name: "ValidFromField",
                table: "utblLicDocumentTypes");

            migrationBuilder.DropColumn(
                name: "ValidToField",
                table: "utblLicDocumentTypes");

            migrationBuilder.DropColumn(
                name: "ValidityRulesJson",
                table: "utblLicDocumentTypes");
        }
    }
}
