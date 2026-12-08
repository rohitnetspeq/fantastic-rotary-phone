namespace ATOGRegistration.DynamicDashboard.Contracts.DTOs
{
    public class DashboardWidgetConfigDto
    {
        public long DashboardWidgetID { get; set; }
        public string? OverrideConfig { get; set; } = null;
    }
}
