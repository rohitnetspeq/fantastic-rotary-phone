namespace ATOGRegistration.DynamicDashboard.UI.Configurations
{
    public class DynamicDashboardUIOptions
    {
        public string Layout { get; set; } = "~/Views/Shared/_Layout.cshtml";
        public DashboardRoleOptions Roles { get; set; } = new();
        public DashboardUserOptions Users { get; set; } = new();
		public List<string> SuperAdminRoles { get; set; } = new();
	}

    public class DashboardRoleOptions
    {
        public string? ApiPath { get; set; }
        public List<string> Static { get; set; } = [];
    }

    public class DashboardUserOptions
    {
        public string? ApiPath { get; set; }
    }
}
