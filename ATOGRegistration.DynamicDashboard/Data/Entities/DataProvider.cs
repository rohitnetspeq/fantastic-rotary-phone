namespace ATOGRegistration.DynamicDashboard.Data.Entities
{
    internal class DataProvider
    {
        public long DataProviderID { get; set; }
        public string DataProviderKey { get; set; } = default!;
        public string Name { get; set; } = default!;
        public string? Description { get; set; }
        public string DataSource { get; set; } = default!;
        public bool IsActive { get; set; }
        public List<string> SupportedFilters { get; set; } = [];
        public DateTime TransDate { get; set; }
        public string? LastUpdatedBy { get; set; }

        // Navigation properties
        public ICollection<Widget> Widgets { get; set; } = new List<Widget>();
        //public ICollection<ReportDefinition> Reports { get; set; } = new List<ReportDefinition>();
    }
}
