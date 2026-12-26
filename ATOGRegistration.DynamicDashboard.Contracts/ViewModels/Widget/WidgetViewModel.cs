using System.ComponentModel.DataAnnotations;

namespace ATOGRegistration.DynamicDashboard.Contracts.ViewModels.Widget
{
    public class WidgetViewModel
    {
        public long? WidgetID { get; set; }
        [Required]
        public string WidgetName { get; set; } = string.Empty;
        public string? Description { get; set; }
        [Required]
        public string WidgetType { get; set; } = string.Empty;
        [Required]
        public long DataProviderID { get; set; }
        public string DataProvider { get; set; } = string.Empty;
        public string? DataProviderUrl { get; set; } = string.Empty;
        public string? DefaultConfig { get; set; }
        public bool IsActive { get; set; } = true;
    }
}
