using Azure.Core;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ATOGRegistration.Application.DTOs;
using ATOGRegistration.Application.DTOs.Dashboard;
using ATOGRegistration.Application.DTOs.DynamicDashboard;
using ATOGRegistration.Application.Interfaces;
using ATOGRegistration.Domain.Enums;
using ATOGRegistration.Infrastructure.Services;
using ATOGRegistration.Shared.Models;
using static Microsoft.EntityFrameworkCore.DbLoggerCategory;

namespace ATOGRegistration.Api.Controllers.Dashboard
{
    [Route("api/[controller]")]
    [ApiController]
    [AllowAnonymous]
    public class DashboardDataController : ControllerBase
    {
        private readonly IDashboardService _dashboardService;
        private readonly IApplicationService _applicationService;


        public DashboardDataController(
            IDashboardService dashboardService, IApplicationService applicationService


            )
        {
            _dashboardService = dashboardService;
            _applicationService = applicationService;
        }

        [HttpGet("get-dashboard-stats")]
        public async Task<IActionResult> GetDashboardStats([FromServices] IDashboardService dashboardService)
        {
            var result = await dashboardService.GetDashboardStatsAsync();
            return result.IsSuccess
                ? Ok(ApiResponseDto<DashboardStatsDto>.Ok(result.Data))
                : BadRequest(ApiResponseDto<DashboardStatsDto>.Error(result.Message ?? "Some error occurred."));
        }

        #region dynamic dashboard
        [HttpGet("applications")]
        //public async Task<ActionResult> GetApplications([FromQuery] ApplicationFilter filter)
        //{
        //    try
        //    {
        //        var userId = User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
        //        var request = new PagedRequest
        //        {
        //            PageNumber = Math.Max(filter.PageNo, 1),
        //            PageSize = filter.PageSize is > 0 and <= 50 ? filter.PageSize : 10,
        //            SearchTerm = filter.SearchTerm ?? string.Empty
        //        };
        //        //var result = await _dashboardService.GetApplicationsAsync(filter);
        //        var result = await _applicationService.GetApplicationsListByUserAsync(userId, request);

        //        return result.IsSuccess
        //            ? Ok(ApiResponseDto<PaginatedResult<BeneficiaryDetailListItem>>.Ok(result))
        //            : BadRequest(ApiResponseDto<PaginatedResult<BeneficiaryDetailListItem>>.Error(result.Message!));
        //    } catch (Exception ex)
        //    {
        //        throw;
        //    }
        //}
        //public async Task<ActionResult> GetApplications([FromQuery] ApplicationFilter filter)
        //{
        //    try
        //    {
        //        var userId = User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
        //        var role = User.FindFirst(System.Security.Claims.ClaimTypes.Role)?.Value;

        //        var request = new PagedRequest
        //        {
        //            PageNumber = Math.Max(filter.PageNo, 1),
        //            PageSize = filter.PageSize is > 0 and <= 50 ? filter.PageSize : 10,
        //            SearchTerm = filter.SearchTerm ?? string.Empty
        //        };

        //        var result = await _applicationService.GetApplicationsListByUserAsync(userId, request);

        //        if (!result.IsSuccess || result.Data is null)
        //        {
        //            return BadRequest(ApiResponseDto<PaginatedResult<BeneficiaryDetailListItem>>.Error(
        //                result.Message ?? "Failed to fetch applications."));
        //        }

        //        // 1. Apply in-memory ID filters on the retrieved items
        //        var filteredQuery = result.Data.Items.AsEnumerable();

        //        if (filter.District is > 0)
        //        {
        //            filteredQuery = filteredQuery.Where(x => x.DistrictID == filter.District.Value);
        //        }

        //        //if (filter.Block is > 0)
        //        //{
        //        //    filteredQuery = filteredQuery.Where(x => x.BlockID == filter.Block.Value);
        //        //}

        //        //if (filter.GPU is > 0)
        //        //{
        //        //    filteredQuery = filteredQuery.Where(x => x.GPUID == filter.GPU.Value);
        //        //}

        //        var mappedItems = filteredQuery.Select(x =>
        //        {
        //            var parsedStatus = Enum.TryParse<ApplicationStatus>(x.Status, true, out var statusEnum)
        //                ? statusEnum
        //                : (x.StatusID.HasValue ? (ApplicationStatus)x.StatusID.Value : ApplicationStatus.Draft);

        //            return new BeneficiaryDetailListItem
        //            {
        //                ApplicationID = x.Id,
        //                Beneficiary = x.Name,
        //                ApplicationNumber = x.ApplicationNumber,
        //                FormDefinitionID = x.FormDefinitionId,
        //                Form = x.ApplicationType,
        //                Survey = x.SurveyName ?? string.Empty,
        //                District = x.DistrictName ?? string.Empty,
        //                Block = x.BlockName ?? string.Empty,
        //                GPU = x.GPUName ?? string.Empty,
        //                Age = x.Age,
        //                Gender = x.Gender,
        //                Disability = x.DisabilityTypeName ?? string.Empty,
        //                Status = x.Status,
        //                IsConverted = false, // Not present on ApplicationListItemDto
        //                IsDeceased = false,  // Not present on ApplicationListItemDto
        //                Actions = null
        //            };
        //        }).ToList();

        //        var mappedResult = PaginatedResult<BeneficiaryDetailListItem>.Create(
        //            mappedItems,
        //            result.Data.TotalCount,
        //            result.Data.Page,
        //            result.Data.PageSize
        //        );

        //        return Ok(ApiResponseDto<PaginatedResult<BeneficiaryDetailListItem>>.Ok(mappedResult));
        //    }
        //    catch (Exception)
        //    {
        //        throw;
        //    }
        //}
        public async Task<ActionResult> GetApplications([FromQuery] ApplicationFilter filter)
        {
            try
            {
                var userId = User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;

                var result = await _applicationService.GetFilteredApplicationsListByUserAsync(userId, filter);

                if (!result.IsSuccess || result.Data is null)
                {
                    return BadRequest(ApiResponseDto<PaginatedResult<BeneficiaryDetailListItem>>.Error(
                        result.Message ?? "Failed to fetch applications."));
                }

                var mappedItems = result.Data.Items.Select(x => new BeneficiaryDetailListItem
                {
                    ApplicationID = x.Id,
                    Beneficiary = x.Name,
                    ApplicationNumber = x.ApplicationNumber,
                    FormDefinitionID = x.FormDefinitionId,
                    Form = x.ApplicationType,
                    Survey = x.SurveyName ?? string.Empty,
                    District = x.DistrictName ?? string.Empty,
                    Block = x.BlockName ?? string.Empty,
                    GPU = x.GPUName ?? string.Empty,
                    Age = x.Age,
                    Gender = x.Gender,
                    Disability = x.DisabilityTypeName ?? string.Empty,
                    Status = x.Status,
                    IsConverted = false, // Not present on ApplicationListItemDto
                    IsDeceased = false,  // Not present on ApplicationListItemDto
                    Actions = null
                }).ToList();

                var mappedResult = PaginatedResult<BeneficiaryDetailListItem>.Create(
                    mappedItems,
                    result.Data.TotalCount,
                    result.Data.Page,
                    result.Data.PageSize
                );

                return Ok(ApiResponseDto<PaginatedResult<BeneficiaryDetailListItem>>.Ok(mappedResult));
            }
            catch (Exception)
            {
                throw;
            }
        }



        [HttpGet("analytics")]
        public async Task<ActionResult<ApiResponseDto<object>>> GetAnalytics([FromQuery] ApplicationFilter filter)
        {
            try
            {
                var result = await _dashboardService.GetAnalyticsAsync(filter);
                return result.IsSuccess
                    ? Ok(ApiResponseDto<object>.Ok(result.Data))
                    : BadRequest(ApiResponseDto<object>.Error(result.Message!));
            }
            catch (Exception ex)
            {
                throw;
            }
        }

        [HttpGet("district-progress")]
        public async Task<ActionResult<ApiResponseDto<object>>> GetDistrictWiseProgress([FromQuery] ApplicationFilter filter)
        {
            var result = await _dashboardService.GetDistrictDataEntryProgressAsync(filter);
            return result.IsSuccess
                ? Ok(ApiResponseDto<object>.Ok(result.Data))
                : BadRequest(ApiResponseDto<object>.Error(result.Message!));
        }

        [HttpGet("caregiver-data")]
        public async Task<ActionResult> GetCaregiverData([FromQuery] ApplicationFilter filter)
        {
            var result = await _dashboardService.GetCaregiverDataAsync(filter);
            return result.IsSuccess
                ? Ok(ApiResponseDto<object>.Ok(result.Data))
                : BadRequest(ApiResponseDto<object>.Error(result.Message!));
        }

        [HttpGet("pension-enrollment-data")]
        public async Task<ActionResult> GetPensionData([FromQuery] ApplicationFilter filter)
        {
            var result = await _dashboardService.GetPensionEnrollmentDataAsync(filter);
            return result.IsSuccess
                ? Ok(ApiResponseDto<object>.Ok(result.Data))
                : BadRequest(ApiResponseDto<object>.Error(result.Message!));
        }

        [HttpGet("service-utilization-data")]
        public async Task<ActionResult> GetServiceUtilizationData([FromQuery] ApplicationFilter filter)
        {
            var result = await _dashboardService.GetServiceUtilizationDataAsync(filter);
            return result.IsSuccess
                ? Ok(ApiResponseDto<object>.Ok(result.Data))
                : BadRequest(ApiResponseDto<object>.Error(result.Message!));
        }

        [HttpGet("disability-data")]
        public async Task<ActionResult> GetDisabilityData([FromQuery] ApplicationFilter filter)
        {
            var result = await _dashboardService.GetDisabilityDataAsync(filter);
            return result.IsSuccess
                ? Ok(ApiResponseDto<object>.Ok(result.Data))
                : BadRequest(ApiResponseDto<object>.Error(result.Message!));
        }

        [HttpGet("export-data")]
        public async Task<ActionResult> GetExportData([FromQuery] ApplicationFilter filter)
        {
            var result = await _dashboardService.ExportDataAsync(filter);
            return result.IsSuccess
                ? Ok(ApiResponseDto<object>.Ok(result.Data))
                : BadRequest(ApiResponseDto<object>.Error(result.Message!));
        }
        #endregion
    }
}
