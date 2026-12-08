using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ATOGRegistration.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class BuiltInMasterLists : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "BuiltIn",
                schema: "dbo",
                table: "utblMstLists",
                type: "nvarchar(50)",
                maxLength: 50,
                nullable: true);

            // The built-in masters as lists (their items stay in their own tables): code and place as FixedMasters
            migrationBuilder.Sql(@"
INSERT INTO dbo.utblMstLists (Code, Name, ParentListID, ParentMaster, BuiltIn, SortOrder, IsActive, ManagersByJurisdiction, LastUpdatedBy, TransDate)
SELECT v.Code, v.Name, NULL, v.ParentMaster, v.Code, v.SortOrder, 1, 0, N'system', GETDATE()
FROM (VALUES
    (N'district', N'District', NULL, 1),
    (N'block', N'Block', N'district', 2),
    (N'gpu', N'GPU', N'block', 3),
    (N'disability-type', N'Disability type', NULL, 4),
    (N'pension-scheme', N'Pension scheme', NULL, 5),
    (N'service-receiving', N'Service receiving', NULL, 6),
    (N'caregiver-type', N'Caregiver type', NULL, 7)) v(Code, Name, ParentMaster, SortOrder)
WHERE NOT EXISTS (SELECT 1 FROM dbo.utblMstLists l WHERE l.Code = v.Code);");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DELETE m FROM dbo.utblMstListManagers m JOIN dbo.utblMstLists l ON l.ListID = m.ListID WHERE l.BuiltIn IS NOT NULL; DELETE FROM dbo.utblMstLists WHERE BuiltIn IS NOT NULL;");

            migrationBuilder.DropColumn(
                name: "BuiltIn",
                schema: "dbo",
                table: "utblMstLists");
        }
    }
}
