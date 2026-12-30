using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ATOGRegistration.Application.DTOs;
using ATOGRegistration.Application.Interfaces;
using ATOGRegistration.Shared.Models;
using System.Security.Claims;

namespace ATOGRegistration.Api.Controllers
{
    /// <summary>
    /// Documents application types ask for (Admin → Configuration → Documents): rules per application type, and a preview
    /// of the upload questions the form gets (IFormDocumentChecklist).
    /// </summary>
    [ApiController]
    [Route("api/document-rules")]
    [Authorize]
    public class FormDocumentRulesController : ControllerBase
    {
        private readonly IFormDocumentChecklist _documents;

        public FormDocumentRulesController(IFormDocumentChecklist documents)
        {
            _documents = documents;
        }

        private string UserId => User.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty;

        [HttpGet]
        public async Task<IActionResult> List([FromQuery] string? serviceCode, CancellationToken cancellationToken) =>
            Ok(ApiResponseDto<IReadOnlyList<FormDocumentRuleDto>>.Ok(await _documents.ListRulesAsync(serviceCode, cancellationToken)));

        [HttpPost("save")]
        public async Task<IActionResult> Save([FromBody] FormDocumentRuleDto request, CancellationToken cancellationToken)
        {
            var result = await _documents.SaveRuleAsync(request, UserId, cancellationToken);
            return result.IsSuccess
                ? Ok(ApiResponseDto<FormDocumentRuleDto>.Ok(result.Data, result.Message))
                : BadRequest(ApiResponseDto<FormDocumentRuleDto>.Error(result.Message ?? "The rule could not be saved."));
        }

        [HttpPost("{id:int}/delete")]
        public async Task<IActionResult> Delete(int id, CancellationToken cancellationToken)
        {
            var result = await _documents.DeleteRuleAsync(id, cancellationToken);
            return result.IsSuccess
                ? Ok(ApiResponseDto<object>.Ok(null, result.Message))
                : BadRequest(ApiResponseDto<object>.Error(result.Message ?? "The rule could not be deleted."));
        }

        /// <summary>The upload questions and calculated values an application type's form gets now.</summary>
        [HttpGet("preview/{serviceCode}")]
        public async Task<IActionResult> Preview(string serviceCode, CancellationToken cancellationToken) =>
            Ok(ApiResponseDto<FormDocumentPreviewDto>.Ok(await _documents.PreviewAsync(serviceCode, cancellationToken)));
    }
}
