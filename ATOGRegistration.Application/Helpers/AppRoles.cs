namespace ATOGRegistration.Application.Helpers
{
    /// <summary>Roles this application itself knows by name.</summary>
    public static class AppRoles
    {
        /// <summary>
        /// The built-in super administrator: passes every permission check. Sikkim GO's role(s) listed in the API's
        /// Sso:SuperAdminRoles (any names) are given this role at sign-in, so code and views check this one name.
        /// </summary>
        public const string SuperAdmin = "Super Admin";
    }
}
