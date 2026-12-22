using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ATOGRegistration.Licensing.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddLicenceApplicantCanDownload : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "ApplicantCanDownload",
                table: "utblLicSettings",
                type: "bit",
                nullable: false,
                defaultValue: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ApplicantCanDownload",
                table: "utblLicSettings");
        }
    }
}
