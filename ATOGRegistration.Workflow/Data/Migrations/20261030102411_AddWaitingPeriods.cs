using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ATOGRegistration.Workflow.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddWaitingPeriods : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "ElapsesOn",
                table: "utblWfTasks",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsTimer",
                table: "utblWfTasks",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateIndex(
                name: "IX_utblWfTasks_Timers",
                table: "utblWfTasks",
                columns: new[] { "IsTimer", "Status", "ElapsesOn" },
                filter: "[IsTimer] = 1");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_utblWfTasks_Timers",
                table: "utblWfTasks");

            migrationBuilder.DropColumn(
                name: "ElapsesOn",
                table: "utblWfTasks");

            migrationBuilder.DropColumn(
                name: "IsTimer",
                table: "utblWfTasks");
        }
    }
}
