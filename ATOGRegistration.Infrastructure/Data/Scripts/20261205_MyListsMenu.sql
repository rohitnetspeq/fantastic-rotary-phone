/*
    Masters → My lists: adds the sidebar component "MyListsMenu" to every portal (menu context) that does not have it.
    The component shows the "My Lists" link only to users who keep a master list (Admin → Masters → Master lists →
    managers), so it needs no permission key.

    The table utblMstListManagers and utblMstLists.ManagersByJurisdiction come with the EF migration
    20261205062046_MasterListManagers (dotnet ef database update).

    Safe to re-run. Run on each environment.
*/
SET NOCOUNT ON;
SET QUOTED_IDENTIFIER ON;

INSERT INTO utblAppMenuItems (Context, Title, Icon, ComponentName, SortOrder, IsActive, CreatedAt)
SELECT c.Context, N'My Lists', N'fa fa-list-check', N'MyListsMenu',
       CASE WHEN c.Context = N'Admin' THEN 45 ELSE 30 END, 1, SYSUTCDATETIME()
FROM (SELECT DISTINCT Context FROM utblAppMenuItems) c
WHERE NOT EXISTS (SELECT 1 FROM utblAppMenuItems m WHERE m.Context = c.Context AND m.ComponentName = N'MyListsMenu');

SELECT Context, Title, ComponentName, SortOrder FROM utblAppMenuItems WHERE ComponentName = N'MyListsMenu';
