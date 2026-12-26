/*
    Saving a fee assessment (api/payments/assessment) joins the grouped payment permissions (PaymentPermissionKeys):

        Payments.Assess  ->  Applications.Write

    Saving an assessment changes the fee, so it needs the officers' write key (the one acting on a workflow step needs);
    the workflow then decides who may (the officer who can act at the step that assesses the fee). Officers who only
    see an assessment read it with the workflow panel (Applications.Read). Endpoint discovery registered the route
    under its own key, which no role held, so every officer but Super Admin was refused. Users and permission groups that held the old key get the grouped key first;
    the old key is then removed and hidden from the permission matrix. Safe to run more than once. Restart the API
    afterwards (the route policies are read at start-up).
*/
SET NOCOUNT ON;
SET XACT_ABORT ON;

BEGIN TRANSACTION;

DECLARE @Map TABLE (OldKey varchar(200) PRIMARY KEY, NewKey varchar(200) NOT NULL);
INSERT INTO @Map (OldKey, NewKey) VALUES
    ('Payments.Assess', 'Applications.Write');

-- Run earlier with Applications.Read: the route moves to the write key
UPDATE utblAppPermissions SET PermissionKey = 'Applications.Write'
WHERE RoutePath = '/api/payments/assessment' AND PermissionKey = 'Applications.Read';

-- 1. The route's policy
UPDATE p SET p.PermissionKey = m.NewKey
FROM utblAppPermissions p
JOIN @Map m ON m.OldKey = p.PermissionKey;

-- 2. Holders of the old key get the grouped key
INSERT INTO utblAppUserPermissions (UserId, PermissionKey, GrantedBy, GrantedAt)
SELECT DISTINCT u.UserId, m.NewKey, 'system: fee assessment permission grouped', GETDATE()
FROM utblAppUserPermissions u
JOIN @Map m ON m.OldKey = u.PermissionKey
WHERE NOT EXISTS (SELECT 1 FROM utblAppUserPermissions x WHERE x.UserId = u.UserId AND x.PermissionKey = m.NewKey);

INSERT INTO utblAppPermissionGroupDetails (GroupID, PermissionKey, CreatedAt)
SELECT DISTINCT g.GroupID, m.NewKey, SYSUTCDATETIME()
FROM utblAppPermissionGroupDetails g
JOIN @Map m ON m.OldKey = g.PermissionKey
WHERE NOT EXISTS (SELECT 1 FROM utblAppPermissionGroupDetails x WHERE x.GroupID = g.GroupID AND x.PermissionKey = m.NewKey);

-- 3. The old key goes
DELETE u FROM utblAppUserPermissions u JOIN @Map m ON m.OldKey = u.PermissionKey;
DELETE g FROM utblAppPermissionGroupDetails g JOIN @Map m ON m.OldKey = g.PermissionKey;
UPDATE c SET c.IsActive = 0, c.UpdatedAt = SYSUTCDATETIME()
FROM utblAppPermissionCatalogs c
JOIN @Map m ON m.OldKey = c.PermissionKey
WHERE c.IsActive = 1;

COMMIT TRANSACTION;

SELECT PermissionKey, RoutePath FROM utblAppPermissions WHERE RoutePath = '/api/payments/assessment';
