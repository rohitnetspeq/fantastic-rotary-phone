/*
    Workflow endpoints use the permissions SDMIS roles already have (see Infrastructure/Permissions/WorkflowPermissionKeys.cs):
        Applications.Read   – workflow status, history, the user's buttons
        Applications.Write  – workflow actions, generation/payment completed
        Dashboard.User.Read – workflow figures
        Workflow.Manage     – designer, services, migration, admin move

    New databases get these keys automatically when the API seeds permissions. This script is only for databases
    that were seeded by an earlier build with one key per workflow endpoint. Rerunnable; only rows that still carry
    the old auto-generated keys are changed, so keys an admin edited are left alone.
*/
SET NOCOUNT ON;

-- Endpoints that no longer exist (task inbox, single task, claim/release)
DELETE FROM utblAppPermissions
WHERE PermissionKey IN ('WorkflowTasks.Inbox', 'WorkflowTasks.GetTask', 'WorkflowTasks.Claim', 'WorkflowTasks.Release');

UPDATE utblAppPermissions SET PermissionKey = 'Applications.Read'
WHERE PermissionKey IN ('WorkflowTasks.ForSubject', 'WorkflowTasks.Candidates', 'WorkflowInstances.GetBySubject', 'WorkflowInstances.Timeline');

UPDATE utblAppPermissions SET PermissionKey = 'Applications.Write'
WHERE PermissionKey IN ('WorkflowTasks.ExecuteAction', 'WorkflowInstances.Start', 'WorkflowInstances.PaymentCompleted',
                        'WorkflowInstances.GenerationCompleted', 'WorkflowInstances.Withdraw');

UPDATE utblAppPermissions SET PermissionKey = 'Dashboard.User.Read'
WHERE PermissionKey = 'WorkflowReports.Kpis';

UPDATE utblAppPermissions SET PermissionKey = 'Workflow.Manage'
WHERE PermissionKey = 'WorkflowInstances.AdminMove'
   OR PermissionKey LIKE 'WorkflowDefinitions.%'
   OR PermissionKey LIKE 'WorkflowServices.%'
   OR PermissionKey LIKE 'WorkflowMigration.%';

SELECT PermissionKey, COUNT(*) AS Endpoints
FROM utblAppPermissions
WHERE Category LIKE 'Workflow%'
GROUP BY PermissionKey
ORDER BY PermissionKey;
