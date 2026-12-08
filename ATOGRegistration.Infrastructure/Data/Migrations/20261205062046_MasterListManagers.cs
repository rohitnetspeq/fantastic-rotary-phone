using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ATOGRegistration.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class MasterListManagers : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "ManagersByJurisdiction",
                schema: "dbo",
                table: "utblMstLists",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "utblMstListManagers",
                schema: "dbo",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ListID = table.Column<int>(type: "int", nullable: false),
                    RoleName = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                    UserId = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true),
                    CreatedBy = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false),
                    CreatedOn = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_utblMstListManagers", x => x.Id);
                    table.ForeignKey(
                        name: "FK_utblMstListManagers_utblMstLists_ListID",
                        column: x => x.ListID,
                        principalSchema: "dbo",
                        principalTable: "utblMstLists",
                        principalColumn: "ListID",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_utblMstListItems_ListID_IsActive_Name",
                schema: "dbo",
                table: "utblMstListItems",
                columns: new[] { "ListID", "IsActive", "Name" });

            migrationBuilder.CreateIndex(
                name: "IX_utblMstListManagers_ListID",
                schema: "dbo",
                table: "utblMstListManagers",
                column: "ListID");

            migrationBuilder.CreateIndex(
                name: "IX_utblMstListManagers_RoleName",
                schema: "dbo",
                table: "utblMstListManagers",
                column: "RoleName");

            migrationBuilder.CreateIndex(
                name: "IX_utblMstListManagers_UserId",
                schema: "dbo",
                table: "utblMstListManagers",
                column: "UserId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "utblMstListManagers",
                schema: "dbo");

            migrationBuilder.DropIndex(
                name: "IX_utblMstListItems_ListID_IsActive_Name",
                schema: "dbo",
                table: "utblMstListItems");

            migrationBuilder.DropColumn(
                name: "ManagersByJurisdiction",
                schema: "dbo",
                table: "utblMstLists");
        }
    }
}
