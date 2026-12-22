using System.Text.Json.Serialization;

namespace ATOGRegistration.DynamicDashboard.Contracts
{
    public class DataSourceDescriptor
    {
        public string DatasetKey { get; set; } = default!;
        public string DisplayName { get; set; } = default!;
        [JsonIgnore]
        public Type FactType { get; set; } = default!;
        public List<string> AvailableDimensions { get; set; } = new();
        public List<string> AvailableMetrics { get; set; } = new();
    }
}
