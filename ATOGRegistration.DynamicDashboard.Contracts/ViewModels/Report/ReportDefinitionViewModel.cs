using ATOGRegistration.DynamicDashboard.Contracts.DTOs.DynamicReport;

namespace ATOGRegistration.DynamicDashboard.Contracts.ViewModels.Report
{
    public class ReportDefinitionViewModel
    {
        public long? ReportID { get; set; }
        public string ReportKey { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string? Description { get; set; }
        public long DatasetDefinitionID { get; set; }
        public string? DatasetName { get; set; }
        public string? DatasetKey { get; set; }
        public ReportTableConfiguration TableConfiguration { get; set; } = new();
        public AggregationConfiguration? AggregationConfiguration { get; set; }
        public ReportSummaryConfiguration? SummaryConfiguration { get; set; }
        public bool IsActive { get; set; } = true;
        public int DisplayOrder { get; set; }
        public List<ReportAccessViewModel> AccessRules { get; set; } = [];
    }

    public class ReportAccessViewModel
    {
        public string AccessType { get; set; } = string.Empty;
        public string SubjectID { get; set; } = string.Empty;
    }
}
