namespace ATOGRegistration.DynamicDashboard.Data.Entities
{
    internal class DashboardWidget
    {
        public long DashboardWidgetID { get; set; }
        public long DashboardID { get; set; }
        public long WidgetID { get; set; }
        public string? OverrideConfig { get; set; }
        public DateTime TransDate { get; set; }
        public string? LastUpdatedBy { get; set; }

        // Navigation properties
        public Dashboard Dashboard { get; set; } = default!;
        public Widget Widget { get; set; } = default!;
        public ICollection<DashboardWidgetPlacement> Placements { get; set; } = new List<DashboardWidgetPlacement>();
    }
}
