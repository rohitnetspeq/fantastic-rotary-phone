using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ATOGRegistration.Workflow.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddTaskReminders : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "LastReminderOn",
                table: "utblWfTasks",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ReminderCount",
                table: "utblWfTasks",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateIndex(
                name: "IX_utblWfTasks_Sla",
                table: "utblWfTasks",
                columns: new[] { "Status", "DueOn" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_utblWfTasks_Sla",
                table: "utblWfTasks");

            migrationBuilder.DropColumn(
                name: "LastReminderOn",
                table: "utblWfTasks");

            migrationBuilder.DropColumn(
                name: "ReminderCount",
                table: "utblWfTasks");
        }
    }
}
