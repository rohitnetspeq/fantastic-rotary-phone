namespace ATOGRegistration.DynamicDashboard.Data.Entities
{
	internal class DatasetDefinition
	{
		public long DatasetDefinitionID { get; set; }
		public string DatasetKey { get; set; } = default!;
		public string Name { get; set; } = default!;
		public string? Description { get; set; }
		public string DomainRootKey { get; set; } = default!;

		public string FieldsConfiguration { get; set; } = "[]";
		public string? BaseFiltersConfiguration { get; set; }
		public string? JoinsConfiguration { get; set; }
		public string? ScopeConfiguration { get; set; }

		public bool IsActive { get; set; } = true;
		public DateTime TransDate { get; set; }
		public string? LastUpdatedBy { get; set; }

		public ICollection<ReportDefinition> Reports { get; set; } = new List<ReportDefinition>();
	}
}
