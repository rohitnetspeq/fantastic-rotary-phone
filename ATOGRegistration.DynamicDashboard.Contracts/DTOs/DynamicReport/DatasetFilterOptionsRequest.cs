namespace ATOGRegistration.DynamicDashboard.Contracts.DTOs.DynamicReport
{
    public sealed class DatasetFilterOptionsRequest
    {
        public string FieldKey { get; set; } = string.Empty;
        public Dictionary<string, object?>? ParentFilters { get; set; }
    }
}
