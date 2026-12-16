using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;
using Platform.DynamicDashboard.Contracts;
using Platform.DynamicDashboard.Contracts.DTOs;
using Platform.DynamicDashboard.Contracts.Response;
using Platform.DynamicDashboard.Contracts.ViewModels.DataProvider;
using Platform.DynamicDashboard.Services.Interfaces;

namespace Platform.DynamicDashboard.Controllers.API
{
    [Route("api/data-providers")]
    [ApiController]
    public class DataProviderController : ControllerBase
    {
        private readonly IDataProviderService _service;

        public DataProviderController(IDataProviderService service)
        {
            _service = service;
        }

        [HttpGet]
        public async Task<IActionResult> GetDataProviderList(CancellationToken cancellationToken = default)
        {
            var result = await _service.GetAllAsync(cancellationToken);
            return result.IsSuccess
                ? Ok(ApiResponseDto<List<DataProviderViewModel>>.Ok(result.Data))
                : BadRequest(ApiResponseDto<List<DataProviderViewModel>>.Error(result.Message!));
        }

        [HttpGet("paged")]
        public async Task<IActionResult> GetPagedDataProviderList([FromQuery] FilterQuery query, CancellationToken cancellationToken = default)
        {
            var result = await _service.GetPagedAsync(query, cancellationToken);
            return result.IsSuccess
                ? Ok(ApiResponseDto<PaginatedResult<DataProviderViewModel>>.Ok(result))
                : BadRequest(ApiResponseDto<PaginatedResult<DataProviderViewModel>>.Error(result.Message!));
        }

        [HttpGet("{id}")]
        public async Task<IActionResult> GetDataProvider(long id, CancellationToken cancellationToken = default)
        {
            var result = await _service.GetByIdAsync(id, cancellationToken);
            return result.IsSuccess
                ? Ok(ApiResponseDto<DataProviderViewModel>.Ok(result.Data!))
                : BadRequest(ApiResponseDto<DataProviderViewModel>.Error(result.Message!));
        }

        [HttpGet("by-key/{providerKey}")]
        public async Task<IActionResult> GetDataProviderByKey(string providerKey, CancellationToken cancellationToken = default)
        {
            var result = await _service.GetByKeyAsync(providerKey, cancellationToken);
            return result.IsSuccess
                ? Ok(ApiResponseDto<DataProviderDto>.Ok(result.Data!))
                : BadRequest(ApiResponseDto<DataProviderDto>.Error(result.Message!));
        }

        [HttpPost("save")]
        public async Task<IActionResult> SaveDataProvider([FromBody] DataProviderViewModel model, CancellationToken cancellationToken = default)
        {
            var result = await _service.SaveAsync(model, UserID, cancellationToken);
            return result.IsSuccess
                ? Ok(ApiResponseDto<string>.Ok("Data source saved successfully."))
                : BadRequest(ApiResponseDto<string>.Error(result.Message!));
        }

        private string UserID => User.FindFirstValue(ClaimTypes.NameIdentifier)
            ?? throw new InvalidOperationException("Authenticated user ID claim is missing.");
    }
}
