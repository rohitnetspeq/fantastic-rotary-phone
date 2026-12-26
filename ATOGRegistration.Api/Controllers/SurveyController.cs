using Microsoft.AspNetCore.Mvc;
using ATOGRegistration.Application.DTOs;
using ATOGRegistration.Application.Interfaces.Master;
using ATOGRegistration.Shared.Models;

namespace ATOGRegistration.Api.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class SurveyController : ControllerBase
    {
        private readonly ISurveyService _surveyService;

        public SurveyController(ISurveyService surveyService)
        {
            _surveyService = surveyService;
        }

        [HttpGet("getPaged")]
        public async Task<IActionResult> GetPaged([FromQuery] FilterQuery query)
        {
            var result = await _surveyService.GetPagedAsync(query);
            return result.IsSuccess
                ? Ok(ApiResponseDto<PaginatedResult<SurveyListItemDto>>.Ok(result))
                : BadRequest(ApiResponseDto<PaginatedResult<SurveyListItemDto>>.Error(result.Message ?? "Failed."));
        }

        [HttpGet("getAll")]
        public async Task<IActionResult> GetAll()
        {
            var result = await _surveyService.GetAllAsync();
            return result.IsSuccess
                ? Ok(ApiResponseDto<List<SurveyListItemDto>>.Ok(result.Data))
                : BadRequest(ApiResponseDto<List<SurveyListItemDto>>.Error(result.Message ?? "Failed."));
        }

        [HttpGet("list")]
        public async Task<IActionResult> List()
        {
            var result = await _surveyService.GetListAsync();
            return result.IsSuccess
                ? Ok(ApiResponseDto<List<SurveyListItemDto>>.Ok(result.Data))
                : BadRequest(ApiResponseDto<List<SurveyListItemDto>>.Error(result.Message ?? "Failed."));
        }

        [HttpGet("getById/{id}")]
        public async Task<IActionResult> GetById(long id)
        {
            var result = await _surveyService.GetByIdAsync(id);
            return result.IsSuccess
                ? Ok(ApiResponseDto<SurveyListItemDto>.Ok(result.Data))
                : BadRequest(ApiResponseDto<SurveyListItemDto>.Error(result.Message ?? "Failed."));
        }

        [HttpPost("save")]
        public async Task<IActionResult> Save([FromBody] SurveyDto model)
        {
            var result = await _surveyService.SaveAsync(model);
            return result.IsSuccess
                ? Ok(ApiResponseDto<string>.Ok("Survey saved successfully"))
                : BadRequest(ApiResponseDto<string>.Error(result.Message ?? "Failed."));
        }
    }
}
