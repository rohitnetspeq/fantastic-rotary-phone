using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ATOGRegistration.Payment.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddPayerDetails : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "DefaultEmail",
                table: "utblPayMerchants",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DefaultPhone",
                table: "utblPayMerchants",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "utblPayServiceSettings",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ServiceCode = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    PayerNameField = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    PayerEmailField = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    PayerPhoneField = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    LastModifiedById = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: true),
                    LastModifiedOn = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_utblPayServiceSettings", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_utblPayServiceSettings_ServiceCode",
                table: "utblPayServiceSettings",
                column: "ServiceCode",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "utblPayServiceSettings");

            migrationBuilder.DropColumn(
                name: "DefaultEmail",
                table: "utblPayMerchants");

            migrationBuilder.DropColumn(
                name: "DefaultPhone",
                table: "utblPayMerchants");
        }
    }
}
