using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using ATOGRegistration.DynamicDashboard.Contracts;
using ATOGRegistration.DynamicDashboard.Contracts.Response;
using ATOGRegistration.DynamicDashboard.Contracts.ViewModels.Widget;
using ATOGRegistration.DynamicDashboard.UI.Services.Abstractions;

namespace ATOGRegistration.DynamicDashboard.UI.Controllers
{
    public class WidgetAdminController : DashboardBaseController
    {
        private readonly IWidgetApiClient _widgetApiClient;
        private readonly ILogger<WidgetAdminController> _logger;

        public WidgetAdminController(
            IWidgetApiClient widgetApiClient,
            ILogger<WidgetAdminController> logger)
        {
            _widgetApiClient = widgetApiClient;
            _logger = logger;
        }

        public async Task<IActionResult> Index([FromQuery] FilterQuery query, CancellationToken cancellationToken)
        {
            var response = await _widgetApiClient.GetWidgetsAsync(query, cancellationToken);

            var payload = response?.Data ?? PaginatedResult<WidgetViewModel>.Create(Array.Empty<WidgetViewModel>(), 0, query.PageNo, query.PageSize);

            return IsAjaxRequest()
                ? PartialView("_pvWidgetListPartial", payload)
                : View(payload);
        }

        public IActionResult Create()
        {
            var model = new WidgetViewModel();

            return PartialView("_pvWidgetForm", model);
        }

        [HttpGet]
        public async Task<IActionResult> GetDrillDownWidgets(CancellationToken cancellationToken)
        {
            var widgets = new List<WidgetViewModel>();
            var query = new FilterQuery { PageNo = 1, PageSize = 100 };

            while (true)
            {
                var response = await _widgetApiClient.GetWidgetsAsync(query, cancellationToken);

                if (response?.Success != true || response.Data == null)
                    return Json(new { success = false, message = response?.Message ?? "Unable to load widgets." });

                widgets.AddRange(response.Data.Items.Where(w => w.IsActive));

                if (!response.Data.HasNextPage)
                    break;

                query.PageNo++;
            }

            return Json(new
            {
                success = true,
                data = widgets.Select(w => new { w.WidgetID, w.WidgetName, w.WidgetType })
            });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Save(WidgetViewModel model, CancellationToken cancellationToken)
        {
            if (!ModelState.IsValid)
            {
                return PartialView("_pvWidgetForm", model);
            }

            var response = await _widgetApiClient.SaveWidgetAsync(model, cancellationToken);

            if (response == null || !response.Success)
            {
                ModelState.AddModelError(
                    string.Empty,
                    response?.Message ?? "Error saving widget.");

                return PartialView("_pvWidgetForm", model);
            }

            return Json(new { success = true });
        }

        public async Task<IActionResult> Edit(long id, CancellationToken cancellationToken)
        {
            var response = await _widgetApiClient.GetWidgetAsync(id, cancellationToken);

            if (response == null || !response.Success || response.Data == null)
            {
                return Json(new
                {
                    success = false,
                    message = response?.Message ?? "Widget not found."
                });
            }

            return PartialView("_pvWidgetForm", response.Data);
        }
    }
}
