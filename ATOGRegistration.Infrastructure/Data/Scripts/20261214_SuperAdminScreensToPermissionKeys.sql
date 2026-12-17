/*
    Everything is permission-key based; only the roles in Sso:SuperAdminRoles pass every key. The screens that were
    Super Admin only (role checks) get keys any role or user can be given (PlatformPermissionKeys):

        Permissions, groups, role defaults, menus  ->  Permission.Manage   (the API seeds its routes at start-up)
        Admin → Branding (api/sitebranding save)    ->  Branding.Manage     (SiteBranding.Save moves here)
        Every application, not only one's work      ->  Applications.ViewAll (was ApplicationVisibility:AllApplicationsRoles)

    1. Menu items shown by the role "Super Admin" are shown by the key their page needs instead.
    2. The branding route moves to Branding.Manage (holders of SiteBranding.Save keep access).
    3. Applications.ViewAll: its row (no route) and catalog entry, and a permission group "All applications" given as
       a role default to the roles @AllApplicationsRoles lists (the old ApplicationVisibility:AllApplicationsRoles,
       without Super Admin). Set it to this environment's old value before running.

    Safe to run more than once. Restart the API afterwards (the route policies are read at start-up).
*/
SET NOCOUNT ON;
SET XACT_ABORT ON;

DECLARE @AllApplicationsRoles NVARCHAR(MAX) = N'Platform Admin,Platform HQ Official';

BEGIN TRANSACTION;

-- 1. Menu items: the key of their page instead of the Super Admin role
DECLARE @Menu TABLE (Url NVARCHAR(400) PRIMARY KEY, PermissionKey VARCHAR(200) NOT NULL);
INSERT INTO @Menu (Url, PermissionKey) VALUES
    ('/Permission/Index',  'Permission.Manage'),
    ('/Admin/Branding',    'Branding.Manage'),
    ('/DashboardAdmin',    'DashboardAdmin.Manage'),
    ('/WidgetAdmin',       'WidgetAdmin.GetAll'),
    ('/DataProviders',     'DataProvider.GetDataProviderList'),
    ('/ReportAdmin',       'ReportAdmin.GetAll'),
    ('/DatasetAdmin',      'Dataset.GetAll');

UPDATE i SET i.PermissionKey = m.PermissionKey, i.FallbackRoles = NULL
FROM utblAppMenuItems i
JOIN @Menu m ON m.Url = i.Url
WHERE i.FallbackRoles = 'Super Admin';

-- A group heading (no page of its own) is shown when one of its items is
UPDATE utblAppMenuItems SET FallbackRoles = NULL
WHERE FallbackRoles = 'Super Admin' AND Url IS NULL AND ComponentName IS NULL
  AND EXISTS (SELECT 1 FROM utblAppMenuItems c WHERE c.ParentMenuItemID = utblAppMenuItems.MenuItemID);

-- 2. Branding
DECLARE @Map TABLE (OldKey VARCHAR(200) PRIMARY KEY, NewKey VARCHAR(200) NOT NULL);
INSERT INTO @Map (OldKey, NewKey) VALUES ('SiteBranding.Save', 'Branding.Manage');

UPDATE p SET p.PermissionKey = m.NewKey
FROM utblAppPermissions p
JOIN @Map m ON m.OldKey = p.PermissionKey;

INSERT INTO utblAppUserPermissions (UserId, PermissionKey, GrantedBy, GrantedAt)
SELECT DISTINCT u.UserId, m.NewKey, 'system: Super Admin screens to permission keys', GETDATE()
FROM utblAppUserPermissions u
JOIN @Map m ON m.OldKey = u.PermissionKey
WHERE NOT EXISTS (SELECT 1 FROM utblAppUserPermissions x WHERE x.UserId = u.UserId AND x.PermissionKey = m.NewKey);

INSERT INTO utblAppPermissionGroupDetails (GroupID, PermissionKey, CreatedAt)
SELECT DISTINCT g.GroupID, m.NewKey, SYSUTCDATETIME()
FROM utblAppPermissionGroupDetails g
JOIN @Map m ON m.OldKey = g.PermissionKey
WHERE NOT EXISTS (SELECT 1 FROM utblAppPermissionGroupDetails x WHERE x.GroupID = g.GroupID AND x.PermissionKey = m.NewKey);

DELETE u FROM utblAppUserPermissions u JOIN @Map m ON m.OldKey = u.PermissionKey;
DELETE g FROM utblAppPermissionGroupDetails g JOIN @Map m ON m.OldKey = g.PermissionKey;
UPDATE c SET c.IsActive = 0, c.UpdatedAt = SYSUTCDATETIME()
FROM utblAppPermissionCatalogs c
JOIN @Map m ON m.OldKey = c.PermissionKey
WHERE c.IsActive = 1;

IF NOT EXISTS (SELECT 1 FROM utblAppPermissionCatalogs WHERE PermissionKey = 'Branding.Manage')
    INSERT INTO utblAppPermissionCatalogs (PermissionKey, ModuleName, DisplayName, BusinessDescription, SortOrder, IsActive, IsDisplayNameCustomized, CreatedAt)
    VALUES ('Branding.Manage', 'Branding', 'Manage branding', 'Admin → Branding: site names, footer and logo', 0, 1, 0, SYSUTCDATETIME());

-- 3. Applications.ViewAll
IF NOT EXISTS (SELECT 1 FROM utblAppPermissions WHERE PermissionKey = 'Applications.ViewAll' AND RoutePath IS NULL)
    INSERT INTO utblAppPermissions (PermissionKey, Description, Category, RoutePath)
    VALUES ('Applications.ViewAll', 'See all applications (no endpoint: checked in code)', 'Applications', NULL);

IF NOT EXISTS (SELECT 1 FROM utblAppPermissionCatalogs WHERE PermissionKey = 'Applications.ViewAll')
    INSERT INTO utblAppPermissionCatalogs (PermissionKey, ModuleName, DisplayName, BusinessDescription, SortOrder, IsActive, IsDisplayNameCustomized, CreatedAt)
    VALUES ('Applications.ViewAll', 'Applications', 'See all applications', 'Every application, not only those of the person''s work and jurisdiction', 0, 1, 0, SYSUTCDATETIME());

DECLARE @GroupID INT = (SELECT TOP 1 GroupID FROM utblAppPermissionGroups WHERE GroupName = 'All applications');
IF @GroupID IS NULL
BEGIN
    INSERT INTO utblAppPermissionGroups (GroupName, Description, IsActive, CreatedBy, CreatedAt)
    VALUES ('All applications', 'Sees every application (was ApplicationVisibility:AllApplicationsRoles)', 1, 'system', SYSUTCDATETIME());
    SET @GroupID = SCOPE_IDENTITY();
END;

IF NOT EXISTS (SELECT 1 FROM utblAppPermissionGroupDetails WHERE GroupID = @GroupID AND PermissionKey = 'Applications.ViewAll')
    INSERT INTO utblAppPermissionGroupDetails (GroupID, PermissionKey, CreatedAt) VALUES (@GroupID, 'Applications.ViewAll', SYSUTCDATETIME());

INSERT INTO utblAppRoleDefaultGroups (RoleName, GroupID, CreatedAt, CreatedBy)
SELECT r.RoleName, @GroupID, SYSUTCDATETIME(), 'system'
FROM (SELECT DISTINCT LTRIM(RTRIM(value)) AS RoleName FROM STRING_SPLIT(@AllApplicationsRoles, N',') WHERE LTRIM(RTRIM(value)) <> '') r
WHERE NOT EXISTS (SELECT 1 FROM utblAppRoleDefaultGroups x WHERE x.RoleName = r.RoleName AND x.GroupID = @GroupID);

COMMIT TRANSACTION;

SELECT MenuItemID, Title, Url, PermissionKey, FallbackRoles FROM utblAppMenuItems WHERE FallbackRoles IS NOT NULL OR Url IN (SELECT Url FROM @Menu);
SELECT PermissionKey, RoutePath FROM utblAppPermissions WHERE PermissionKey IN ('Branding.Manage', 'Applications.ViewAll');
SELECT RoleName, GroupID FROM utblAppRoleDefaultGroups WHERE GroupID = @GroupID;
