using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ATOGRegistration.Licensing.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddLicenceVersionsAndAmendments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_utblLicLicences_LicenceNumber",
                table: "utblLicLicences");

            migrationBuilder.AddColumn<string>(
                name: "AmendmentFields",
                table: "utblLicSettings",
                type: "nvarchar(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "AmendmentWhileRenewalDue",
                table: "utblLicSettings",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "AmendmentsAllowed",
                table: "utblLicSettings",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "ExistingNumberField",
                table: "utblLicSettings",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RenewalEditableFields",
                table: "utblLicSettings",
                type: "nvarchar(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "RenewalKeepsNumber",
                table: "utblLicSettings",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<Guid>(
                name: "AmendedByLicenceId",
                table: "utblLicLicences",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "AmendmentStartedOn",
                table: "utblLicLicences",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "AmendmentSubjectId",
                table: "utblLicLicences",
                type: "nvarchar(450)",
                maxLength: 450,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Version",
                table: "utblLicLicences",
                type: "int",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.CreateIndex(
                name: "IX_utblLicLicences_AmendmentSubjectId",
                table: "utblLicLicences",
                column: "AmendmentSubjectId");

            migrationBuilder.CreateIndex(
                name: "IX_utblLicLicences_LicenceNumber_Version",
                table: "utblLicLicences",
                columns: new[] { "LicenceNumber", "Version" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_utblLicLicences_AmendmentSubjectId",
                table: "utblLicLicences");

            migrationBuilder.DropIndex(
                name: "IX_utblLicLicences_LicenceNumber_Version",
                table: "utblLicLicences");

            migrationBuilder.DropColumn(
                name: "AmendmentFields",
                table: "utblLicSettings");

            migrationBuilder.DropColumn(
                name: "AmendmentWhileRenewalDue",
                table: "utblLicSettings");

            migrationBuilder.DropColumn(
                name: "AmendmentsAllowed",
                table: "utblLicSettings");

            migrationBuilder.DropColumn(
                name: "ExistingNumberField",
                table: "utblLicSettings");

            migrationBuilder.DropColumn(
                name: "RenewalEditableFields",
                table: "utblLicSettings");

            migrationBuilder.DropColumn(
                name: "RenewalKeepsNumber",
                table: "utblLicSettings");

            migrationBuilder.DropColumn(
                name: "AmendedByLicenceId",
                table: "utblLicLicences");

            migrationBuilder.DropColumn(
                name: "AmendmentStartedOn",
                table: "utblLicLicences");

            migrationBuilder.DropColumn(
                name: "AmendmentSubjectId",
                table: "utblLicLicences");

            migrationBuilder.DropColumn(
                name: "Version",
                table: "utblLicLicences");

            migrationBuilder.CreateIndex(
                name: "IX_utblLicLicences_LicenceNumber",
                table: "utblLicLicences",
                column: "LicenceNumber",
                unique: true);
        }
    }
}
