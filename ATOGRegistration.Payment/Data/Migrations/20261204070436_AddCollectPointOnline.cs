using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ATOGRegistration.Payment.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddCollectPointOnline : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "AllowOnline",
                table: "utblPayCollectPoints",
                type: "bit",
                nullable: false,
                defaultValue: true); // existing stages kept taking online payment
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "AllowOnline",
                table: "utblPayCollectPoints");
        }
    }
}
