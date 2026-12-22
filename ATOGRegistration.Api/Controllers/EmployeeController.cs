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
//    [AllowAnonymous]
//    //[Authorize]
//    public class EmployeeController : ControllerBase
//    {
//        private readonly IEmployeeService _employeeService;

//        public EmployeeController(IEmployeeService employeeService)
//        {
//            _employeeService = employeeService;
//        }
//        [HttpGet("paged")]
//        public async Task<IActionResult> Paged([FromQuery] int PageNo = 1, [FromQuery] int PageSize = 10, [FromQuery] string? SearchTerm = null)
//        {
//            var result = await _employeeService.GetEmployeeListAsync(PageNo, PageSize, SearchTerm!);
//            return result.IsSuccess
//            ? Ok(ApiResponseDto<PaginatedResult<EmployeeListItemDto>>.Ok(result))
//            : BadRequest(ApiResponseDto<IEnumerable<DesignationListItemDto>>.Error(result.Message ?? "Failed."));
//        }
//        [HttpGet("getbyid/{id}")]
//        public async Task<IActionResult> GetByID(int id)
//        {
//            var result = await _employeeService.GetEmployeeByIDAsync(id);
//            return result.IsSuccess
//                ? Ok(ApiResponseDto<EmployeeListItemDto>.Ok(result.Data))
//                : BadRequest(ApiResponseDto<EmployeeListItemDto>.Error(result.Message ?? "Failed"));
//        }
//        [HttpPost("save")]
//        public async Task<IActionResult> Save([FromBody] utblEmployee employee)
//        {
//            var result = await _employeeService.SaveEmployeeAsync(employee);
//            return result.IsSuccess
//            ? Ok(ApiResponseDto<string>.Ok(null, result.Message))
//            : BadRequest(ApiResponseDto<string>.Error(result.Message ?? "Failed."));
//        }
//        [HttpDelete("delete/{id}")]
//        public async Task<IActionResult> Delete(int id)
//        {
//            var result = await _employeeService.DeleteEmployeeAsync(id);
//            return result.IsSuccess
//            ? Ok(ApiResponseDto<string>.Ok(null, result.Message))
//            : BadRequest(ApiResponseDto<string>.Error(result.Message ?? "Failed."));
//        }
//    }
//}
