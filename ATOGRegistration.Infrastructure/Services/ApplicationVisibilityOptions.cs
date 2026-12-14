namespace ATOGRegistration.Infrastructure.Services
{
    /// <summary>
    /// Who sees which applications in the application list and dashboard (appsettings section "ApplicationVisibility").
    /// Users in none of the <see cref="AllApplicationsRoles"/> see their own applications and their workflow work: tasks
    /// they hold or held, and open steps for their roles that their jurisdiction (Workflows → Jurisdictions → Officers)
    /// and postings (→ Postings) allow. See dbo.udfApplicationsInUserJurisdiction in
    /// Data/Scripts/20261204_ApplicationVisibilityByWork.sql.
    /// </summary>
    public class ApplicationVisibilityOptions
    {
        public const string Section = "ApplicationVisibility";

        /// <summary>Roles that see every application, whatever their jurisdiction.</summary>
        public string[] AllApplicationsRoles { get; set; } = { "ATOGRegistration SuperAdmin", "ATOGRegistration Admin", "ATOGRegistration HQ Official" };

        /// <summary>
        /// Also the applications in the officer's jurisdiction whose workflow has had a step for one of their roles (also
        /// those a colleague took or finished). False: only work they hold, held or may take now.
        /// </summary>
        public bool AreaApplications { get; set; } = true;

        /// <summary>Also applications that follow no workflow, by their district / block / GPU (older records).</summary>
        public bool ApplicationsWithoutWorkflow { get; set; } = true;
    }
}
