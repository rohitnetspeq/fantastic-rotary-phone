namespace ATOGRegistration.DynamicDashboard.Contracts.DTOs
{
    public class DataResponseContract<T>
    {
        public T? ResultSet { get; set; }
        public Dictionary<string, object?> Aggregations { get; set; } = [];
    }
}
