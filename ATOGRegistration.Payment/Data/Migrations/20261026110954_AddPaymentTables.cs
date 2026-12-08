using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ATOGRegistration.Payment.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddPaymentTables : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "utblPayCallbackLogs",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TransactionId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Gateway = table.Column<byte>(type: "tinyint", nullable: false),
                    Source = table.Column<byte>(type: "tinyint", nullable: false),
                    PayloadJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Verified = table.Column<bool>(type: "bit", nullable: false),
                    Note = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    ReceivedOn = table.Column<DateTime>(type: "datetime2", nullable: false, defaultValueSql: "GETUTCDATE()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_utblPayCallbackLogs", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "utblPayFeeRules",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ServiceCode = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    Purpose = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    DistrictID = table.Column<long>(type: "bigint", nullable: true),
                    Label = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Kind = table.Column<byte>(type: "tinyint", nullable: false),
                    Amount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    FieldPath = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    MinAmount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: true),
                    MaxAmount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: true),
                    SortOrder = table.Column<int>(type: "int", nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    CreatedById = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    CreatedOn = table.Column<DateTime>(type: "datetime2", nullable: false, defaultValueSql: "GETUTCDATE()"),
                    LastModifiedById = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: true),
                    LastModifiedOn = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_utblPayFeeRules", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "utblPayMerchants",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ServiceCode = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    DisplayName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Gateway = table.Column<byte>(type: "tinyint", nullable: false),
                    Environment = table.Column<byte>(type: "tinyint", nullable: false),
                    MerchantKey = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    ClientId = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    SecretProtected = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    WebhookSecretProtected = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    EncryptionKeyProtected = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    SigningKeyId = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    EncryptionKeyId = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    ItemCode = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    CreatedById = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    CreatedOn = table.Column<DateTime>(type: "datetime2", nullable: false, defaultValueSql: "GETUTCDATE()"),
                    LastModifiedById = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: true),
                    LastModifiedOn = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_utblPayMerchants", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "utblPayTransactions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OrderId = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    ServiceCode = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    SubjectId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    SubjectNumber = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    Purpose = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    PayerUserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    PayerName = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    PayerEmail = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                    PayerPhone = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                    Amount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    Currency = table.Column<string>(type: "nvarchar(3)", maxLength: 3, nullable: false),
                    BreakdownJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    MerchantId = table.Column<int>(type: "int", nullable: false),
                    Gateway = table.Column<byte>(type: "tinyint", nullable: false),
                    Environment = table.Column<byte>(type: "tinyint", nullable: false),
                    Status = table.Column<byte>(type: "tinyint", nullable: false),
                    GatewayOrderId = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    GatewayPaymentId = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    BankReference = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    PaymentMode = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    StatusMessage = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    CreatedOn = table.Column<DateTime>(type: "datetime2", nullable: false, defaultValueSql: "GETUTCDATE()"),
                    CompletedOn = table.Column<DateTime>(type: "datetime2", nullable: true),
                    LastCheckedOn = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CheckCount = table.Column<int>(type: "int", nullable: false),
                    ContinueUrl = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    NotifiedOn = table.Column<DateTime>(type: "datetime2", nullable: true),
                    NotifyError = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_utblPayTransactions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_utblPayTransactions_utblPayMerchants_MerchantId",
                        column: x => x.MerchantId,
                        principalTable: "utblPayMerchants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_utblPayCallbackLogs_TransactionId",
                table: "utblPayCallbackLogs",
                column: "TransactionId");

            migrationBuilder.CreateIndex(
                name: "IX_utblPayFeeRules_ServiceCode_Purpose_DistrictID",
                table: "utblPayFeeRules",
                columns: new[] { "ServiceCode", "Purpose", "DistrictID" });

            migrationBuilder.CreateIndex(
                name: "IX_utblPayMerchants_ServiceCode",
                table: "utblPayMerchants",
                column: "ServiceCode",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_utblPayTransactions_MerchantId",
                table: "utblPayTransactions",
                column: "MerchantId");

            migrationBuilder.CreateIndex(
                name: "IX_utblPayTransactions_OrderId",
                table: "utblPayTransactions",
                column: "OrderId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_utblPayTransactions_Status_CreatedOn",
                table: "utblPayTransactions",
                columns: new[] { "Status", "CreatedOn" });

            migrationBuilder.CreateIndex(
                name: "IX_utblPayTransactions_SubjectId_Purpose",
                table: "utblPayTransactions",
                columns: new[] { "SubjectId", "Purpose" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "utblPayCallbackLogs");

            migrationBuilder.DropTable(
                name: "utblPayFeeRules");

            migrationBuilder.DropTable(
                name: "utblPayTransactions");

            migrationBuilder.DropTable(
                name: "utblPayMerchants");
        }
    }
}
