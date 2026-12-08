using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ATOGRegistration.Payment.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddGatewayUrls : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ApiUrl",
                table: "utblPayMerchants",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PaymentPageUrl",
                table: "utblPayMerchants",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ReturnBaseUrl",
                table: "utblPayMerchants",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "StatusApiUrl",
                table: "utblPayMerchants",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "WebhookBaseUrl",
                table: "utblPayMerchants",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ApiUrl",
                table: "utblPayMerchants");

            migrationBuilder.DropColumn(
                name: "PaymentPageUrl",
                table: "utblPayMerchants");

            migrationBuilder.DropColumn(
                name: "ReturnBaseUrl",
                table: "utblPayMerchants");

            migrationBuilder.DropColumn(
                name: "StatusApiUrl",
                table: "utblPayMerchants");

            migrationBuilder.DropColumn(
                name: "WebhookBaseUrl",
                table: "utblPayMerchants");
        }
    }
}
