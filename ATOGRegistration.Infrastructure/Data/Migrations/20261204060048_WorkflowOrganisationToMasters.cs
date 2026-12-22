using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ATOGRegistration.Infrastructure.Data.Migrations
{
    /// <summary>
    /// Departments / sections and designations move to Admin → Masters → Master lists: the lists "department",
    /// "section" (under department) and "designation" are added, and what the workflow's Organisation screen kept
    /// (utblWfOrgUnits, utblWfDesignations) is copied into them once, with the same codes, so the workflow's sync links
    /// its units to the items and steps keep their ids. A third level (units under a section) goes to "sub-section".
    /// Also creates utblAppRoleDefaultGroups when missing (it was created by hand on some databases).
    /// </summary>
    public partial class WorkflowOrganisationToMasters : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                IF OBJECT_ID(N'dbo.utblAppRoleDefaultGroups', N'U') IS NULL
                BEGIN
                    CREATE TABLE [utblAppRoleDefaultGroups] (
                        [RoleDefaultID] int NOT NULL IDENTITY(1, 1),
                        [RoleName] nvarchar(100) NOT NULL,
                        [GroupID] int NOT NULL,
                        [CreatedAt] datetime2 NOT NULL,
                        [CreatedBy] nvarchar(200) NULL,
                        CONSTRAINT [PK_utblAppRoleDefaultGroups] PRIMARY KEY ([RoleDefaultID])
                    );
                END
                """);

            // The lists (kept if they exist already)
            migrationBuilder.Sql("""
                IF NOT EXISTS (SELECT 1 FROM utblMstLists WHERE Code = N'department')
                    INSERT INTO utblMstLists (Code, Name, ParentListID, ParentMaster, SortOrder, IsActive, LastUpdatedBy, TransDate)
                    VALUES (N'department', N'Department', NULL, NULL, 0, 1, N'Migration', GETDATE());
                IF NOT EXISTS (SELECT 1 FROM utblMstLists WHERE Code = N'section')
                    INSERT INTO utblMstLists (Code, Name, ParentListID, ParentMaster, SortOrder, IsActive, LastUpdatedBy, TransDate)
                    SELECT N'section', N'Section', ListID, NULL, 0, 1, N'Migration', GETDATE() FROM utblMstLists WHERE Code = N'department';
                IF NOT EXISTS (SELECT 1 FROM utblMstLists WHERE Code = N'designation')
                    INSERT INTO utblMstLists (Code, Name, ParentListID, ParentMaster, SortOrder, IsActive, LastUpdatedBy, TransDate)
                    VALUES (N'designation', N'Designation', NULL, NULL, 0, 1, N'Migration', GETDATE());
                """);

            // What the workflow kept: dynamic SQL, as a database without the workflow tables has nothing to copy
            migrationBuilder.Sql("""
                IF OBJECT_ID(N'dbo.utblWfOrgUnits', N'U') IS NOT NULL AND OBJECT_ID(N'dbo.utblWfDesignations', N'U') IS NOT NULL
                EXEC sp_executesql N'
                    DECLARE @department int = (SELECT ListID FROM utblMstLists WHERE Code = N''department'');
                    DECLARE @section int = (SELECT ListID FROM utblMstLists WHERE Code = N''section'');
                    DECLARE @designation int = (SELECT ListID FROM utblMstLists WHERE Code = N''designation'');

                    -- Top units: departments
                    INSERT INTO utblMstListItems (ListID, ParentItemID, ParentMasterItemID, Code, Name, AttributesJson, SortOrder, IsActive, LastUpdatedBy, TransDate)
                    SELECT @department, NULL, NULL, u.Code, u.Name, NULL, u.SortOrder, u.IsActive, N''Migration'', GETDATE()
                    FROM utblWfOrgUnits u
                    WHERE u.ParentId IS NULL
                      AND NOT EXISTS (SELECT 1 FROM utblMstListItems i WHERE i.ListID = @department AND i.Code = u.Code);

                    -- Units under a department: sections
                    INSERT INTO utblMstListItems (ListID, ParentItemID, ParentMasterItemID, Code, Name, AttributesJson, SortOrder, IsActive, LastUpdatedBy, TransDate)
                    SELECT @section, d.ItemID, NULL, u.Code, u.Name, NULL, u.SortOrder, u.IsActive, N''Migration'', GETDATE()
                    FROM utblWfOrgUnits u
                    JOIN utblWfOrgUnits p ON p.Id = u.ParentId AND p.ParentId IS NULL
                    JOIN utblMstListItems d ON d.ListID = @department AND d.Code = p.Code
                    WHERE NOT EXISTS (SELECT 1 FROM utblMstListItems i WHERE i.ListID = @section AND i.Code = u.Code);

                    -- Units under a section: a "sub-section" list, only when there are some
                    IF EXISTS (SELECT 1 FROM utblWfOrgUnits u JOIN utblWfOrgUnits p ON p.Id = u.ParentId JOIN utblWfOrgUnits g ON g.Id = p.ParentId AND g.ParentId IS NULL)
                    BEGIN
                        IF NOT EXISTS (SELECT 1 FROM utblMstLists WHERE Code = N''sub-section'')
                            INSERT INTO utblMstLists (Code, Name, ParentListID, ParentMaster, SortOrder, IsActive, LastUpdatedBy, TransDate)
                            VALUES (N''sub-section'', N''Sub-section'', @section, NULL, 0, 1, N''Migration'', GETDATE());
                        DECLARE @subSection int = (SELECT ListID FROM utblMstLists WHERE Code = N''sub-section'');
                        INSERT INTO utblMstListItems (ListID, ParentItemID, ParentMasterItemID, Code, Name, AttributesJson, SortOrder, IsActive, LastUpdatedBy, TransDate)
                        SELECT @subSection, s.ItemID, NULL, u.Code, u.Name, NULL, u.SortOrder, u.IsActive, N''Migration'', GETDATE()
                        FROM utblWfOrgUnits u
                        JOIN utblWfOrgUnits p ON p.Id = u.ParentId
                        JOIN utblWfOrgUnits g ON g.Id = p.ParentId AND g.ParentId IS NULL
                        JOIN utblMstListItems s ON s.ListID = @section AND s.Code = p.Code
                        WHERE NOT EXISTS (SELECT 1 FROM utblMstListItems i WHERE i.ListID = @subSection AND i.Code = u.Code);
                    END

                    -- Designations, with their seniority as the "level" attribute
                    INSERT INTO utblMstListItems (ListID, ParentItemID, ParentMasterItemID, Code, Name, AttributesJson, SortOrder, IsActive, LastUpdatedBy, TransDate)
                    SELECT @designation, NULL, NULL, d.Code, d.Name,
                           CASE WHEN d.Level IS NULL THEN NULL ELSE N''{"level": '' + CAST(d.Level AS nvarchar(10)) + N''}'' END,
                           d.SortOrder, d.IsActive, N''Migration'', GETDATE()
                    FROM utblWfDesignations d
                    WHERE NOT EXISTS (SELECT 1 FROM utblMstListItems i WHERE i.ListID = @designation AND i.Code = d.Code);
                ';
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // The copied items and lists stay: they may have been edited or used by forms since
        }
    }
}
