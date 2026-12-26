using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ATOGRegistration.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddFormAutosave : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "utblFormAutosaves",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    UserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    Scope = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    DataJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    SavedOn = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_utblFormAutosaves", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_utblFormAutosaves_UserId_Scope",
                table: "utblFormAutosaves",
                columns: new[] { "UserId", "Scope" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "utblFormAutosaves");
        }
    }
}
