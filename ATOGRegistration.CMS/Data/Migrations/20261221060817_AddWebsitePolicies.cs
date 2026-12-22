using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ATOGRegistration.CMS.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddWebsitePolicies : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "cms");

            migrationBuilder.CreateTable(
                name: "WebsitePolicies",
                schema: "cms",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ServiceId = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    Key = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    DraftTitle = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    DraftHtml = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    PublishedTitle = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    PublishedHtml = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    UpdatedBy = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    PublishedBy = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: true),
                    PublishedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WebsitePolicies", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_WebsitePolicies_ServiceId_Key",
                schema: "cms",
                table: "WebsitePolicies",
                columns: new[] { "ServiceId", "Key" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "WebsitePolicies",
                schema: "cms");
        }
    }
}
