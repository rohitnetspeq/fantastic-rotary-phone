using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ATOGRegistration.Licensing.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddLicenceNumberingAndImport : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "EarlierMustMatchRecords",
                table: "utblLicSettings",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "CarriedValuesJson",
                table: "utblLicSettings",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<byte>(
                name: "EarlierNumbering",
                table: "utblLicSettings",
                type: "tinyint",
                nullable: false,
                defaultValue: (byte)2);

            migrationBuilder.AddColumn<byte>(
                name: "MigratedNumbering",
                table: "utblLicSettings",
                type: "tinyint",
                nullable: false,
                defaultValue: (byte)2);

            migrationBuilder.AddColumn<string>(
                name: "OldSerialPattern",
                table: "utblLicSettings",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ReformatPattern",
                table: "utblLicSettings",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<byte>(
                name: "RenewalNumbering",
                table: "utblLicSettings",
                type: "tinyint",
                nullable: false,
                defaultValue: (byte)1);

            // "Renewal keeps the number" becomes the renewal's numbering (Keep), then goes
            migrationBuilder.Sql("UPDATE utblLicSettings SET RenewalNumbering = 2 WHERE RenewalKeepsNumber = 1;");
            migrationBuilder.DropColumn(
                name: "RenewalKeepsNumber",
                table: "utblLicSettings");

            migrationBuilder.AddColumn<string>(
                name: "EarlierNumber",
                table: "utblLicLicences",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "HolderName",
                table: "utblLicLicences",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsImported",
                table: "utblLicLicences",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "ValuesJson",
                table: "utblLicLicences",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_utblLicLicences_EarlierNumber",
                table: "utblLicLicences",
                column: "EarlierNumber");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "RenewalKeepsNumber",
                table: "utblLicSettings",
                type: "bit",
                nullable: false,
                defaultValue: false);
            migrationBuilder.Sql("UPDATE utblLicSettings SET RenewalKeepsNumber = 1 WHERE RenewalNumbering = 2;");

            migrationBuilder.DropIndex(
                name: "IX_utblLicLicences_EarlierNumber",
                table: "utblLicLicences");

            migrationBuilder.DropColumn(
                name: "CarriedValuesJson",
                table: "utblLicSettings");

            migrationBuilder.DropColumn(
                name: "EarlierNumbering",
                table: "utblLicSettings");

            migrationBuilder.DropColumn(
                name: "MigratedNumbering",
                table: "utblLicSettings");

            migrationBuilder.DropColumn(
                name: "OldSerialPattern",
                table: "utblLicSettings");

            migrationBuilder.DropColumn(
                name: "ReformatPattern",
                table: "utblLicSettings");

            migrationBuilder.DropColumn(
                name: "RenewalNumbering",
                table: "utblLicSettings");

            migrationBuilder.DropColumn(
                name: "EarlierNumber",
                table: "utblLicLicences");

            migrationBuilder.DropColumn(
                name: "HolderName",
                table: "utblLicLicences");

            migrationBuilder.DropColumn(
                name: "IsImported",
                table: "utblLicLicences");

            migrationBuilder.DropColumn(
                name: "ValuesJson",
                table: "utblLicLicences");

            migrationBuilder.DropColumn(
                name: "EarlierMustMatchRecords",
                table: "utblLicSettings");
        }
    }
}
