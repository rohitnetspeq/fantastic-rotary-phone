//using Microsoft.AspNetCore.Authorization;
//using Microsoft.AspNetCore.Mvc;
//using ATOGRegistration.Application.DTOs;
//using ATOGRegistration.Application.Interfaces;
//using ATOGRegistration.Domain.Entities;
//using ATOGRegistration.Shared.Models;

//namespace ATOGRegistration.Api.Controllers
//{
//    [Route("api/[controller]")]
//    [ApiController]
//    //[Authorize]
//    public class DesignationController : ControllerBase
//    {
//        private readonly IDesignationService _designationService;

//        public DesignationController(IDesignationService designationService)
//        {
//            _designationService = designationService;
//        }

//        [HttpGet("list")]
//        public async Task<IActionResult> List()
//        {
//            var result = await _designationService.GetDesignationListAsync();
//            return result.IsSuccess
//            ? Ok(ApiResponseDto<IEnumerable<DesignationListItemDto>>.Ok(result.Data))
//            : BadRequest(ApiResponseDto<IEnumerable<DesignationListItemDto>>.Error(result.Message ?? "Failed."));
//        }
//        [HttpPost("save")]
//        public async Task<IActionResult> Save([FromBody] utblMstDesignation model)
//        {
//            var result = await _designationService.SaveDesignationAsync(model);
//            return result.IsSuccess
//            ? Ok(ApiResponseDto<string>.Ok(null, result.Message))
//            : BadRequest(ApiResponseDto<string>.Error(result.Message ?? "Failed."));
//        }
//        [HttpGet("getbyid/{id}")]
//        public async Task<IActionResult> GetByID(int id)
//        {
//            var result = await _designationService.GetDesignationByIDAsync(id);
//            return result.IsSuccess
//            ? Ok(ApiResponseDto<DesignationListItemDto>.Ok(result.Data))
//            : BadRequest(ApiResponseDto<DesignationListItemDto>.Error(result.Message ?? "Failed."));
//        }
//        [HttpDelete("delete/{id}")]
//        public async Task<IActionResult> Delete(int id)
//        {
//            var result = await _designationService.DeleteDesignationAsync(id);
//            return result.IsSuccess
//            ? Ok(ApiResponseDto<string>.Ok(null, result.Message))
//            : BadRequest(ApiResponseDto<string>.Error(result.Message ?? "Failed."));
//        }
//    }
//}
