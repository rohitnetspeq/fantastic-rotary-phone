using Microsoft.AspNetCore.Mvc;
using ATOGRegistration.DynamicDashboard.Contracts.ViewModels.Dashboard;
using ATOGRegistration.DynamicDashboard.UI.Services.Abstractions;
using System.Security.Claims;

namespace ATOGRegistration.DynamicDashboard.UI.ViewComponents
{
    public class DashboardListViewComponent : ViewComponent
    {
        private readonly IDashboardApiClient _client;

        public DashboardListViewComponent(IDashboardApiClient client)
        {
            _client = client;
        }

        public async Task<IViewComponentResult> InvokeAsync()
        {
            try
            {
                var claimsPrincipal = User as ClaimsPrincipal;
                var role = claimsPrincipal?.FindFirst("role")?.Value ?? claimsPrincipal?.FindFirst(ClaimTypes.Role)?.Value;

                var response = await _client.GetUserDashboardsAsync();
                var dashboards = response?.Data?.ToList() ?? new List<DashboardMetadata>();

                return View(dashboards);
            }
            catch (Exception ex)
            {
                return View(new List<DashboardMetadata>());
            }
        }
    }
}
