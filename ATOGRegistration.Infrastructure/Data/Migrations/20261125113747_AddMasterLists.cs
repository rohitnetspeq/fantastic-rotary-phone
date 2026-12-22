using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ATOGRegistration.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddMasterLists : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "utblMstLists",
                schema: "dbo",
                columns: table => new
                {
                    ListID = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Code = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    Name = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    ParentListID = table.Column<int>(type: "int", nullable: true),
                    SortOrder = table.Column<int>(type: "int", nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false, defaultValue: true),
                    LastUpdatedBy = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false),
                    TransDate = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_utblMstLists", x => x.ListID);
                    table.ForeignKey(
                        name: "FK_utblMstLists_utblMstLists_ParentListID",
                        column: x => x.ParentListID,
                        principalSchema: "dbo",
                        principalTable: "utblMstLists",
                        principalColumn: "ListID",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "utblMstListItems",
                schema: "dbo",
                columns: table => new
                {
                    ItemID = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ListID = table.Column<int>(type: "int", nullable: false),
                    ParentItemID = table.Column<long>(type: "bigint", nullable: true),
                    Code = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    Name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    SortOrder = table.Column<int>(type: "int", nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false, defaultValue: true),
                    LastUpdatedBy = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false),
                    TransDate = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_utblMstListItems", x => x.ItemID);
                    table.ForeignKey(
                        name: "FK_utblMstListItems_utblMstListItems_ParentItemID",
                        column: x => x.ParentItemID,
                        principalSchema: "dbo",
                        principalTable: "utblMstListItems",
                        principalColumn: "ItemID",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_utblMstListItems_utblMstLists_ListID",
                        column: x => x.ListID,
                        principalSchema: "dbo",
                        principalTable: "utblMstLists",
                        principalColumn: "ListID",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_utblMstListItems_ListID_Code",
                schema: "dbo",
                table: "utblMstListItems",
                columns: new[] { "ListID", "Code" },
                unique: true,
                filter: "[Code] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_utblMstListItems_ListID_ParentItemID",
                schema: "dbo",
                table: "utblMstListItems",
                columns: new[] { "ListID", "ParentItemID" });

            migrationBuilder.CreateIndex(
                name: "IX_utblMstListItems_ParentItemID",
                schema: "dbo",
                table: "utblMstListItems",
                column: "ParentItemID");

            migrationBuilder.CreateIndex(
                name: "IX_utblMstLists_Code",
                schema: "dbo",
                table: "utblMstLists",
                column: "Code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_utblMstLists_ParentListID",
                schema: "dbo",
                table: "utblMstLists",
                column: "ParentListID");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "utblMstListItems",
                schema: "dbo");

            migrationBuilder.DropTable(
                name: "utblMstLists",
                schema: "dbo");
        }
    }
}
