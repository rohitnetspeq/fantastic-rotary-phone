using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ATOGRegistration.CMS.Data.Migrations
{
    /// <inheritdoc />
    public partial class RemoveWebsitePolicyServiceId : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
                IF EXISTS (SELECT 1 FROM [cms].[WebsitePolicies] GROUP BY [Key] HAVING COUNT(*) > 1)
                    THROW 50000, 'Duplicate website policy keys must be resolved before removing service IDs.', 1;");

            migrationBuilder.CreateIndex(
                name: "IX_WebsitePolicies_Key",
                schema: "cms",
                table: "WebsitePolicies",
                column: "Key",
                unique: true);

            migrationBuilder.DropIndex(
                name: "IX_WebsitePolicies_ServiceId_Key",
                schema: "cms",
                table: "WebsitePolicies");

            migrationBuilder.DropColumn(
                name: "ServiceId",
                schema: "cms",
                table: "WebsitePolicies");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("THROW 50000, 'Cannot restore discarded service IDs automatically. Restore from backup or perform a manual rollback.', 1;");
        }
    }
}
