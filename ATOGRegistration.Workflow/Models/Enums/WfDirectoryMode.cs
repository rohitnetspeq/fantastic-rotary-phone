namespace ATOGRegistration.Workflow.Models.Enums
{
    /// <summary>Where the workflow finds users and roles. Chosen once per host with an AddWorkflow*Directory call.</summary>
    public enum WfDirectoryMode : byte
    {
        /// <summary>The host registers its own IWorkflowDirectory (e.g. SDMIS with its own zone tables).</summary>
        Custom = 0,

        /// <summary>
        /// The workflow's own tables (utblWfUsers/Roles/UserRoles), for hosts signing in through single sign-on:
        /// filled from the sign-on server by sync and on sign-in, plus entries an administrator adds.
        /// </summary>
        Local = 1,

        /// <summary>The host's own ASP.NET Identity tables (AspNetUsers/Roles/UserRoles), read directly.</summary>
        Identity = 2
    }
}
