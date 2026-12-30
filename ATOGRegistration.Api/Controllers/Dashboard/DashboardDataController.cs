using ATOGRegistration.Application.DTOs;
using ATOGRegistration.Application.DTOs.Dashboard;
using ATOGRegistration.Application.DTOs.DynamicDashboard;
using ATOGRegistration.Application.Interfaces;
using ATOGRegistration.Domain.Enums;
using ATOGRegistration.Infrastructure.Services;
using ATOGRegistration.Shared.Models;
using Azure.Core;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;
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
        public async Task<IActionResult> GetDashboardStats()
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrEmpty(userId))
            {
                return Unauthorized(ApiResponseDto<DashboardStatsDto>.Error("User ID not found in token."));
            }

            var result = await _dashboardService.GetDashboardStatsAsync(userId);
            return result.IsSuccess
                ? Ok(ApiResponseDto<DashboardStatsDto>.Ok(result.Data))
                : BadRequest(ApiResponseDto<DashboardStatsDto>.Error(result.Message ?? "Some error occurred."));
        }

        #region dynamic dashboard
        [HttpGet("applications")]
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
                    Gender = x.GenderName,
                    //Disability = x.DisabilityTypeName ?? string.Empty,
                    Status = x.Status,
                    IsConverted = false, // Not present on ApplicationListItemDto
                    IsDeceased = false,  // Not present on ApplicationListItemDto
                    Actions = GetApplicationActions(x)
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



        

        [HttpGet("export-data")]
        public async Task<ActionResult> GetExportData([FromQuery] ApplicationFilter filter)
        {
            var result = await _dashboardService.ExportDataAsync(filter);
            return result.IsSuccess
                ? Ok(ApiResponseDto<object>.Ok(result.Data))
                : BadRequest(ApiResponseDto<object>.Error(result.Message!));
        }
        private static List<TableAction> GetApplicationActions(
    ApplicationListItemDto app)
        {
            var actions = new List<TableAction>();

            if (string.IsNullOrWhiteSpace(app.FormDefinitionId) ||
                string.IsNullOrWhiteSpace(app.Id))
                return actions;

            var applicationId = Uri.EscapeDataString(app.Id);
            var formId = Uri.EscapeDataString(app.FormDefinitionId);

            var viewUrl =
                $"/Forms/ViewSubmission?id={formId}&applicationId={applicationId}";

            var editUrl =
                $"/Forms/Edit?id={formId}&applicationId={applicationId}";

            var wf = app.Workflow;

            var isDraft = wf == null &&
                app.StatusID == (int)ApplicationStatus.Draft;

            var isApplicantTask = wf?.TaskType == 2;
            var isOfficerTask = wf?.TaskType == 1;

            var payOnlyRenewal = isDraft &&
                app.Licence is
                {
                    IsRenewalApplication: true,
                    PaymentOnly: true
                };

            // View or Review
            actions.Add(new TableAction
            {
                ActionName = isOfficerTask && wf?.NeedsMyAction == true
                    ? "Review"
                    : "View",
                ActionUrl = viewUrl,
                Type = "GET"
            });

            // Continue or edit application
            if ((isDraft || wf?.CanEdit == true) && !payOnlyRenewal)
            {
                var label = isDraft
                    ? "Continue"
                    : isApplicantTask
                        ? wf?.ApplicantKind switch
                        {
                            "upload" => "Upload Documents",
                            "provide" => "Fill Details",
                            _ => "Correct & Resubmit"
                        }
                        : "Edit";

                actions.Add(new TableAction
                {
                    ActionName = label,
                    ActionUrl = editUrl,
                    Type = "GET"
                });
            }

            // Payment pending from applicant
            if (wf is
                {
                    NeedsMyAction: true,
                    TaskType: 3,
                    ReceiptAwaitingVerification: false
                } &&
                !string.IsNullOrWhiteSpace(wf.PaymentPurpose))
            {
                actions.Add(new TableAction
                {
                    ActionName = "Pay",
                    ActionUrl =
                        $"/Payments/Pay?applicationId={applicationId}" +
                        $"&purpose={Uri.EscapeDataString(wf.PaymentPurpose)}",
                    Type = "GET"
                });
            }

            // Bank receipt verification
            if (wf?.CanVerifyReceipt == true)
            {
                actions.Add(new TableAction
                {
                    ActionName = "Verify BR",
                    ActionUrl = $"{viewUrl}#verifyReceipt",
                    Type = "GET"
                });
            }

            // Download issued certificate
            if (app.Licence is
                {
                    IsRenewalApplication: false,
                    IsAmendmentApplication: false,
                    CanDownload: true
                } issued)
            {
                actions.Add(new TableAction
                {
                    ActionName = "Download Certificate",
                    ActionUrl = $"/Certificates/Download/{issued.LicenceId}",
                    Type = "GET"
                });
            }

            return actions;
        }
        #endregion
    }
}
