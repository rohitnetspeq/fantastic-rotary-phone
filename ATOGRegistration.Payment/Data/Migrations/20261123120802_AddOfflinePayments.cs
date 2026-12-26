using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ATOGRegistration.Payment.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddOfflinePayments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<int>(
                name: "MerchantId",
                table: "utblPayTransactions",
                type: "int",
                nullable: true,
                oldClrType: typeof(int),
                oldType: "int");

            migrationBuilder.AddColumn<bool>(
                name: "IsOffline",
                table: "utblPayTransactions",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "OfflineBank",
                table: "utblPayTransactions",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "OfflinePaidOn",
                table: "utblPayTransactions",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ReceiptName",
                table: "utblPayTransactions",
                type: "nvarchar(255)",
                maxLength: 255,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ReceiptPath",
                table: "utblPayTransactions",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "VerifiedById",
                table: "utblPayTransactions",
                type: "nvarchar(450)",
                maxLength: 450,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "VerifiedOn",
                table: "utblPayTransactions",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "AllowOffline",
                table: "utblPayCollectPoints",
                type: "bit",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "IsOffline",
                table: "utblPayTransactions");

            migrationBuilder.DropColumn(
                name: "OfflineBank",
                table: "utblPayTransactions");

            migrationBuilder.DropColumn(
                name: "OfflinePaidOn",
                table: "utblPayTransactions");

            migrationBuilder.DropColumn(
                name: "ReceiptName",
                table: "utblPayTransactions");

            migrationBuilder.DropColumn(
                name: "ReceiptPath",
                table: "utblPayTransactions");

            migrationBuilder.DropColumn(
                name: "VerifiedById",
                table: "utblPayTransactions");

            migrationBuilder.DropColumn(
                name: "VerifiedOn",
                table: "utblPayTransactions");

            migrationBuilder.DropColumn(
                name: "AllowOffline",
                table: "utblPayCollectPoints");

            migrationBuilder.AlterColumn<int>(
                name: "MerchantId",
                table: "utblPayTransactions",
                type: "int",
                nullable: false,
                defaultValue: 0,
                oldClrType: typeof(int),
                oldType: "int",
                oldNullable: true);
        }
    }
}
