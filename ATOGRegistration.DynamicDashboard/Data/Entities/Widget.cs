namespace ATOGRegistration.DynamicDashboard.Data.Entities
{
    internal class Widget
    {
        public long WidgetID { get; set; }
        public string WidgetName { get; set; } = default!;
        public string? Description { get; set; }
        public long DataProviderID { get; set; }
        public string WidgetType { get; set; } = default!;
        public string? DefaultConfig { get; set; }
        public bool IsActive { get; set; }
        public DateTime TransData { get; set; }
        public string? LastUpdatedBy { get; set; }

        // Navigation properties
        public DataProvider DataProvider { get; set; } = default!;
        public ICollection<DashboardWidget> WidgetInstances { get; set; } = new List<DashboardWidget>();
    }
}
