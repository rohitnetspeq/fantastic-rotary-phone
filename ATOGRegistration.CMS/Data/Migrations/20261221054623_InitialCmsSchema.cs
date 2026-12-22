using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ATOGRegistration.CMS.Data.Migrations
{
    /// <inheritdoc />
    public partial class InitialCmsSchema : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(name: "cms");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
        }
    }
}
