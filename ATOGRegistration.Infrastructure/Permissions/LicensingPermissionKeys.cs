namespace ATOGRegistration.Infrastructure.Permissions
{
    /// <summary>
    /// Default permission keys for the licensing API:
    ///   Applications.Read – see an application's licence / certificate, your own licences and whether they can be renewed;
    ///                       renew your own (holder only)
    ///   Licensing.Manage  – licence rules per service, the licence register, revoking (ATOGRegistration SuperAdmin passes automatically)
    /// A key changed in utblAppPermissions still takes precedence.
    /// </summary>
    public static class LicensingPermissionKeys
    {
        public const string Read = "Applications.Read";
        public const string Manage = "Licensing.Manage";

        private static readonly Dictionary<string, string> ByAction = new(StringComparer.OrdinalIgnoreCase)
        {
            ["Licences.Mine"] = Read,
            ["Licences.ForSubject"] = Read,
            ["Licences.Renewal"] = Read,
            ["Licences.Renew"] = Read,
            ["Licences.Amend"] = Read,
            ["Licences.Extend"] = Read,
            // The holder, officers of the application and admins (checked by LicenceDocumentService)
            ["Licences.Document"] = Read,
            ["Licences.IssuedDocument"] = Read,
            ["Licences.SubjectDocuments"] = Read
        };

        /// <summary>The grouped key for a licensing endpoint, or null for any other controller.</summary>
        public static string? For(string controller, string action)
        {
            if (ByAction.TryGetValue($"{controller}.{action}", out var key))
                return key;
            return string.Equals(controller, "Licences", StringComparison.OrdinalIgnoreCase) ? Manage : null;
        }
    }
}
