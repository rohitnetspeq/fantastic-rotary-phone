namespace ATOGRegistration.Application.DTOs.DynamicDashboard
{
    public class TableAction
    {
        public string? ActionName { get; set; }
        public string? ActionUrl { get; set; }
        public string Type { get; set; } = "GET";
    }
}
