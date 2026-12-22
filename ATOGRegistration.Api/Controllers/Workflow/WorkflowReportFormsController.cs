using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ATOGRegistration.Application.DTOs;
using ATOGRegistration.Application.Interfaces;
using ATOGRegistration.Shared.Models;

namespace ATOGRegistration.Api.Controllers.Workflow
{
    /// <summary>
    /// Report forms officers fill at workflow steps and the roles mapped to fill them (Admin → Workflows → Report forms).
    /// Permission: Workflow.Manage (printing with a form's template: Applications.Read).
    /// </summary>
    [Route("api/workflow/report-forms")]
    [Authorize]
    public class WorkflowReportFormsController : WorkflowControllerBase
    {
        private readonly IReportFormService _reportForms;

        public WorkflowReportFormsController(IReportFormService reportForms, IIPAddressService ipAddressService)
            : base(ipAddressService)
        {
            _reportForms = reportForms;
        }

        [HttpGet]
        public async Task<IActionResult> List() =>
            Ok(ApiResponseDto<IReadOnlyList<ReportFormDto>>.Ok(await _reportForms.ListAsync()));

        /// <summary>
        /// A saved report or application printed with its form's template: the site builds the names (answers, details…)
        /// and gets the HTML back. Permission: Applications.Read (whoever may print the form).
        /// </summary>
        [HttpPost("print/render")]
        public async Task<IActionResult> RenderPrint([FromBody] RenderPrintTemplateDto request)
        {
            if (!ModelState.IsValid)
                return BadRequest(ApiResponseDto<RenderedPrintTemplateDto>.Error("The request is not valid."));

            var result = await _reportForms.RenderPrintTemplateAsync(request);
            return result.IsSuccess
                ? Ok(ApiResponseDto<RenderedPrintTemplateDto>.Ok(result.Data!))
                : BadRequest(ApiResponseDto<RenderedPrintTemplateDto>.Error(result.Message ?? "The print template could not be filled in."));
        }

        [HttpPost("save")]
        public async Task<IActionResult> Save([FromBody] SaveReportFormDto request)
        {
            if (CurrentUserId == null)
                return Unauthenticated();
            if (!ModelState.IsValid)
                return BadRequest(ApiResponseDto<string>.Error("The request is not valid."));

            var result = await _reportForms.SaveAsync(request, CurrentUserId);
            return result.IsSuccess
                ? Ok(ApiResponseDto<string>.Ok(string.Empty, result.Message))
                : BadRequest(ApiResponseDto<string>.Error(result.Message ?? "The form could not be saved."));
        }
    }
}
