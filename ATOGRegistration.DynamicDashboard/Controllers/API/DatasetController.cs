using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ATOGRegistration.DynamicDashboard.Contracts.DTOs.DynamicReport;
using ATOGRegistration.DynamicDashboard.Contracts.Response;
using ATOGRegistration.DynamicDashboard.Services.Interfaces;

namespace ATOGRegistration.DynamicDashboard.Controllers.API
{
    [Route("api/datasets")]
    [ApiController]
    [Authorize]
    public class DatasetController : ControllerBase
    {
        private readonly IDatasetDefinitionService _datasetService;
        private readonly ICurrentUserContext _currentUser;

        public DatasetController(IDatasetDefinitionService datasetService, ICurrentUserContext currentUser)
        {
            _datasetService = datasetService;
            _currentUser = currentUser;
        }

        [HttpGet]
        public async Task<IActionResult> GetAll(CancellationToken cancellationToken = default)
        {
            var datasets = await _datasetService.GetAllAsync(cancellationToken);
            return Ok(ApiResponseDto<IEnumerable<DatasetDefinitionViewModel>>.Ok(datasets));
        }

        [HttpGet("active")]
        public async Task<IActionResult> GetActiveDescriptors(CancellationToken cancellationToken = default)
        {
            var datasets = await _datasetService.GetActiveDescriptorsAsync(cancellationToken);
            return Ok(ApiResponseDto<object>.Ok(datasets));
        }

        [HttpGet("{id:long}")]
        public async Task<IActionResult> GetById(long id, CancellationToken cancellationToken = default)
        {
            var dataset = await _datasetService.GetByIdAsync(id, cancellationToken);
            return dataset != null
                ? Ok(ApiResponseDto<DatasetDefinitionViewModel>.Ok(dataset))
                : NotFound(ApiResponseDto<DatasetDefinitionViewModel>.Error("Dataset definition not found."));
        }

        [HttpGet("catalog/roots")]
        public IActionResult GetDomainRoots() => Ok(ApiResponseDto<object>.Ok(_datasetService.GetDomainRoots()));

        [HttpGet("catalog/roots/{rootKey}/fields")]
        public IActionResult GetDomainRootFields(string rootKey)
        {
            try
            {
                return Ok(ApiResponseDto<object>.Ok(_datasetService.GetDomainRootFields(rootKey)));
            }
            catch (DatasetDefinitionServiceException ex)
            {
                return StatusCode(ex.StatusCode, ApiResponseDto<object>.Error(ex.Message));
            }
        }

        [HttpGet("catalog/roots/{rootKey}/json-samples")]
        public async Task<IActionResult> GetJsonSchemaSamples(string rootKey, [FromQuery] string sourcePath, CancellationToken cancellationToken = default)
        {
            try
            {
                var samples = await _datasetService.GetJsonSchemaSamplesAsync(rootKey, sourcePath, cancellationToken);
                return Ok(ApiResponseDto<object>.Ok(samples));
            }
            catch (DatasetDefinitionServiceException ex)
            {
                return StatusCode(ex.StatusCode, ApiResponseDto<object>.Error(ex.Message));
            }
        }

        [HttpPost("catalog/roots/json-fields")]
        public async Task<IActionResult> DiscoverJsonSchemaFields([FromBody] JsonSchemaDiscoveryRequestDto request, CancellationToken cancellationToken = default)
        {
            try
            {
                var fields = await _datasetService.DiscoverJsonSchemaFieldsAsync(request, cancellationToken);
                return Ok(ApiResponseDto<object>.Ok(fields));
            }
            catch (DatasetDefinitionServiceException ex)
            {
                return StatusCode(ex.StatusCode, ApiResponseDto<object>.Error(ex.Message));
            }
        }

        [HttpPost]
        public async Task<IActionResult> Save([FromBody] DatasetDefinitionViewModel model, CancellationToken cancellationToken = default)
        {
            try
            {
                var saved = await _datasetService.SaveAsync(model, _currentUser.UserID, cancellationToken);
                return Ok(ApiResponseDto<DatasetDefinitionViewModel>.Ok(saved));
            }
            catch (Exception ex)
            {
                return BadRequest(ApiResponseDto<DatasetDefinitionViewModel>.Error(ex.Message));
            }
        }

        [HttpPost("{id:long}/active")]
        public async Task<IActionResult> SetActive(long id, [FromQuery] bool isActive, CancellationToken cancellationToken = default)
        {
            try
            {
                await _datasetService.SetActiveAsync(id, isActive, _currentUser.UserID, cancellationToken);
                return Ok(ApiResponseDto<bool>.Ok(true));
            }
            catch (Exception ex)
            {
                return BadRequest(ApiResponseDto<bool>.Error(ex.Message));
            }
        }

        [HttpDelete("{id:long}")]
        public async Task<IActionResult> Delete(long id, CancellationToken cancellationToken = default)
        {
            try
            {
                await _datasetService.DeleteAsync(id, cancellationToken);
                return Ok(ApiResponseDto<bool>.Ok(true));
            }
            catch (Exception ex)
            {
                return BadRequest(ApiResponseDto<bool>.Error(ex.Message));
            }
        }

        [HttpPost("preview")]
        public async Task<IActionResult> Preview([FromBody] DatasetDefinitionViewModel model, CancellationToken cancellationToken = default)
        {
            try
            {
                var rows = await _datasetService.PreviewAsync(model, maxRows: 10, cancellationToken);
                return Ok(ApiResponseDto<List<Dictionary<string, object?>>>.Ok(rows));
            }
            catch (Exception ex)
            {
                return BadRequest(ApiResponseDto<List<Dictionary<string, object?>>>.Error(ex.Message));
            }
        }

        [HttpPost("{datasetKey}/filter-options")]
        public async Task<IActionResult> GetFilterOptions(string datasetKey, [FromBody] DatasetFilterOptionsRequest request, CancellationToken cancellationToken = default)
        {
            try
            {
                var options = await _datasetService.GetFilterOptionsAsync(datasetKey, request?.FieldKey ?? string.Empty, request?.ParentFilters, cancellationToken);
                return Ok(ApiResponseDto<List<string>>.Ok(options));
            }
            catch (Exception ex)
            {
                return BadRequest(ApiResponseDto<List<string>>.Error(ex.Message));
            }
        }
    }
}
