/*
    The change-jurisdiction (transfer) endpoints join the grouped workflow permissions (WorkflowPermissionKeys):

        WorkflowTasks.JurisdictionChoices, TransferApprovers, Transfers, TransfersAwaiting  ->  Applications.Read
        WorkflowTasks.DecideTransfer                                                        ->  Applications.Write

    Endpoint discovery only uses these defaults for new routes, so the existing route rows are moved here. Users and
    permission groups that held an old key get the grouped key first (nobody loses access); the old keys are then
    removed and hidden from the permission matrix. Safe to run more than once. Restart the API afterwards (the route
    policies are read at start-up).
*/
SET NOCOUNT ON;
SET XACT_ABORT ON;

BEGIN TRANSACTION;

DECLARE @Map TABLE (OldKey varchar(200) PRIMARY KEY, NewKey varchar(200) NOT NULL);
INSERT INTO @Map (OldKey, NewKey) VALUES
    ('WorkflowTasks.JurisdictionChoices', 'Applications.Read'),
    ('WorkflowTasks.TransferApprovers',   'Applications.Read'),
    ('WorkflowTasks.Transfers',           'Applications.Read'),
    ('WorkflowTasks.TransfersAwaiting',   'Applications.Read'),
    ('WorkflowTasks.DecideTransfer',      'Applications.Write');

-- 1. The routes' policies
UPDATE p SET p.PermissionKey = m.NewKey
FROM utblAppPermissions p
JOIN @Map m ON m.OldKey = p.PermissionKey;

-- 2. Holders of an old key get the grouped key
INSERT INTO utblAppUserPermissions (UserId, PermissionKey, GrantedBy, GrantedAt)
SELECT DISTINCT u.UserId, m.NewKey, 'system: transfer permissions grouped', GETDATE()
FROM utblAppUserPermissions u
JOIN @Map m ON m.OldKey = u.PermissionKey
WHERE NOT EXISTS (SELECT 1 FROM utblAppUserPermissions x WHERE x.UserId = u.UserId AND x.PermissionKey = m.NewKey);

INSERT INTO utblAppPermissionGroupDetails (GroupID, PermissionKey, CreatedAt)
SELECT DISTINCT g.GroupID, m.NewKey, SYSUTCDATETIME()
FROM utblAppPermissionGroupDetails g
JOIN @Map m ON m.OldKey = g.PermissionKey
WHERE NOT EXISTS (SELECT 1 FROM utblAppPermissionGroupDetails x WHERE x.GroupID = g.GroupID AND x.PermissionKey = m.NewKey);

-- 3. The old keys go
DELETE u FROM utblAppUserPermissions u JOIN @Map m ON m.OldKey = u.PermissionKey;
DELETE g FROM utblAppPermissionGroupDetails g JOIN @Map m ON m.OldKey = g.PermissionKey;
UPDATE c SET c.IsActive = 0, c.UpdatedAt = SYSUTCDATETIME()
FROM utblAppPermissionCatalogs c
JOIN @Map m ON m.OldKey = c.PermissionKey
WHERE c.IsActive = 1;

COMMIT TRANSACTION;

SELECT PermissionKey, RoutePath FROM utblAppPermissions
WHERE RoutePath LIKE '/api/workflow/tasks/%transfer%' OR RoutePath LIKE '/api/workflow/tasks/jurisdiction-choices/%'
ORDER BY RoutePath;
