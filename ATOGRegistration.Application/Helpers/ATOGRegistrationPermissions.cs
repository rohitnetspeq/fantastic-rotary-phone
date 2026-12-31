namespace ATOGRegistration.Application.Helpers
{
    /// <summary>
    /// Permission keys of the ATOGRegistration's configuration screens, shared by the API (PlatformPermissionKeys) and the Web
    /// pages. Granted in the permission matrix like any other key; the roles in Sso:SuperAdminRoles pass every key.
    /// </summary>
    public static class PlatformPermissions
    {
        /// <summary>Permissions, permission groups, role defaults and menus. Its holder can grant any key, themselves included.</summary>
        public const string Manage = "Permission.Manage";

        /// <summary>Admin → Branding (site names, footer, logo).</summary>
        public const string ManageBranding = "Branding.Manage";

        /// <summary>Form Builder: the form list (the page needs it; designing, publishing ... have their own keys).</summary>
        public const string FormBuilder = "FormBuilder.GetAll";

        /// <summary>
        /// Sees every application (lists, figures, officers' report forms), not only those of their work and jurisdiction.
        /// No endpoint of its own: checked by the application lists.
        /// </summary>
        public const string ViewAllApplications = "Applications.ViewAll";

        /// <summary>Changing master lists; also opens the master lists developer guide.</summary>
        public const string ManageMasterLists = "MasterLists.SaveList";

        /// <summary>
        /// Taking over an application filed by someone else with the applicant's one-time code (e.g. VLEs; Applications →
        /// Take over). Give it to the VLE role.
        /// </summary>
        public const string TakeOverApplications = "Applications.TakeOver";

        /// <summary>
        /// Uploading the signatures and rubber stamps of all approvers, printed on the certificates they finally approve.
        /// Its holder can change what any officer's certificates are signed with: give it to a particular administrator.
        /// </summary>
        public const string ManageApproverSignatures = "ApproverSignatures.Manage";
    }
}
