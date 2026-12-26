/*
    Site branding (Admin → Branding, Super Admin only). Run after the AddSiteBranding migration.

    1. Keeps what this environment showed so far (the names were written into the pages): only when no branding has
       been saved yet. Change the values below for another deployment, or leave them and set everything on the page.
    2. Adds the Branding menu item for the Super Admin. Safe to run more than once.
*/
SET NOCOUNT ON;
SET XACT_ABORT ON;

BEGIN TRANSACTION;

IF NOT EXISTS (SELECT 1 FROM utblGenSiteBrandings WHERE Id = 1)
    INSERT INTO utblGenSiteBrandings (Id, ShortName, Tagline, FullName, DepartmentName, LoginDescription, BrowserTitle, FooterText, LogoInitials, LastModifiedOn)
    VALUES (1,
        N'SDMIS',
        N'Disability MIS',
        N'State Disability Management Information System',
        N'Women, Child, Senior Citizen & Divyangjan Welfare Department',
        N'Block-wise data entry of Form A (Certified) and Form B (Suspected) disability cases, District-level verification and monitoring.',
        N'SDMIS - Disability MIS Dashboard',
        N'SDMIS - Social Welfare Department. All rights reserved.',
        N'SD',
        SYSUTCDATETIME());

IF NOT EXISTS (SELECT 1 FROM utblAppMenuItems WHERE Context = 'Admin' AND Url = '/Admin/Branding')
    INSERT INTO utblAppMenuItems (Context, ParentMenuItemID, Title, Icon, Area, Controller, Action, ComponentName, PermissionKey, FallbackRoles, SortOrder, IsActive, CreatedAt, Url)
    VALUES ('Admin', NULL, 'Branding', 'fa fa-palette', 'Admin', 'Branding', 'Index', NULL, NULL, 'Super Admin', 85, 1, GETDATE(), '/Admin/Branding');

COMMIT TRANSACTION;

SELECT ShortName, Tagline, DepartmentName FROM utblGenSiteBrandings;
SELECT MenuItemID, Title, Url, FallbackRoles FROM utblAppMenuItems WHERE Url = '/Admin/Branding';
