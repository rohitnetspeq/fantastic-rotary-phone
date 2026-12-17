using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ATOGRegistration.Csc.Data.Migrations
{
    /// <inheritdoc />
    public partial class CscPayments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "utblCscPaymentLogs",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    PaymentId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    MerchantTxn = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    Source = table.Column<byte>(type: "tinyint", nullable: false),
                    Verified = table.Column<bool>(type: "bit", nullable: false),
                    TxnStatus = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                    StatusMessage = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    CscTxn = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    CscId = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    TxnAmount = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: true),
                    FieldsJson = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    Problem = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    CreatedOn = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_utblCscPaymentLogs", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "utblCscPayments",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    MerchantTxn = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    SubjectId = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    SubjectNumber = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    ServiceCode = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    VleUserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    CscId = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    VleName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    Kind = table.Column<byte>(type: "tinyint", nullable: false),
                    Amount = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    Status = table.Column<byte>(type: "tinyint", nullable: false),
                    CscTxn = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    StatusMessage = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    ContinueUrl = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    CreatedOn = table.Column<DateTime>(type: "datetime2", nullable: false),
                    PaidOn = table.Column<DateTime>(type: "datetime2", nullable: true),
                    LastCheckedOn = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CheckCount = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_utblCscPayments", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_utblCscPaymentLogs_MerchantTxn",
                table: "utblCscPaymentLogs",
                column: "MerchantTxn");

            migrationBuilder.CreateIndex(
                name: "IX_utblCscPaymentLogs_PaymentId",
                table: "utblCscPaymentLogs",
                column: "PaymentId");

            migrationBuilder.CreateIndex(
                name: "IX_utblCscPayments_MerchantTxn",
                table: "utblCscPayments",
                column: "MerchantTxn",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_utblCscPayments_Status_CreatedOn",
                table: "utblCscPayments",
                columns: new[] { "Status", "CreatedOn" });

            migrationBuilder.CreateIndex(
                name: "IX_utblCscPayments_SubjectId_VleUserId_Status",
                table: "utblCscPayments",
                columns: new[] { "SubjectId", "VleUserId", "Status" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "utblCscPaymentLogs");

            migrationBuilder.DropTable(
                name: "utblCscPayments");
        }
    }
}
