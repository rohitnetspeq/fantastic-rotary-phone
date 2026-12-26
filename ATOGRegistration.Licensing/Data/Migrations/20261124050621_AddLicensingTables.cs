using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ATOGRegistration.Licensing.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddLicensingTables : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "utblLicLicences",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ServiceCode = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    SubjectId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    SubjectNumber = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    LicenceNumber = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    HolderUserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    IssuedOn = table.Column<DateTime>(type: "datetime2", nullable: false),
                    IssuedById = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: true),
                    ValidFrom = table.Column<DateTime>(type: "date", nullable: false),
                    ValidTo = table.Column<DateTime>(type: "date", nullable: true),
                    Status = table.Column<byte>(type: "tinyint", nullable: false),
                    RevokedReason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    PreviousLicenceId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RenewedByLicenceId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RenewalSubjectId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: true),
                    RenewalStartedOn = table.Column<DateTime>(type: "datetime2", nullable: true),
                    LastReminderDays = table.Column<int>(type: "int", nullable: true),
                    CreatedOn = table.Column<DateTime>(type: "datetime2", nullable: false, defaultValueSql: "GETUTCDATE()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_utblLicLicences", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "utblLicSequences",
                columns: table => new
                {
                    ServiceCode = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    Period = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    LastValue = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_utblLicSequences", x => new { x.ServiceCode, x.Period });
                });

            migrationBuilder.CreateTable(
                name: "utblLicSettings",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ServiceCode = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    Name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    IssueOn = table.Column<byte>(type: "tinyint", nullable: false),
                    NumberPattern = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    ValidityKind = table.Column<byte>(type: "tinyint", nullable: false),
                    DurationValue = table.Column<int>(type: "int", nullable: true),
                    DurationUnit = table.Column<byte>(type: "tinyint", nullable: true),
                    FixedEndMonth = table.Column<int>(type: "int", nullable: true),
                    FixedEndDay = table.Column<int>(type: "int", nullable: true),
                    ShortPeriodDays = table.Column<int>(type: "int", nullable: true),
                    RenewalOpensDaysBefore = table.Column<int>(type: "int", nullable: true),
                    GraceDays = table.Column<int>(type: "int", nullable: false),
                    RenewableAfterGrace = table.Column<bool>(type: "bit", nullable: false),
                    RenewalStart = table.Column<byte>(type: "tinyint", nullable: false),
                    RenewalMode = table.Column<byte>(type: "tinyint", nullable: false, defaultValue: (byte)1),
                    RenewalFormId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    RenewalFeePurpose = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    ReminderDays = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    CreatedById = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    CreatedOn = table.Column<DateTime>(type: "datetime2", nullable: false, defaultValueSql: "GETUTCDATE()"),
                    LastModifiedById = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: true),
                    LastModifiedOn = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_utblLicSettings", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_utblLicLicences_HolderUserId",
                table: "utblLicLicences",
                column: "HolderUserId");

            migrationBuilder.CreateIndex(
                name: "IX_utblLicLicences_LicenceNumber",
                table: "utblLicLicences",
                column: "LicenceNumber",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_utblLicLicences_RenewalSubjectId",
                table: "utblLicLicences",
                column: "RenewalSubjectId");

            migrationBuilder.CreateIndex(
                name: "IX_utblLicLicences_Status_ValidTo",
                table: "utblLicLicences",
                columns: new[] { "Status", "ValidTo" });

            migrationBuilder.CreateIndex(
                name: "IX_utblLicLicences_SubjectId",
                table: "utblLicLicences",
                column: "SubjectId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_utblLicSettings_ServiceCode",
                table: "utblLicSettings",
                column: "ServiceCode",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "utblLicLicences");

            migrationBuilder.DropTable(
                name: "utblLicSequences");

            migrationBuilder.DropTable(
                name: "utblLicSettings");
        }
    }
}
