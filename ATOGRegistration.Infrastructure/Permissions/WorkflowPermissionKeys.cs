namespace ATOGRegistration.Infrastructure.Permissions
{
    /// <summary>
    /// Default permission keys for the workflow API, grouped under permissions SDMIS roles already have so the
    /// permission matrix stays small. Endpoint permission only opens the feature; the workflow itself decides which
    /// application a user may act on (their step, role and zone).
    ///
    ///   Applications.Read   – see workflow status, history and your buttons on an application
    ///   Applications.Write  – take workflow actions (approve, return, …), mark generation/payment done
    ///   Dashboard.User.Read – workflow figures on dashboards
    ///   Workflow.Manage     – design workflows, services, statuses, users and roles, organisation, migration, admin move
    ///                         (Super Admin passes automatically)
    ///
    /// A key changed in utblAppPermissions still takes precedence.
    /// </summary>
    public static class WorkflowPermissionKeys
    {
        public const string Read = "Applications.Read";
        public const string Act = "Applications.Write";
        public const string Reports = "Dashboard.User.Read";
        public const string Manage = "Workflow.Manage";

        private static readonly Dictionary<string, string> ByAction = new(StringComparer.OrdinalIgnoreCase)
        {
            ["WorkflowTasks.ForSubject"] = Read,
            ["WorkflowTasks.Candidates"] = Read,
            ["WorkflowTasks.NextOfficers"] = Read,
            ["WorkflowTasks.ExecuteAction"] = Act,
            ["WorkflowTasks.SubjectAction"] = Act,
            // Who may reject/cancel a finished application is decided by the End step's roles/permission
            ["WorkflowTasks.EndActions"] = Read,
            ["WorkflowTasks.Panel"] = Read,
            ["WorkflowTasks.FormFields"] = Read,
            ["WorkflowTasks.ExecuteEndAction"] = Act,
            ["WorkflowTasks.Recall"] = Act,
            // Who may reassign is decided by the step's "Reassign" setting
            ["WorkflowTasks.Reassign"] = Act,
            ["WorkflowTasks.ReassignCandidates"] = Read,
            // Who may take an application back is decided by the step's "Take back" setting
            ["WorkflowTasks.TakeBack"] = Act,
            // Bookings: the user's own, and an application's
            ["WorkflowTasks.Appointments"] = Read,
            ["WorkflowTasks.SubjectAppointments"] = Read,
            // Change jurisdiction (transfer): the dialog's choices and approvers, the transfers on an application and the
            // ones awaiting the user; who may approve is decided by the action's approval rule
            ["WorkflowTasks.JurisdictionChoices"] = Read,
            ["WorkflowTasks.TransferApprovers"] = Read,
            ["WorkflowTasks.Transfers"] = Read,
            ["WorkflowTasks.TransfersAwaiting"] = Read,
            ["WorkflowTasks.DecideTransfer"] = Act,

            // Choices of a form's jurisdiction questions: applicants fill them in
            ["WorkflowJurisdictionChoices.Levels"] = Read,
            ["WorkflowJurisdictionChoices.LevelChoices"] = Read,

            ["WorkflowInstances.GetBySubject"] = Read,
            ["WorkflowInstances.Timeline"] = Read,
            ["WorkflowInstances.Start"] = Act,
            ["WorkflowInstances.PaymentCompleted"] = Act,
            ["WorkflowInstances.SignalEvent"] = Act,
            ["WorkflowInstances.GenerationCompleted"] = Act,
            ["WorkflowInstances.Withdraw"] = Act,
            ["WorkflowInstances.AdminMove"] = Manage,

            // A saved report or application printed with its form's template: whoever may print it
            ["WorkflowReportForms.RenderPrint"] = Read,

            ["WorkflowReports.Kpis"] = Reports
        };

        private static readonly string[] ManageControllers =
        {
            "WorkflowDefinitions", "WorkflowServices", "WorkflowMigration", "WorkflowStatuses", "WorkflowDirectory", "WorkflowOrganisation", "WorkflowReportForms"
        };

        /// <summary>The grouped key for a workflow endpoint, or null for any other controller.</summary>
        public static string? For(string controller, string action)
        {
            if (ByAction.TryGetValue($"{controller}.{action}", out var key))
                return key;

            return ManageControllers.Contains(controller, StringComparer.OrdinalIgnoreCase) ? Manage : null;
        }
    }
}
