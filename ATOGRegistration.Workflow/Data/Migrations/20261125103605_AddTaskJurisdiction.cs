using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ATOGRegistration.Workflow.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddTaskJurisdiction : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_utblWfUserJurisdictions_UserId_ValueId",
                table: "utblWfUserJurisdictions");

            migrationBuilder.AlterColumn<long>(
                name: "ValueId",
                table: "utblWfUserJurisdictions",
                type: "bigint",
                nullable: true,
                oldClrType: typeof(long),
                oldType: "bigint");

            migrationBuilder.AddColumn<int>(
                name: "JurisdictionLevelId",
                table: "utblWfTasks",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "JurisdictionPath",
                table: "utblWfTasks",
                type: "nvarchar(400)",
                maxLength: 400,
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "JurisdictionValueId",
                table: "utblWfTasks",
                type: "bigint",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_utblWfUserJurisdictions_UserId_ValueId",
                table: "utblWfUserJurisdictions",
                columns: new[] { "UserId", "ValueId" },
                unique: true,
                filter: "[ValueId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_utblWfTasks_JurisdictionLevelId",
                table: "utblWfTasks",
                column: "JurisdictionLevelId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_utblWfUserJurisdictions_UserId_ValueId",
                table: "utblWfUserJurisdictions");

            migrationBuilder.DropIndex(
                name: "IX_utblWfTasks_JurisdictionLevelId",
                table: "utblWfTasks");

            migrationBuilder.DropColumn(
                name: "JurisdictionLevelId",
                table: "utblWfTasks");

            migrationBuilder.DropColumn(
                name: "JurisdictionPath",
                table: "utblWfTasks");

            migrationBuilder.DropColumn(
                name: "JurisdictionValueId",
                table: "utblWfTasks");

            migrationBuilder.AlterColumn<long>(
                name: "ValueId",
                table: "utblWfUserJurisdictions",
                type: "bigint",
                nullable: false,
                defaultValue: 0L,
                oldClrType: typeof(long),
                oldType: "bigint",
                oldNullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_utblWfUserJurisdictions_UserId_ValueId",
                table: "utblWfUserJurisdictions",
                columns: new[] { "UserId", "ValueId" },
                unique: true);
        }
    }
}
