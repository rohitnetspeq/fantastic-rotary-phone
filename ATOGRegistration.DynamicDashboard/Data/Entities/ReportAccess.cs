namespace ATOGRegistration.DynamicDashboard.Data.Entities
{
    internal class ReportAccess
    {
        public long ReportAccessID { get; set; }

        public long ReportID { get; set; }

        // Role or User
        public string AccessType { get; set; } = default!;

        // Role identifier or User identifier
        public string SubjectID { get; set; } = default!;

        public DateTime TransDate { get; set; }
        public string? LastUpdatedBy { get; set; }

        public ReportDefinition Report { get; set; } = default!;
    }
}
