using ATOGRegistration.DynamicDashboard.Contracts.ViewModels.Dashboard;

namespace ATOGRegistration.DynamicDashboard.Contracts.DTOs
{
    public class SaveLayoutDto
    {
        public long DashboardID { get; set; }
        public List<WidgetPlacementViewModel> Placements { get; set; } = [];
    }
}
