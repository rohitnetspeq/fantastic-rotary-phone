using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ATOGRegistration.Domain.Entities.Permission;

namespace ATOGRegistration.Infrastructure.Data
{
    /// <summary>
    /// Inserts the default menus ONLY when the table is empty (first run), so anything an admin
    /// later edits or deletes is never put back. After that, the menu is managed from the UI.
    /// </summary>
    public static class SeedMenuItems
    {
        public static async Task InitializeAsync(IServiceProvider serviceProvider)
        {
            using var scope = serviceProvider.CreateScope();

            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

            if (await db.utblAppMenuItems.AnyAsync())
            {
                return;
            }

            var items = new List<utblAppMenuItem>
            {
                // ---------------- Admin portal ----------------
                Component("Admin", 10, "My Dashboards", "fa fa-gauge", "DashboardList"),

                Link("Admin", 20, "Application List", "fa fa-clipboard-list", "/Applications/Index", "Applications.Read"),
                Link("Admin", 40, "Configuration", "fa fa-cog", "/Admin/Masters/Index", "Master.Read"),
                // Shown only to users who keep a master list (its managers)
                Component("Admin", 45, "My Lists", "fa fa-list-check", "MyListsMenu"),
                Link("Admin", 50, "Dashboards", "fa fa-gauge-high", "/Dashboard/DashboardAdmin/Index", "DashboardAdmin.Manage"),
                Link("Admin", 60, "Widgets", "fa fa-shapes", "/Dashboard/WidgetAdmin/Index", "WidgetAdmin.GetAll"),
                Link("Admin", 70, "Data Providers", "fa fa-network-wired", "/Dashboard/DataProviders/Index", "DataProvider.GetDataProviderList"),
                Link("Admin", 80, "Permissions", "fa fa-lock", "/Permission/Index", "Permission.Manage"),
                Link("Admin", 90, "Form Builder", "fa fa-clipboard-list", "/Formbuilder/Index", "FormBuilder.GetAll"),
                Link("Admin", 100, "Workflows", "fa fa-diagram-project", "/Admin/Workflows/Index", "Workflow.Manage"),
                Link("Admin", 110, "Payments", "fa fa-credit-card", "/Admin/PaymentSettings/Index", "Payment.Manage"),
                Link("Admin", 115, "Licences", "fa fa-certificate", "Admin/Licences/Index", "Licensing.Manage"),
                Link("Admin", 118, "Approver Signatures", "fa fa-signature", "/Admin/ApproverSignatures/Index", "ApproverSignatures.Manage"),
                Link("Admin", 120, "Forms Fill Out", "fa fa-clipboard-list", "/Forms/Index", "FormBuilder.GetActive"),


                // ---------------- Other portals: start with the basics, add more from the UI ----------------
                Component("HQ", 10, "My Dashboards", "fa fa-gauge", "DashboardList"),
                Link("HQ", 20, "Application List", "fa fa-clipboard-list", "/Applications/Index", "Applications.Read"),
                Component("HQ", 30, "My Lists", "fa fa-list-check", "MyListsMenu"),

                Component("District", 10, "My Dashboards", "fa fa-gauge", "DashboardList"),
                Link("District", 20, "Application List", "fa fa-clipboard-list", "/Applications/Index", "Applications.Read"),
                Component("District", 30, "My Lists", "fa fa-list-check", "MyListsMenu"),

                Component("College", 10, "My Dashboards", "fa fa-gauge", "DashboardList"),
                Link("College", 20, "Application List", "fa fa-clipboard-list", "/Applications/Index", "Applications.Read"),
                Component("College", 30, "My Lists", "fa fa-list-check", "MyListsMenu")
            };

            db.utblAppMenuItems.AddRange(items);
            await db.SaveChangesAsync();
        }

        private static utblAppMenuItem Link(
            string context, int sort, string title, string icon,

            string url, string? permissionKey, string? roles = null) => new()

            {
                Context = context,
                SortOrder = sort,
                Title = title,
                Icon = icon,

                Url = url,

                PermissionKey = permissionKey,
                FallbackRoles = roles,
                IsActive = true,
                CreatedAt = DateTime.UtcNow
            };

        private static utblAppMenuItem Component(
            string context, int sort, string title, string icon, string componentName) => new()
            {
                Context = context,
                SortOrder = sort,
                Title = title,
                Icon = icon,
                ComponentName = componentName,
                IsActive = true,
                CreatedAt = DateTime.UtcNow
            };
    }
}