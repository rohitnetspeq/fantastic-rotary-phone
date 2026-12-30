using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ATOGRegistration.Infrastructure.Data.Migrations
{
    /// <summary>
    /// Processing offices ("To be issued from") and location codes move to Admin → Masters → Master lists: the lists
    /// "processing-office" (under District) and "processing-location" (under it) are added, and the workflow's earlier
    /// tables (utblWfLocationOffices, utblWfLocations) are copied into them once. The workflow's Office / Location
    /// jurisdiction values then point at the new items (ExternalId), and the answers applications hold for those levels
    /// (the form questions tagged with them) are rewritten to the new ids, so routing, mappings and transfers keep working.
    /// The Officials page is gone: its menu item is switched off (accounts and roles come from the sign-on server).
    /// Runs after the workflow's migration of the same name.
    /// </summary>
    public partial class ProcessingLocationsToMasterLists : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // The lists (kept if they exist already)
            migrationBuilder.Sql("""
                IF NOT EXISTS (SELECT 1 FROM utblMstLists WHERE Code = N'processing-office')
                    INSERT INTO utblMstLists (Code, Name, ParentListID, ParentMaster, SortOrder, IsActive, LastUpdatedBy, TransDate)
                    VALUES (N'processing-office', N'Office (to be issued from)', NULL, N'district', 0, 1, N'Migration', GETDATE());
                IF NOT EXISTS (SELECT 1 FROM utblMstLists WHERE Code = N'processing-location')
                    INSERT INTO utblMstLists (Code, Name, ParentListID, ParentMaster, SortOrder, IsActive, LastUpdatedBy, TransDate)
                    SELECT N'processing-location', N'Location code', ListID, NULL, 0, 1, N'Migration', GETDATE()
                    FROM utblMstLists WHERE Code = N'processing-office';
                """);

            // Offices and locations copied once, and every reference to their earlier ids moved to the new items
            migrationBuilder.Sql("""
                IF OBJECT_ID(N'dbo.utblWfLocationOffices', N'U') IS NOT NULL AND OBJECT_ID(N'dbo.utblWfJurisdictionValues', N'U') IS NOT NULL
                BEGIN
                    DECLARE @officeList int = (SELECT ListID FROM utblMstLists WHERE Code = N'processing-office');
                    DECLARE @locationList int = (SELECT ListID FROM utblMstLists WHERE Code = N'processing-location');
                    CREATE TABLE #offices (OldId int NOT NULL PRIMARY KEY, ItemID bigint NOT NULL);
                    CREATE TABLE #locations (OldId int NOT NULL PRIMARY KEY, ItemID bigint NOT NULL);

                    -- An office is matched by district and name, a location by its code (both unique before)
                    MERGE utblMstListItems AS t
                    USING (SELECT Id, DistrictID, Name, SortOrder, IsActive FROM utblWfLocationOffices) AS s
                        ON t.ListID = @officeList AND t.ParentMasterItemID = s.DistrictID AND t.Name = s.Name
                    WHEN MATCHED THEN UPDATE SET t.Name = s.Name
                    WHEN NOT MATCHED THEN
                        INSERT (ListID, ParentItemID, ParentMasterItemID, Code, Name, SortOrder, IsActive, LastUpdatedBy, TransDate)
                        VALUES (@officeList, NULL, s.DistrictID, NULL, s.Name, s.SortOrder, s.IsActive, N'Migration', GETDATE())
                    OUTPUT s.Id, inserted.ItemID INTO #offices (OldId, ItemID);

                    MERGE utblMstListItems AS t
                    USING (SELECT l.Id, o.ItemID AS OfficeItemID, l.Code, l.Name, l.SortOrder, l.IsActive
                           FROM utblWfLocations l JOIN #offices o ON o.OldId = l.OfficeId) AS s
                        ON t.ListID = @locationList AND t.Code = s.Code
                    WHEN MATCHED THEN UPDATE SET t.ParentItemID = s.OfficeItemID
                    WHEN NOT MATCHED THEN
                        INSERT (ListID, ParentItemID, ParentMasterItemID, Code, Name, SortOrder, IsActive, LastUpdatedBy, TransDate)
                        VALUES (@locationList, s.OfficeItemID, NULL, s.Code, s.Name, s.SortOrder, s.IsActive, N'Migration', GETDATE())
                    OUTPUT s.Id, inserted.ItemID INTO #locations (OldId, ItemID);

                    -- The workflow's values of the two levels: the master list item ids
                    UPDATE v SET ExternalId = CAST(m.ItemID AS nvarchar(50))
                    FROM utblWfJurisdictionValues v
                    JOIN utblWfJurisdictionLevels l ON l.Id = v.LevelId AND l.MasterCode = N'processing-office'
                    JOIN #offices m ON v.ExternalId = CAST(m.OldId AS nvarchar(50));
                    UPDATE v SET ExternalId = CAST(m.ItemID AS nvarchar(50))
                    FROM utblWfJurisdictionValues v
                    JOIN utblWfJurisdictionLevels l ON l.Id = v.LevelId AND l.MasterCode = N'processing-location'
                    JOIN #locations m ON v.ExternalId = CAST(m.OldId AS nvarchar(50));

                    -- The answers of the form questions tagged with these levels (submissions and drafts), keeping their
                    -- type (dropdowns give text, older forms numbers). The toolbox names the questions after the level
                    -- codes ("office", "location"), which is what the existing forms use.
                    DECLARE @levels TABLE (Kind nvarchar(20), LevelCode nvarchar(50), Question nvarchar(200));
                    INSERT @levels
                    SELECT CASE l.MasterCode WHEN N'processing-office' THEN N'office' ELSE N'location' END, l.Code, l.Code
                    FROM utblWfJurisdictionLevels l WHERE l.MasterCode IN (N'processing-office', N'processing-location');

                    DECLARE @forms TABLE (FormId nvarchar(450), LevelCode nvarchar(50));
                    INSERT @forms
                    SELECT DISTINCT CAST(v.FormDefinitionId AS nvarchar(450)), q.LevelCode
                    FROM utblFormBuilderFormVersions v CROSS JOIN @levels q
                    WHERE v.SchemaJson LIKE N'%"jurisdictionLevel"%"' + q.LevelCode + N'"%';

                    CREATE TABLE #ids (Kind nvarchar(20) NOT NULL, OldId int NOT NULL, ItemID bigint NOT NULL);
                    INSERT #ids SELECT N'office', OldId, ItemID FROM #offices UNION ALL SELECT N'location', OldId, ItemID FROM #locations;

                    -- Only the submissions and drafts of the forms asking the levels are read (answers can be large: files),
                    -- and each is rewritten once with both answers
                    CREATE TABLE #hits (Source nvarchar(20) NOT NULL, Id nvarchar(450) NOT NULL, Kind nvarchar(20) NOT NULL,
                        JsonType tinyint NOT NULL, ItemID bigint NOT NULL);
                    INSERT #hits (Source, Id, Kind, JsonType, ItemID)
                    SELECT N'submission', s.Id, q.Kind, a.[type], m.ItemID
                    FROM (SELECT Id, FormDefinitionId, DataJson FROM utblFormBuilderFormSubmissions
                          WHERE CAST(FormDefinitionId AS nvarchar(450)) IN (SELECT FormId FROM @forms)) s
                    CROSS APPLY OPENJSON(s.DataJson) a
                    JOIN @levels q ON q.Question = a.[key] COLLATE DATABASE_DEFAULT
                    JOIN @forms f ON f.LevelCode = q.LevelCode AND f.FormId = CAST(s.FormDefinitionId AS nvarchar(450))
                    JOIN #ids m ON m.Kind = q.Kind AND a.[value] COLLATE DATABASE_DEFAULT = CAST(m.OldId AS nvarchar(50))
                    WHERE a.[type] IN (1, 2);
                    INSERT #hits (Source, Id, Kind, JsonType, ItemID)
                    SELECT DISTINCT N'draft', CAST(s.Id AS nvarchar(450)), q.Kind, a.[type], m.ItemID
                    FROM utblFormAutosaves s
                    CROSS APPLY OPENJSON(s.DataJson) a
                    JOIN @levels q ON q.Question = a.[key] COLLATE DATABASE_DEFAULT
                    JOIN @forms f ON f.LevelCode = q.LevelCode AND s.Scope LIKE N'%' + f.FormId + N'%'
                    JOIN #ids m ON m.Kind = q.Kind AND a.[value] COLLATE DATABASE_DEFAULT = CAST(m.OldId AS nvarchar(50))
                    WHERE ISJSON(s.DataJson) = 1 AND a.[type] IN (1, 2);

                    DECLARE @officePath nvarchar(210) = (SELECT TOP 1 N'$."' + Question + N'"' FROM @levels WHERE Kind = N'office');
                    DECLARE @locationPath nvarchar(210) = (SELECT TOP 1 N'$."' + Question + N'"' FROM @levels WHERE Kind = N'location');
                    WITH rows AS (
                        SELECT Source, Id,
                            MAX(CASE WHEN Kind = N'office' THEN ItemID END) AS OfficeItem, MAX(CASE WHEN Kind = N'office' THEN JsonType END) AS OfficeType,
                            MAX(CASE WHEN Kind = N'location' THEN ItemID END) AS LocationItem, MAX(CASE WHEN Kind = N'location' THEN JsonType END) AS LocationType
                        FROM #hits GROUP BY Source, Id)
                    SELECT * INTO #rows FROM rows;

                    UPDATE s SET DataJson = x.Done
                    FROM utblFormBuilderFormSubmissions s
                    JOIN #rows r ON r.Source = N'submission' AND r.Id = s.Id
                    CROSS APPLY (SELECT CASE WHEN r.OfficeItem IS NULL THEN s.DataJson WHEN r.OfficeType = 2 THEN JSON_MODIFY(s.DataJson, @officePath, r.OfficeItem)
                                             ELSE JSON_MODIFY(s.DataJson, @officePath, CAST(r.OfficeItem AS nvarchar(50))) END AS Half) h
                    CROSS APPLY (SELECT CASE WHEN r.LocationItem IS NULL THEN h.Half WHEN r.LocationType = 2 THEN JSON_MODIFY(h.Half, @locationPath, r.LocationItem)
                                             ELSE JSON_MODIFY(h.Half, @locationPath, CAST(r.LocationItem AS nvarchar(50))) END AS Done) x;

                    UPDATE s SET DataJson = x.Done
                    FROM utblFormAutosaves s
                    JOIN #rows r ON r.Source = N'draft' AND r.Id = CAST(s.Id AS nvarchar(450))
                    CROSS APPLY (SELECT CASE WHEN r.OfficeItem IS NULL THEN s.DataJson WHEN r.OfficeType = 2 THEN JSON_MODIFY(s.DataJson, @officePath, r.OfficeItem)
                                             ELSE JSON_MODIFY(s.DataJson, @officePath, CAST(r.OfficeItem AS nvarchar(50))) END AS Half) h
                    CROSS APPLY (SELECT CASE WHEN r.LocationItem IS NULL THEN h.Half WHEN r.LocationType = 2 THEN JSON_MODIFY(h.Half, @locationPath, r.LocationItem)
                                             ELSE JSON_MODIFY(h.Half, @locationPath, CAST(r.LocationItem AS nvarchar(50))) END AS Done) x;
                END
                """);

            // Officials: accounts and roles come from the sign-on server (Workflows → Users & roles)
            migrationBuilder.Sql("""
                UPDATE utblAppMenuItems SET IsActive = 0, UpdatedAt = GETUTCDATE() WHERE Url = N'/Admin/Officials/Index';
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // The copied items and rewritten ids stay (the earlier tables still hold the earlier ids); the menu item returns
            migrationBuilder.Sql("""
                UPDATE utblAppMenuItems SET IsActive = 1, UpdatedAt = GETUTCDATE() WHERE Url = N'/Admin/Officials/Index';
                """);
        }
    }
}
