using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using ATOGRegistration.DynamicDashboard.Contracts;
using ATOGRegistration.DynamicDashboard.Contracts.DTOs.DynamicReport;
using ATOGRegistration.DynamicDashboard.Contracts.Response;
using ATOGRegistration.DynamicDashboard.Contracts.ViewModels.Report;
using ATOGRegistration.DynamicDashboard.UI.Services.Abstractions;

namespace ATOGRegistration.DynamicDashboard.UI.Controllers
{
	[Authorize]
	public class ReportAdminController : DashboardBaseController
	{
		private readonly IReportApiClient _reportApiClient;
		private readonly ILogger<ReportAdminController> _logger;
		private readonly IAccessSubjectProvider _accessSubjectProvider;

		public ReportAdminController(
			IReportApiClient reportApiClient,
			ILogger<ReportAdminController> logger,
			IAccessSubjectProvider accessSubjectProvider
		)
		{
			_reportApiClient = reportApiClient;
			_logger = logger;
			_accessSubjectProvider = accessSubjectProvider;
		}

		public async Task<IActionResult> Index([FromQuery] FilterQuery query, CancellationToken cancellationToken)
		{
			var response = await _reportApiClient.GetPagedAsync(query, cancellationToken);

			var reports =
				response?.Data
				?? PaginatedResult<ReportDefinitionViewModel>.Create(
					Array.Empty<ReportDefinitionViewModel>(),
					0,
					query.PageNo,
					query.PageSize
				);

			return IsAjaxRequest() ? PartialView("_pvReportDefinitionListPartial", reports) : View(reports);
		}

		public async Task<IActionResult> Manage(long? id, CancellationToken cancellationToken)
		{
			var model = new ReportDefinitionViewModel();

			await PopulateAccessSubjectsAsync(cancellationToken);

			if (id.HasValue)
			{
				var response = await _reportApiClient.GetByIdAsync(id.Value, cancellationToken);

				if (response?.Success != true || response.Data == null)
				{
					_logger.LogWarning("Unable to retrieve ReportID {ReportID}. Message: {Message}", id.Value, response?.Message);

					return StatusCode(500, new { success = false, message = response?.Message ?? "Error fetching record." });
				}

				model = response.Data;
			}

			return PartialView("_pvReportDefinitionFormPartial", model);
		}

		[HttpGet]
		public async Task<IActionResult> Editor(long? id = null, CancellationToken cancellationToken = default)
		{
			var model = new ReportDefinitionViewModel { IsActive = true };
			if (id.HasValue && id.Value > 0)
			{
				var response = await _reportApiClient.GetByIdAsync(id.Value, cancellationToken);
				if (response?.Success != true || response.Data == null)
				{
					return NotFound();
				}

				model = response.Data;
			}

			await PopulateAccessSubjectsAsync(cancellationToken);

			return View(model);
		}

		[HttpPost]
		[ValidateAntiForgeryToken]
		public async Task<IActionResult> Save([FromBody] ReportDefinitionViewModel model, CancellationToken cancellationToken)
		{
			if (!ModelState.IsValid)
			{
				await PopulateAccessSubjectsAsync(cancellationToken);
				return PartialView("_pvReportDefinitionFormPartial", model);
			}

			var response = await _reportApiClient.SaveAsync(model, cancellationToken);

			if (response?.Success == true)
			{
				return Json(new { success = true, message = "Report saved successfully." });
			}

			ModelState.AddModelError(string.Empty, response?.Message ?? "Error saving report.");

			await PopulateAccessSubjectsAsync(cancellationToken);

			return PartialView("_pvReportDefinitionFormPartial", model);
		}

		[HttpPost]
		[ValidateAntiForgeryToken]
		public async Task<IActionResult> SetActive(long reportID, bool isActive, CancellationToken cancellationToken)
		{
			var response = await _reportApiClient.SetActiveAsync(reportID, isActive, cancellationToken);

			if (response?.Success == true)
			{
				return Json(
					new { success = true, message = isActive ? "Report activated successfully." : "Report deactivated successfully." }
				);
			}

			_logger.LogWarning("Unable to update active status for ReportID {ReportID}. Message: {Message}", reportID, response?.Message);

			return Json(new { success = false, message = response?.Message ?? "Error updating report status." });
		}

		[HttpGet]
		public async Task<IActionResult> GetDatasets(CancellationToken cancellationToken = default)
		{
			var response = await _reportApiClient.GetDatasetsAsync(cancellationToken);

			if (response?.Success != true || response.Data == null)
			{
				_logger.LogWarning("Unable to retrieve datasets: {Message}", response?.Message);

				return NotFound(new { success = false, message = response?.Message ?? "Datasets not found or access denied." });
			}

			return Json(new { success = true, data = response.Data });
		}

		[HttpPost("Preview")]
		public async Task<IActionResult> Preview([FromBody] ReportPreviewRequest? request, CancellationToken cancellationToken = default)
		{
			if (request == null || request.DatasetDefinitionID <= 0)
			{
				return BadRequest(ApiResponseDto<MatrixReportOutputResult>.Error(
					"Select a dataset before previewing."
				));
			}

			var response = await _reportApiClient.PreviewReportAsync(request, cancellationToken);

			if (response == null)
			{
				return StatusCode(502, ApiResponseDto<MatrixReportOutputResult>.Error(
					"No response received from reporting service."
				));
			}

			if (!response.Success)
				return BadRequest(response);

			return Ok(response);
		}
		private async Task PopulateAccessSubjectsAsync(CancellationToken cancellationToken)
		{
			ViewBag.AvailableRoles = await _accessSubjectProvider.GetRolesAsync(cancellationToken);
			ViewBag.AvailableUsers = await _accessSubjectProvider.GetUsersAsync(cancellationToken);
		}
	}
}
