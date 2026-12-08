namespace ATOGRegistration.DynamicDashboard.Contracts.ViewModels.Dashboard
{
    public class WidgetPlacementViewModel
    {
        public long DashboardWidgetID { get; set; }
        public int GridX { get; set; }
        public int GridY { get; set; }
        public int GridWidth { get; set; }
        public int GridHeight { get; set; }
    }
}
