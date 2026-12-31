using ATOGRegistration.Application.Helpers;

namespace ATOGRegistration.Infrastructure.Permissions
{
    /// <summary>
    /// Permission keys of the ATOGRegistration's configuration screens, which used to be Super Admin only. Any role or user can
    /// now be given them in the permission matrix (Super Admin still passes automatically):
    ///   Permission.Manage – permissions, permission groups, role defaults, menus, and the people/roles they are given to.
    ///                       Whoever holds it can grant any key, themselves included: give it as carefully as Super Admin.
    ///   Branding.Manage   – Admin → Branding (site names, footer, logo)
    ///   ApproverSignatures.Manage – the signatures and rubber stamps of all approvers
    ///   Applications.ViewAll – every application, not only those of the person's work and jurisdiction (no endpoint)
    /// These keys apply even to controllers listed in PermissionSettings:IgnoreControllers (Account, Permission), so the
    /// screens are never left open. A key changed in utblAppPermissions still takes precedence.
    /// </summary>
    public static class PlatformPermissionKeys
    {
        public const string ManagePermissions = PlatformPermissions.Manage;
        public const string ManageBranding = PlatformPermissions.ManageBranding;
        public const string ViewAllApplications = PlatformPermissions.ViewAllApplications;
        public const string TakeOverApplications = PlatformPermissions.TakeOverApplications;
        public const string ManageApproverSignatures = PlatformPermissions.ManageApproverSignatures;

        /// <summary>
        /// Keys code checks that no endpoint carries, with their name in the permission matrix: seeded as rows without a
        /// route (SeedPermissions), so they can be granted like any other key.
        /// </summary>
        public static readonly IReadOnlyDictionary<string, string> WithoutEndpoint = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            [ViewAllApplications] = "See all applications"
        };

        /// <summary>The names of these keys in the permission matrix (instead of their first endpoint's name).</summary>
        public static readonly IReadOnlyDictionary<string, string> DisplayNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            [ManagePermissions] = "Manage permissions",
            [ManageBranding] = "Manage branding",
            [ViewAllApplications] = "See all applications",
            [TakeOverApplications] = "Take over applications (applicant's OTP)",
            [ManageApproverSignatures] = "Upload approvers' signatures and stamps"
        };

        private static readonly Dictionary<string, string> ByAction = new(StringComparer.OrdinalIgnoreCase)
        {
            // The people and roles the permission screens list
            ["Account.Users"] = ManagePermissions,
            ["Account.UserByID"] = ManagePermissions,
            ["SiteBranding.Save"] = ManageBranding,
            ["ApplicationHandover.SendCode"] = TakeOverApplications,
            ["ApplicationHandover.Verify"] = TakeOverApplications,
            ["ApproverSignatures.List"] = ManageApproverSignatures,
            ["ApproverSignatures.Get"] = ManageApproverSignatures,
            ["ApproverSignatures.Save"] = ManageApproverSignatures,
            ["ApproverSignatures.Remove"] = ManageApproverSignatures
        };

        /// <summary>The key of a ATOGRegistration configuration endpoint, or null for any other.</summary>
        public static string? For(string controller, string action)
        {
            if (ByAction.TryGetValue($"{controller}.{action}", out var key))
                return key;

            return string.Equals(controller, "Permission", StringComparison.OrdinalIgnoreCase) ? ManagePermissions : null;
        }
    }
}
