namespace ATOGRegistration.DynamicDashboard.Data.Entities
{
    internal class ReportDefinition
    {
        public long ReportID { get; set; }
        public string ReportKey { get; set; } = default!;
        public string Name { get; set; } = default!;
        public string? Description { get; set; }

        public long DatasetDefinitionID { get; set; }
        public DatasetDefinition DatasetDefinition { get; set; } = default!;

        public string TableConfiguration { get; set; } = "{}";
        public string? AggregationConfiguration { get; set; }
        public string? SummaryConfiguration { get; set; }

        public bool IsActive { get; set; } = true;
        public int DisplayOrder { get; set; }

        public DateTime TransDate { get; set; }
        public string? LastUpdatedBy { get; set; }

        public ICollection<ReportAccess> AccessRules { get; set; } = new List<ReportAccess>();
    }
}
