using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ATOGRegistration.Licensing.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddIssueOnFeeAndDocuments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "DocumentLabel",
                table: "utblLicSettings",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "DocumentLandscape",
                table: "utblLicSettings",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "DocumentPageSize",
                table: "utblLicSettings",
                type: "nvarchar(10)",
                maxLength: 10,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DocumentView",
                table: "utblLicSettings",
                type: "nvarchar(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "IssueFeePurpose",
                table: "utblLicSettings",
                type: "nvarchar(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SnapshotJson",
                table: "utblLicLicences",
                type: "nvarchar(max)",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "DocumentLabel",
                table: "utblLicSettings");

            migrationBuilder.DropColumn(
                name: "DocumentLandscape",
                table: "utblLicSettings");

            migrationBuilder.DropColumn(
                name: "DocumentPageSize",
                table: "utblLicSettings");

            migrationBuilder.DropColumn(
                name: "DocumentView",
                table: "utblLicSettings");

            migrationBuilder.DropColumn(
                name: "IssueFeePurpose",
                table: "utblLicSettings");

            migrationBuilder.DropColumn(
                name: "SnapshotJson",
                table: "utblLicLicences");
        }
    }
}
