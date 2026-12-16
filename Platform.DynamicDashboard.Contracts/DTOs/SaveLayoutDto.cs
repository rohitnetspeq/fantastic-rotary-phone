using Platform.DynamicDashboard.Contracts.ViewModels.Dashboard;

namespace Platform.DynamicDashboard.Contracts.DTOs
{
    public class SaveLayoutDto
    {
        public long DashboardID { get; set; }
        public List<WidgetPlacementViewModel> Placements { get; set; } = [];
    }
}
