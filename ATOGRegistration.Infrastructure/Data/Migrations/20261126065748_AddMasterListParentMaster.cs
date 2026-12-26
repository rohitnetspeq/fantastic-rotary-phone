using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ATOGRegistration.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddMasterListParentMaster : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ParentMaster",
                schema: "dbo",
                table: "utblMstLists",
                type: "nvarchar(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "ParentMasterItemID",
                schema: "dbo",
                table: "utblMstListItems",
                type: "bigint",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_utblMstListItems_ListID_ParentMasterItemID",
                schema: "dbo",
                table: "utblMstListItems",
                columns: new[] { "ListID", "ParentMasterItemID" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_utblMstListItems_ListID_ParentMasterItemID",
                schema: "dbo",
                table: "utblMstListItems");

            migrationBuilder.DropColumn(
                name: "ParentMaster",
                schema: "dbo",
                table: "utblMstLists");

            migrationBuilder.DropColumn(
                name: "ParentMasterItemID",
                schema: "dbo",
                table: "utblMstListItems");
        }
    }
}
