using Microsoft.AspNetCore.Mvc;
using ATOGRegistration.Application.DTOs;
using ATOGRegistration.Http.Abstractions;
using ATOGRegistration.Shared.Models;

namespace ATOGRegistration.Web.Areas.Admin.ViewComponents
{
    public class DashboardStatsViewComponent : ViewComponent
    {
        private readonly IHttpService _httpService;

        public DashboardStatsViewComponent(IHttpService httpServcice)
        {
            _httpService = httpServcice;
        }

        public async Task<IViewComponentResult> InvokeAsync()
        {
            var stats = await _httpService.GetAsync<ApiResponseDto<DashboardStatsDto>>("api/dashboarddata/getDashboardStats");
            if (stats is null || !stats.Success)
            {
                return View(new DashboardStatsDto());
            }

            return View(stats.Data);
        }
    }
}
