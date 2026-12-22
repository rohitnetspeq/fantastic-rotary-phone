using ATOGRegistration.DynamicDashboard.Contracts.DTOs.DynamicReport;

namespace ATOGRegistration.DynamicDashboard.Contracts.DTOs
{
    public class DataRequestContract<TFilter>
    {
        public FilterQuery Query { get; set; } = new();
        public TFilter? Filters { get; set; }
        public AggregationConfiguration? AggregationConfiguration { get; set; }
    }
}
