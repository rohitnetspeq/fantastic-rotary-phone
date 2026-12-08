namespace ATOGRegistration.DynamicDashboard.Contracts.ViewModels.Dashboard
{
    public class DashboardManageViewModel
    {
        public long DashboardID { get; set; }
        public string DashboardName { get; set; } = default!;
        public string DisplayName { get; set; } = default!;
        public string? Description { get; set; }
        public string? FilterConfig { get; set; }
        public List<DashboardWidgetViewModel> Widgets { get; set; } = [];
    }
}
