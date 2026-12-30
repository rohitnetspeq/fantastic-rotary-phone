/*
    Take over application (Handover/Index): a VLE continues an application another person filed, with the applicant's
    one-time code. Shown in the Admin portal to holders of Applications.TakeOver: grant that key to the VLE role in the
    permission matrix. The table comes with Data/Scripts/20261217_ApplicationHandovers.sql; the feature is turned on
    with ApplicationHandover:Enabled in the API's appsettings.

    Safe to re-run. Run on each environment.
*/
SET NOCOUNT ON;
SET QUOTED_IDENTIFIER ON;

INSERT INTO utblAppMenuItems (Context, Title, Icon, Controller, Action, PermissionKey, SortOrder, IsActive, CreatedAt)
SELECT N'Admin', N'Take over application', N'fa fa-people-arrows', N'Handover', N'Index', N'Applications.TakeOver', 24, 1, SYSUTCDATETIME()
WHERE NOT EXISTS (SELECT 1 FROM utblAppMenuItems WHERE Controller = N'Handover' AND Action = N'Index');

SELECT Context, Title, Controller, Action, PermissionKey FROM utblAppMenuItems WHERE Controller = N'Handover';
