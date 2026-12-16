using System.ComponentModel.DataAnnotations;

namespace Platform.DynamicDashboard.Contracts.ViewModels.DataProvider
{
    public class DataProviderViewModel
    {
        public long? DataProviderID { get; set; }
        [Required]
        public string DataProviderKey { get; set; } = default!;
        [Required]
        public string Name { get; set; } = default!;
        [Required]
        public string DataSource { get; set; } = default!;
        public string? Description { get; set; }
        public List<string> SupportedFilters { get; set; } = [];
    }
}
