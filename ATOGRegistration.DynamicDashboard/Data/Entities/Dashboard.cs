namespace ATOGRegistration.DynamicDashboard.Data.Entities
{
    internal class Dashboard
    {
        public long DashboardID { get; set; }
        public string DashboardName { get; set; } = default!;
        public string DisplayName { get; set; } = default!;
        public string? Description { get; set; }
        public string? FilterConfig { get; set; }
        public bool IsActive { get; set; }
        public DateTime TransDate { get; set; }
        public string? LastUpdatedBy { get; set; }

        // Navigation properties
        public ICollection<DashboardRole> Roles { get; set; } = new List<DashboardRole>();
        public ICollection<DashboardWidget> Widgets { get; set; } = new List<DashboardWidget>();
    }
}
