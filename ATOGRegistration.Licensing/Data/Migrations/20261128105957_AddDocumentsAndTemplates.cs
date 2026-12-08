using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ATOGRegistration.Licensing.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddDocumentsAndTemplates : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "IssueActionKey",
                table: "utblLicSettings",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TemplateCode",
                table: "utblLicSettings",
                type: "nvarchar(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "VariantsJson",
                table: "utblLicSettings",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "ServiceCode",
                table: "utblLicSequences",
                type: "nvarchar(110)",
                maxLength: 110,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(50)",
                oldMaxLength: 50);

            migrationBuilder.AddColumn<string>(
                name: "DocumentView",
                table: "utblLicLicences",
                type: "nvarchar(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TemplateCode",
                table: "utblLicLicences",
                type: "nvarchar(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Title",
                table: "utblLicLicences",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "utblLicDocuments",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ServiceCode = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    DocumentKey = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    SubjectId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    SubjectNumber = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    HolderUserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    LicenceId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Number = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    Title = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    TemplateCode = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    DocumentView = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    IssuedOn = table.Column<DateTime>(type: "datetime2", nullable: false),
                    IssuedById = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: true),
                    ValidFrom = table.Column<DateTime>(type: "date", nullable: false),
                    ValidTo = table.Column<DateTime>(type: "date", nullable: true),
                    Status = table.Column<byte>(type: "tinyint", nullable: false),
                    RevokedReason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    SnapshotJson = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    CreatedOn = table.Column<DateTime>(type: "datetime2", nullable: false, defaultValueSql: "GETUTCDATE()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_utblLicDocuments", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "utblLicDocumentTypes",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ServiceCode = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    Key = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    Name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    SortOrder = table.Column<int>(type: "int", nullable: false),
                    IssueOn = table.Column<byte>(type: "tinyint", nullable: false),
                    IssueFeePurpose = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    IssueActionKey = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    ConditionJson = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    Numbering = table.Column<byte>(type: "tinyint", nullable: false),
                    NumberPattern = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    ValidityKind = table.Column<byte>(type: "tinyint", nullable: false),
                    DurationValue = table.Column<int>(type: "int", nullable: true),
                    DurationUnit = table.Column<byte>(type: "tinyint", nullable: true),
                    FixedEndMonth = table.Column<int>(type: "int", nullable: true),
                    FixedEndDay = table.Column<int>(type: "int", nullable: true),
                    ShortPeriodDays = table.Column<int>(type: "int", nullable: true),
                    TemplateCode = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    DocumentView = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    VariantsJson = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    PageSize = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: true),
                    Landscape = table.Column<bool>(type: "bit", nullable: false),
                    DownloadLabel = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    ApplicantCanDownload = table.Column<bool>(type: "bit", nullable: false, defaultValue: true),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    CreatedById = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    CreatedOn = table.Column<DateTime>(type: "datetime2", nullable: false, defaultValueSql: "GETUTCDATE()"),
                    LastModifiedById = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: true),
                    LastModifiedOn = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_utblLicDocumentTypes", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "utblLicTemplates",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Code = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    Name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Body = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Css = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    PageSize = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: true),
                    Landscape = table.Column<bool>(type: "bit", nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    CreatedById = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    CreatedOn = table.Column<DateTime>(type: "datetime2", nullable: false, defaultValueSql: "GETUTCDATE()"),
                    LastModifiedById = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: true),
                    LastModifiedOn = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_utblLicTemplates", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_utblLicDocuments_LicenceId",
                table: "utblLicDocuments",
                column: "LicenceId");

            migrationBuilder.CreateIndex(
                name: "IX_utblLicDocuments_Number",
                table: "utblLicDocuments",
                column: "Number");

            migrationBuilder.CreateIndex(
                name: "IX_utblLicDocuments_SubjectId_DocumentKey",
                table: "utblLicDocuments",
                columns: new[] { "SubjectId", "DocumentKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_utblLicDocumentTypes_ServiceCode_Key",
                table: "utblLicDocumentTypes",
                columns: new[] { "ServiceCode", "Key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_utblLicTemplates_Code",
                table: "utblLicTemplates",
                column: "Code",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "utblLicDocuments");

            migrationBuilder.DropTable(
                name: "utblLicDocumentTypes");

            migrationBuilder.DropTable(
                name: "utblLicTemplates");

            migrationBuilder.DropColumn(
                name: "IssueActionKey",
                table: "utblLicSettings");

            migrationBuilder.DropColumn(
                name: "TemplateCode",
                table: "utblLicSettings");

            migrationBuilder.DropColumn(
                name: "VariantsJson",
                table: "utblLicSettings");

            migrationBuilder.DropColumn(
                name: "DocumentView",
                table: "utblLicLicences");

            migrationBuilder.DropColumn(
                name: "TemplateCode",
                table: "utblLicLicences");

            migrationBuilder.DropColumn(
                name: "Title",
                table: "utblLicLicences");

            migrationBuilder.AlterColumn<string>(
                name: "ServiceCode",
                table: "utblLicSequences",
                type: "nvarchar(50)",
                maxLength: 50,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(110)",
                oldMaxLength: 110);
        }
    }
}
