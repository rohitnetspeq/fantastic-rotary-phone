using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using ATOGRegistration.DynamicDashboard.Contracts.DTOs.DynamicReport;
using ATOGRegistration.DynamicDashboard.UI.Services.Abstractions;

namespace ATOGRegistration.DynamicDashboard.UI.Controllers
{
	[Authorize]
	public class DatasetAdminController : DashboardBaseController
	{
		private readonly IDatasetApiClient _datasetApiClient;
		private readonly ILogger<DatasetAdminController> _logger;

		public DatasetAdminController(IDatasetApiClient datasetApiClient, ILogger<DatasetAdminController> logger)
		{
			_datasetApiClient = datasetApiClient;
			_logger = logger;
		}

		[HttpGet]
		public async Task<IActionResult> Index(CancellationToken cancellationToken)
		{
			var response = await _datasetApiClient.GetAllAsync(cancellationToken);

			if (response?.Success != true)
			{
				_logger.LogWarning("Unable to retrieve dataset definitions. Message: {Message}", response?.Message);

				return StatusCode(500, new { success = false, message = response?.Message ?? "Error fetching datasets." });
			}

			var datasets = response.Data ?? [];

			return IsAjaxRequest() ? PartialView("_pvDatasetListPartial", datasets) : View(datasets);
		}

		[HttpGet]
		public async Task<IActionResult> GetAll(CancellationToken cancellationToken)
		{
			var response = await _datasetApiClient.GetAllAsync(cancellationToken);
			if (response?.Success != true)
				return BadRequest(new { success = false, message = response?.Message ?? "Failed to load datasets." });

			return Json(new { success = true, data = response.Data ?? [] });
		}

		[HttpGet]
		public IActionResult Create()
		{
			ViewData["Title"] = "Create Dataset";
			ViewData["PageTitle"] = "Create Dataset";
			ViewData["DatasetId"] = 0L;
			return View("Editor");
		}

		[HttpGet]
		public IActionResult Edit(long id)
		{
			ViewData["Title"] = "Edit Dataset";
			ViewData["PageTitle"] = "Edit Dataset";
			ViewData["DatasetId"] = id;
			return View("Editor");
		}

		[HttpGet]
		public async Task<IActionResult> GetActiveDescriptors(CancellationToken cancellationToken)
		{
			var response = await _datasetApiClient.GetActiveDescriptorsAsync(cancellationToken);
			if (response?.Success != true)
				return BadRequest(new { success = false, message = response?.Message ?? "Failed to load active datasets." });

			return Json(new { success = true, data = response.Data ?? [] });
		}

		[HttpGet]
		public async Task<IActionResult> GetById(long id, CancellationToken cancellationToken)
		{
			var response = await _datasetApiClient.GetByIdAsync(id, cancellationToken);
			if (response?.Success != true || response.Data == null)
			{
				return NotFound(new { success = false, message = response?.Message ?? "Dataset definition not found." });
			}

			return Json(new { success = true, data = response.Data });
		}

		[HttpGet]
		public async Task<IActionResult> GetDomainRoots(CancellationToken cancellationToken)
		{
			var response = await _datasetApiClient.GetDomainRootsAsync(cancellationToken);
			if (response?.Success != true)
				return BadRequest(new { success = false, message = response?.Message ?? "Failed to load domain roots." });

			return Json(new { success = true, data = response.Data ?? [] });
		}

		[HttpGet]
		public async Task<IActionResult> GetDomainRootFields(string rootKey, CancellationToken cancellationToken)
		{
			if (string.IsNullOrWhiteSpace(rootKey))
				return BadRequest(new { success = false, message = "RootKey is required." });

			var response = await _datasetApiClient.GetDomainRootFieldsAsync(rootKey, cancellationToken);
			if (response?.Success != true || response.Data == null)
				return NotFound(new { success = false, message = response?.Message ?? "Domain root not found." });

			return Json(new { success = true, data = response.Data });
		}

		[HttpGet]
		public async Task<IActionResult> GetJsonSchemaSamples(string rootKey, string sourcePath, CancellationToken cancellationToken)
		{
			if (string.IsNullOrWhiteSpace(rootKey) || string.IsNullOrWhiteSpace(sourcePath))
				return BadRequest(new { success = false, message = "Select a table and JSON column first." });

			var response = await _datasetApiClient.GetJsonSchemaSamplesAsync(rootKey, sourcePath, cancellationToken);
			if (response?.Success != true)
				return BadRequest(new { success = false, message = response?.Message ?? "Failed to load sample rows." });

			return Json(new { success = true, data = response.Data ?? [] });
		}

		[HttpPost]
		public async Task<IActionResult> DiscoverJsonSchemaFields([FromBody] JsonSchemaDiscoveryRequestDto request, CancellationToken cancellationToken)
		{
			if (request == null || string.IsNullOrWhiteSpace(request.RootKey)
				|| string.IsNullOrWhiteSpace(request.SourcePath) || string.IsNullOrWhiteSpace(request.RowToken))
				return BadRequest(new { success = false, message = "Select a table, JSON column, and sample row first." });

			var response = await _datasetApiClient.DiscoverJsonSchemaFieldsAsync(request, cancellationToken);
			if (response?.Success != true)
				return BadRequest(new { success = false, message = response?.Message ?? "Failed to discover form fields." });

			return Json(new { success = true, data = response.Data ?? [] });
		}

		[HttpPost]
		public async Task<IActionResult> Save([FromBody] DatasetDefinitionViewModel? model, CancellationToken cancellationToken)
		{
			if (!TryValidateDatasetPayload(model, out var validationError))
				return BadRequest(new { success = false, message = validationError });

			var response = await _datasetApiClient.SaveAsync(model!, cancellationToken);
			if (response?.Success != true || response.Data == null)
			{
				return BadRequest(new { success = false, message = response?.Message ?? "Failed to save dataset." });
			}

			return Json(
				new
				{
					success = true,
					data = response.Data,
					message = "Dataset saved successfully.",
				}
			);
		}

		[HttpPost]
		public async Task<IActionResult> SetActive(long id, bool isActive, CancellationToken cancellationToken)
		{
			var response = await _datasetApiClient.SetActiveAsync(id, isActive, cancellationToken);
			if (response?.Success != true)
			{
				return BadRequest(new { success = false, message = response?.Message ?? "Failed to update dataset status." });
			}

			return Json(new { success = true, message = "Dataset status updated." });
		}

		[HttpPost]
		public async Task<IActionResult> Delete(long id, CancellationToken cancellationToken)
		{
			var response = await _datasetApiClient.DeleteAsync(id, cancellationToken);
			if (response?.Success != true)
			{
				return BadRequest(new { success = false, message = response?.Message ?? "Failed to delete dataset." });
			}

			return Json(new { success = true, message = "Dataset deleted." });
		}

		[HttpPost]
		public async Task<IActionResult> Preview([FromBody] DatasetDefinitionViewModel? model, CancellationToken cancellationToken)
		{
			if (!TryValidateDatasetPayload(model, out var validationError))
				return BadRequest(new { success = false, message = validationError });

			var response = await _datasetApiClient.PreviewAsync(model!, cancellationToken);
			if (response?.Success != true)
			{
				return BadRequest(new { success = false, message = response?.Message ?? "Preview query failed." });
			}

			return Json(new { success = true, data = response.Data ?? [] });
		}

		[HttpPost]
		public async Task<IActionResult> GetFilterOptions(
			[FromBody] UiDatasetFilterOptionsRequest request,
			CancellationToken cancellationToken
		)
		{
			if (string.IsNullOrWhiteSpace(request?.DatasetKey) || string.IsNullOrWhiteSpace(request.FieldKey))
				return BadRequest(new { success = false, message = "DatasetKey and FieldKey are required." });

			var response = await _datasetApiClient.GetFilterOptionsAsync(
				request.DatasetKey,
				new DatasetFilterOptionsRequest { FieldKey = request.FieldKey, ParentFilters = request.ParentFilters },
				cancellationToken
			);

			if (response?.Success != true)
				return BadRequest(new { success = false, message = response?.Message ?? "Failed to load filter options." });

			return Json(new { success = true, data = response.Data ?? [] });
		}

		private bool TryValidateDatasetPayload(DatasetDefinitionViewModel? model, out string errorMessage)
		{
			if (model != null && ModelState.IsValid)
			{
				errorMessage = string.Empty;
				return true;
			}

			var details = ModelState
				.Where(x => x.Value?.Errors.Count > 0)
				.Select(x => $"{x.Key}: {string.Join(", ", x.Value!.Errors.Select(e => e.Exception?.Message ?? e.ErrorMessage))}")
				.ToList();

			errorMessage = details.Count > 0 ? string.Join(" | ", details) : "Invalid dataset payload received by server.";
			return false;
		}
	}

	public sealed class UiDatasetFilterOptionsRequest
	{
		public string DatasetKey { get; set; } = string.Empty;
		public string FieldKey { get; set; } = string.Empty;
		public Dictionary<string, object?>? ParentFilters { get; set; }
	}
}
