namespace ATOGRegistration.Infrastructure.Permissions
{
    /// <summary>
    /// Default permission keys for master-list endpoints added after the first permission seed, grouped with keys roles
    /// already hold so nobody needs a new grant:
    ///   MasterLists.SaveList – who may change lists also sets their managers
    ///   MasterLists.Items    – the Under pickers and CSV export read items like the items grid
    ///   MasterLists.Choices  – a long list's paged choices, like the choices forms already read
    ///   Master.Read          – Masters → My lists; the list's managers (roles or users) decide what each user keeps
    /// A key changed in utblAppPermissions still takes precedence.
    /// </summary>
    public static class MasterPermissionKeys
    {
        private static readonly Dictionary<string, string> ByAction = new(StringComparer.OrdinalIgnoreCase)
        {
            ["MasterLists.Managers"] = "MasterLists.SaveList",
            ["MasterLists.SaveManagers"] = "MasterLists.SaveList",
            ["MasterLists.LevelItems"] = "MasterLists.Items",
            ["MasterLists.ExportItems"] = "MasterLists.Items",
            ["MasterLists.ChoicePage"] = "MasterLists.Choices",
            ["MasterLists.ChoiceNames"] = "MasterLists.Choices"
        };

        /// <summary>The grouped key for a master-list endpoint, or null for any other.</summary>
        public static string? For(string controller, string action)
        {
            if (ByAction.TryGetValue($"{controller}.{action}", out var key))
                return key;

            return string.Equals(controller, "MyMasterLists", StringComparison.OrdinalIgnoreCase) ? "Master.Read" : null;
        }
    }
}
