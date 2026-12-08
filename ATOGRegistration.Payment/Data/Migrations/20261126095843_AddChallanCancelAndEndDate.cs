using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ATOGRegistration.Payment.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddChallanCancelAndEndDate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ChallanEndsOn",
                table: "utblPayCollectPoints",
                type: "nvarchar(5)",
                maxLength: 5,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CancelReason",
                table: "utblPayChallans",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "CancelledOn",
                table: "utblPayChallans",
                type: "datetime2",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ChallanEndsOn",
                table: "utblPayCollectPoints");

            migrationBuilder.DropColumn(
                name: "CancelReason",
                table: "utblPayChallans");

            migrationBuilder.DropColumn(
                name: "CancelledOn",
                table: "utblPayChallans");
        }
    }
}
