using ATOGRegistration.DynamicDashboard.Contracts.DTOs.DynamicReport;

namespace ATOGRegistration.DynamicDashboard.Contracts.ViewModels.Report
{
    public class ReportViewModel
    {
        public long ReportID { get; set; }
        public string ReportKey { get; set; } = default!;
        public string Name { get; set; } = default!;
        public string? Description { get; set; }
        public string DataProviderKey { get; set; } = default!;
        public string DataProviderUrl { get; set; } = default!;
        public ReportTableConfiguration TableConfiguration { get; set; } = new();
        public AggregationConfiguration? AggregationConfiguration { get; set; }
        public ReportSummaryConfiguration? SummaryConfiguration { get; set; }
    }
}
