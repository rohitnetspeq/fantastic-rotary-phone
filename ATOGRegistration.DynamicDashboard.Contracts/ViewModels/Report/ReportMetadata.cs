namespace ATOGRegistration.DynamicDashboard.Contracts.ViewModels.Report
{
    public class ReportMetadata
    {
        public long ReportID { get; set; }
        public string ReportKey { get; set; } = default!;
        public string Name { get; set; } = default!;
        public string? Description { get; set; }
        public int DisplayOrder { get; set; }
    }
}
