using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using ATOGRegistration.DynamicDashboard.Contracts;
using ATOGRegistration.DynamicDashboard.Contracts.Response;
using ATOGRegistration.DynamicDashboard.Contracts.ViewModels.DataProvider;
using ATOGRegistration.DynamicDashboard.UI.Services.Abstractions;

namespace ATOGRegistration.DynamicDashboard.UI.Controllers
{
    public class DataProvidersController : DashboardBaseController
    {
        private readonly IDataProviderApiClient _dataProviderApiClient;
        private readonly ILogger<DataProvidersController> _logger;

        public DataProvidersController(
            IDataProviderApiClient dataProviderApiClient,
            ILogger<DataProvidersController> logger)
        {
            _dataProviderApiClient = dataProviderApiClient;
            _logger = logger;
        }

        public async Task<IActionResult> Index([FromQuery] FilterQuery query, CancellationToken cancellationToken)
        {
            var response = await _dataProviderApiClient.GetPagedAsync(query, cancellationToken);

            var providers = response?.Data ??
                PaginatedResult<DataProviderViewModel>.Create(Array.Empty<DataProviderViewModel>(), 0, query.PageNo, query.PageSize);

            return IsAjaxRequest()
                ? PartialView("_pvDataProviderListPartial", providers)
                : View(providers);
        }

        public async Task<IActionResult> Manage(long? id, CancellationToken cancellationToken)
        {
            var model = new DataProviderViewModel();

            if (id.HasValue)
            {
                var response = await _dataProviderApiClient.GetByIdAsync(id.Value, cancellationToken);

                if (response == null || !response.Success || response.Data == null)
                {
                    _logger.LogWarning(
                        "Unable to retrieve DataProviderID {DataProviderID}. Message: {Message}",
                        id.Value,
                        response?.Message);

                    return StatusCode(500, new
                    {
                        success = false,
                        message = response?.Message ?? "Error fetching record."
                    });
                }

                model = response.Data;
            }

            return PartialView("_pvProviderFormPartial", model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Save(DataProviderViewModel model, CancellationToken cancellationToken)
        {
            if (!ModelState.IsValid)
            {
                return PartialView("_pvProviderFormPartial", model);
            }

            var response = await _dataProviderApiClient.SaveAsync(model, cancellationToken);

            if (response?.Success == true)
            {
                return Json(new
                {
                    success = true,
                    message = "Data provider saved successfully."
                });
            }

            ModelState.AddModelError(
                string.Empty,
                response?.Message ?? "Error saving data provider.");

            return PartialView("_pvProviderFormPartial", model);
        }

        [HttpGet]
        public async Task<IActionResult> GetDataProviders(CancellationToken cancellationToken)
        {
            var response = await _dataProviderApiClient.GetAllAsync(cancellationToken);

            return Json(new
            {
                success = response?.Success ?? false,
                message = response?.Message,
                data = response?.Data ?? []
            });
        }
    }
}
