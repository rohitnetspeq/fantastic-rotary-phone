using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ATOGRegistration.Payment.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddMerchantServices : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "utblPayMerchantServices",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    MerchantId = table.Column<int>(type: "int", nullable: false),
                    ServiceCode = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_utblPayMerchantServices", x => x.Id);
                    table.ForeignKey(
                        name: "FK_utblPayMerchantServices_utblPayMerchants_MerchantId",
                        column: x => x.MerchantId,
                        principalTable: "utblPayMerchants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_utblPayMerchantServices_MerchantId",
                table: "utblPayMerchantServices",
                column: "MerchantId");

            migrationBuilder.CreateIndex(
                name: "IX_utblPayMerchantServices_ServiceCode",
                table: "utblPayMerchantServices",
                column: "ServiceCode",
                unique: true);

            // Existing accounts keep collecting for the application type they were created for
            migrationBuilder.Sql(
                "INSERT INTO utblPayMerchantServices (MerchantId, ServiceCode) SELECT Id, ServiceCode FROM utblPayMerchants;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "utblPayMerchantServices");
        }
    }
}
