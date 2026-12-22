using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ATOGRegistration.Workflow.Data.Migrations
{
    /// <inheritdoc />
    public partial class OrganisationFromMasters : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "MasterCode",
                table: "utblWfOrgUnits",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MasterItemId",
                table: "utblWfOrgUnits",
                type: "nvarchar(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MasterItemId",
                table: "utblWfDesignations",
                type: "nvarchar(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_utblWfOrgUnits_MasterCode_MasterItemId",
                table: "utblWfOrgUnits",
                columns: new[] { "MasterCode", "MasterItemId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_utblWfOrgUnits_MasterCode_MasterItemId",
                table: "utblWfOrgUnits");

            migrationBuilder.DropColumn(
                name: "MasterCode",
                table: "utblWfOrgUnits");

            migrationBuilder.DropColumn(
                name: "MasterItemId",
                table: "utblWfOrgUnits");

            migrationBuilder.DropColumn(
                name: "MasterItemId",
                table: "utblWfDesignations");
        }
    }
}
