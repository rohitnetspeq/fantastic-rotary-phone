using ATOGRegistration.DynamicDashboard.Data.Enums;

namespace ATOGRegistration.DynamicDashboard.Data.Entities
{
    internal class DashboardWidgetPlacement
    {
        public long DashboardWidgetPlacementID { get; set; }
        public long DashboardWidgetID { get; set; }
        public WidgetPlacementScope ScopeType { get; set; }
        public string? UserID { get; set; }
        public int GridX { get; set; }
        public int GridY { get; set; }
        public int GridWidth { get; set; }
        public int GridHeight { get; set; }
        public DateTime TransDate { get; set; }
        public string? LastUpdatedBy { get; set; }

        // Navigation property
        public DashboardWidget WidgetInstances { get; set; } = default!;
    }
}
