using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ATOGRegistration.DynamicDashboard.Data.Migrations
{
    /// <inheritdoc />
    public partial class RenameDashboardRoleColumn : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropPrimaryKey(
                name: "PK_Roles",
                schema: "dashboard",
                table: "Roles");

            migrationBuilder.DropColumn(
                name: "RoleID",
                schema: "dashboard",
                table: "Roles");

            migrationBuilder.AddColumn<string>(
                name: "Role",
                schema: "dashboard",
                table: "Roles",
                type: "nvarchar(256)",
                maxLength: 256,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddPrimaryKey(
                name: "PK_Roles",
                schema: "dashboard",
                table: "Roles",
                columns: new[] { "DashboardID", "Role" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropPrimaryKey(
                name: "PK_Roles",
                schema: "dashboard",
                table: "Roles");

            migrationBuilder.DropColumn(
                name: "Role",
                schema: "dashboard",
                table: "Roles");

            migrationBuilder.AddColumn<string>(
                name: "RoleID",
                schema: "dashboard",
                table: "Roles",
                type: "nvarchar(450)",
                maxLength: 450,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddPrimaryKey(
                name: "PK_Roles",
                schema: "dashboard",
                table: "Roles",
                columns: new[] { "DashboardID", "RoleID" });
        }
    }
}
