namespace ATOGRegistration.DynamicDashboard.Contracts.DTOs
{
    public class DataProviderDto
    {
        public string DataProviderKey { get; set; } = default!;
        public string Name { get; set; } = default!;
        public string DataSource { get; set; } = default!;
        public List<string> SupportedFilters { get; set; } = [];
    }
}
