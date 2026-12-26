using System.ComponentModel.DataAnnotations;

namespace ATOGRegistration.DynamicDashboard.Contracts.ViewModels.Dashboard
{
    public class DashboardViewModel
    {
        public long? DashboardID { get; set; }
        [Required]
        public string DashboardName { get; set; } = default!;
        [Required]
        public string DisplayName { get; set; } = default!;
        public string Description { get; set; } = default!;
        public bool IsActive { get; set; }
        public List<string> Roles { get; set; } = [];
        public List<string> AvailableRoles { get; set; } = [];
    }
}
