namespace ATOGRegistration.DynamicDashboard.Contracts.ViewModels.Dashboard
{
    public class DashboardWidgetViewModel
    {
        public long DashboardWidgetID { get; set; }
        public long WidgetID { get; set; }
        public string WidgetName { get; set; } = default!;
        public string WidgetType { get; set; } = default!;
        public string DataProviderKey { get; set; } = default!;
        public string? DefaultConfig { get; set; }
        public long? DashboardWidgetPlacementID { get; set; }
        public int GridX { get; set; }
        public int GridY { get; set; }
        public int GridWidth { get; set; }
        public int GridHeight { get; set; }
    }
}
