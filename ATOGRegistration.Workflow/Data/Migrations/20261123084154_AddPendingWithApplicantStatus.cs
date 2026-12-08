using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ATOGRegistration.Workflow.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddPendingWithApplicantStatus : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.InsertData(
                table: "utblWfStatuses",
                columns: new[] { "Id", "Category", "Color", "CreatedById", "CreatedOn", "IsActive", "IsSystem", "LastModifiedById", "LastModifiedOn", "Name", "ServiceId", "SortOrder" },
                values: new object[] { 14, (byte)14, "warning", null, new DateTime(2026, 10, 17, 0, 0, 0, 0, DateTimeKind.Utc), true, true, null, null, "Pending with applicant", null, 140 });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DeleteData(
                table: "utblWfStatuses",
                keyColumn: "Id",
                keyValue: 14);
        }
    }
}
