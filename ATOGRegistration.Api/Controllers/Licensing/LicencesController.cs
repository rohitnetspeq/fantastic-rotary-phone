using ATOGRegistration.Application.Helpers;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ATOGRegistration.Application.DTOs;
using ATOGRegistration.Application.Interfaces;
using ATOGRegistration.Licensing.Interfaces;
using ATOGRegistration.Licensing.Models.Dtos;
using ATOGRegistration.Shared.Models;
using System.Security.Claims;

namespace ATOGRegistration.Api.Controllers.Licensing
{
    /// <summary>
    /// Licences and certificates: the rules per service, the register, an application's licence, the holder's own
    /// licences and whether they can be renewed. Issuing happens from the workflow (LicenceWorkflowHandler) or a
    /// certificate page (issue: idempotent, returns the number to print).
    /// </summary>
    [Route("api/licences")]
    [ApiController]
    [Authorize]
    public class LicencesController : ControllerBase
    {
        private readonly ILicensingService _licensing;
        private readonly ILicenceRenewalService _renewals;
        private readonly ATOGRegistration.Infrastructure.Services.Licensing.LicenceDocumentService _documents;
        private readonly ATOGRegistration.Infrastructure.Services.Licensing.LicenceSnapshotBuilder _snapshots;
        private readonly IDocumentIssuingService _issued;
        private readonly ATOGRegistration.Infrastructure.Services.Licensing.LicenceDocumentIssuer _issuer;
        private readonly IAuthorizationService _authorization;

        public LicencesController(ILicensingService licensing, ILicenceRenewalService renewals,
            ATOGRegistration.Infrastructure.Services.Licensing.LicenceDocumentService documents, ATOGRegistration.Infrastructure.Services.Licensing.LicenceSnapshotBuilder snapshots,
            IDocumentIssuingService issued, ATOGRegistration.Infrastructure.Services.Licensing.LicenceDocumentIssuer issuer,
            IAuthorizationService authorization)
        {
            _licensing = licensing;
            _renewals = renewals;
            _documents = documents;
            _snapshots = snapshots;
            _issued = issued;
            _issuer = issuer;
            _authorization = authorization;
        }

        private string UserId => User.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty;
        /// <summary>Sees any licence document: holders of Licensing.Manage (the roles in Sso:SuperAdminRoles pass).</summary>
        private async Task<bool> IsAdminAsync() =>
            (await _authorization.AuthorizeAsync(User, ATOGRegistration.Infrastructure.Permissions.LicensingPermissionKeys.Manage)).Succeeded;

        // ------------------------------------------------------------------ rules (Licensing.Manage)

        [HttpGet("settings")]
        public async Task<IActionResult> Settings(CancellationToken cancellationToken) =>
            Ok(ApiResponseDto<IReadOnlyList<LicenceSettingsDto>>.Ok(await _licensing.ListSettingsAsync(cancellationToken)));

        [HttpPost("settings/save")]
        public async Task<IActionResult> SaveSettings([FromBody] LicenceSettingsDto request, CancellationToken cancellationToken) =>
            ToResponse(await _licensing.SaveSettingsAsync(request, UserId, cancellationToken));

        // ------------------------------------------------------------------ register (Licensing.Manage)

        [HttpPost("list")]
        public async Task<IActionResult> List([FromBody] LicenceQuery query, CancellationToken cancellationToken) =>
            Ok(ApiResponseDto<LicencePage>.Ok(await _licensing.ListAsync(query, cancellationToken)));

        /// <summary>Records the licence of an application now (a certificate page that prints the number first).</summary>
        [HttpPost("issue")]
        public async Task<IActionResult> Issue([FromBody] IssueLicenceRequest request, CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(request.SnapshotJson) && !string.IsNullOrWhiteSpace(request.SubjectId))
                request.SnapshotJson = await _snapshots.BuildAsync(request.SubjectId.Trim(), cancellationToken);
            var result = await _licensing.IssueAsync(request, UserId, cancellationToken);
            // The documents that go with the licence
            if (result.Success)
                await _issuer.IssueAsync(result.Data!.ServiceCode, result.Data.SubjectId, result.Data.SubjectNumber, result.Data.HolderUserId,
                    new[] { ATOGRegistration.Licensing.Models.Enums.LicenceIssueOn.WithLicence }, UserId, snapshotJson: request.SnapshotJson, cancellationToken: cancellationToken);
            return ToResponse(result);
        }

        /// <summary>Every version of a licence, oldest first (numbers, validity, carried values and their revisions).</summary>
        [HttpGet("{id:guid}/history")]
        public async Task<IActionResult> History(Guid id, CancellationToken cancellationToken) =>
            Ok(ApiResponseDto<IReadOnlyList<LicenceHistoryEntryDto>>.Ok(await _licensing.GetHistoryAsync(id, cancellationToken)));

        [HttpPost("{id:guid}/revoke")]
        public async Task<IActionResult> Revoke(Guid id, [FromBody] RevokeLicenceRequest request, CancellationToken cancellationToken) =>
            ToResponse(await _licensing.RevokeAsync(id, request.Reason ?? string.Empty, UserId, cancellationToken));

        // ------------------------------------------------------------------ holders (Applications.Read)

        /// <summary>The current user's licences, with whether each can be renewed today.</summary>
        [HttpGet("mine")]
        public async Task<IActionResult> Mine(CancellationToken cancellationToken) =>
            Ok(ApiResponseDto<LicencePage>.Ok(await _licensing.ListAsync(new LicenceQuery { HolderUserId = UserId, PageSize = 100 }, cancellationToken)));

        /// <summary>The licence issued for an application (data is null when none yet).</summary>
        [HttpGet("subject/{subjectId}")]
        public async Task<IActionResult> ForSubject(string subjectId, CancellationToken cancellationToken) =>
            Ok(ApiResponseDto<LicenceDto?>.Ok(await _licensing.GetForSubjectAsync(subjectId, cancellationToken)));

        /// <summary>
        /// The licence's document (PDF, rendered by the Web app from the service's partial view): for its holder, the
        /// officers who acted on the application or can act on it, and administrators.
        /// </summary>
        [HttpGet("{id:guid}/document")]
        public async Task<IActionResult> Document(Guid id, CancellationToken cancellationToken)
        {
            var result = await _documents.GetAsync(id, UserId, await IsAdminAsync(), cancellationToken);
            return result.IsSuccess
                ? Ok(ApiResponseDto<LicenceDocumentDto>.Ok(result.Data))
                : NotFound(ApiResponseDto<LicenceDocumentDto>.Error(result.Message ?? "The licence was not found."));
        }

        // ------------------------------------------------------------------ templates and documents (Licensing.Manage)

        [HttpGet("templates")]
        public async Task<IActionResult> Templates(CancellationToken cancellationToken) =>
            Ok(ApiResponseDto<IReadOnlyList<DocumentTemplateDto>>.Ok(await _issued.ListTemplatesAsync(cancellationToken)));

        [HttpPost("templates/save")]
        public async Task<IActionResult> SaveTemplate([FromBody] DocumentTemplateDto request, CancellationToken cancellationToken) =>
            ToResponse(await _issued.SaveTemplateAsync(request, UserId, cancellationToken));

        /// <summary>The template editor's preview (the unsaved body, with an application's details by its number).</summary>
        [HttpPost("templates/preview")]
        public async Task<IActionResult> PreviewTemplate([FromBody] TemplatePreviewRequestDto request, CancellationToken cancellationToken)
        {
            var result = await _documents.PreviewAsync(request, cancellationToken);
            return result.IsSuccess
                ? Ok(ApiResponseDto<LicenceDocumentDto>.Ok(result.Data))
                : BadRequest(ApiResponseDto<LicenceDocumentDto>.Error(result.Message ?? "The template could not be shown."));
        }

        [HttpGet("document-types")]
        public async Task<IActionResult> DocumentTypes([FromQuery] string? serviceCode, CancellationToken cancellationToken) =>
            Ok(ApiResponseDto<IReadOnlyList<DocumentTypeDto>>.Ok(await _issued.ListDocumentTypesAsync(serviceCode, cancellationToken)));

        [HttpPost("document-types/save")]
        public async Task<IActionResult> SaveDocumentType([FromBody] DocumentTypeDto request, CancellationToken cancellationToken) =>
            ToResponse(await _issued.SaveDocumentTypeAsync(request, UserId, cancellationToken));

        [HttpPost("documents/list")]
        public async Task<IActionResult> Documents([FromBody] DocumentQuery query, CancellationToken cancellationToken) =>
            Ok(ApiResponseDto<DocumentPage>.Ok(await _issued.ListAsync(query, cancellationToken)));

        [HttpPost("documents/{id:guid}/revoke")]
        public async Task<IActionResult> RevokeDocument(Guid id, [FromBody] RevokeLicenceRequest request, CancellationToken cancellationToken) =>
            ToResponse(await _issued.RevokeAsync(id, request.Reason ?? string.Empty, UserId, cancellationToken));

        /// <summary>An issued document to print: for its holder (when its type allows), officers of the application, admins.</summary>
        [HttpGet("documents/{id:guid}/document")]
        public async Task<IActionResult> IssuedDocument(Guid id, CancellationToken cancellationToken)
        {
            var result = await _documents.GetIssuedAsync(id, UserId, await IsAdminAsync(), cancellationToken);
            return result.IsSuccess
                ? Ok(ApiResponseDto<LicenceDocumentDto>.Ok(result.Data))
                : NotFound(ApiResponseDto<LicenceDocumentDto>.Error(result.Message ?? "The document was not found."));
        }

        /// <summary>The documents issued for an application (the holder sees those their type allows).</summary>
        [HttpGet("subject/{subjectId}/documents")]
        public async Task<IActionResult> SubjectDocuments(string subjectId, CancellationToken cancellationToken)
        {
            var isAdmin = await IsAdminAsync();
            var documents = (await _issued.ListForSubjectsAsync(new[] { subjectId }, cancellationToken))
                .Where(d => isAdmin || d.HolderUserId != UserId || d.ApplicantCanDownload)
                .ToList();
            return Ok(ApiResponseDto<IReadOnlyList<IssuedDocumentDto>>.Ok(documents));
        }

        [HttpGet("{id:guid}/renewal")]
        public async Task<IActionResult> Renewal(Guid id, CancellationToken cancellationToken) =>
            ToResponse(await _licensing.GetRenewalAsync(id, null, cancellationToken));

        /// <summary>
        /// The Renew button: the holder's renewal application, a draft of the same form prefilled from the licence's
        /// last application (or the renewal draft already started). Refused when it cannot be renewed today.
        /// </summary>
        [HttpPost("{id:guid}/renew")]
        public async Task<IActionResult> Renew(Guid id)
        {
            var result = await _renewals.StartAsync(id, UserId);
            return result.IsSuccess
                ? Ok(ApiResponseDto<RenewalApplicationDto>.Ok(result.Data, result.Message))
                : BadRequest(ApiResponseDto<RenewalApplicationDto>.Error(result.Message ?? "The renewal could not be started."));
        }

        /// <summary>Request change: the holder's change request of the licence (a draft of the same form, prefilled), or the one started.</summary>
        [HttpPost("{id:guid}/amend")]
        public async Task<IActionResult> Amend(Guid id)
        {
            var result = await _renewals.StartAmendmentAsync(id, UserId);
            return result.IsSuccess
                ? Ok(ApiResponseDto<RenewalApplicationDto>.Ok(result.Data, result.Message))
                : BadRequest(ApiResponseDto<RenewalApplicationDto>.Error(result.Message ?? "The change could not be started."));
        }

        /// <summary>Request extension: the holder's extension request of the licence (a draft of the same form, prefilled), or the one started.</summary>
        [HttpPost("{id:guid}/extend")]
        public async Task<IActionResult> Extend(Guid id)
        {
            var result = await _renewals.StartExtensionAsync(id, UserId);
            return result.IsSuccess
                ? Ok(ApiResponseDto<RenewalApplicationDto>.Ok(result.Data, result.Message))
                : BadRequest(ApiResponseDto<RenewalApplicationDto>.Error(result.Message ?? "The extension could not be started."));
        }

        private IActionResult ToResponse<T>(LicensingResult<T> result) =>
            result.Success
                ? Ok(ApiResponseDto<T>.Ok(result.Data, result.Message))
                : result.ErrorCode == LicensingErrorCode.NotFound
                    ? NotFound(ApiResponseDto<T>.Error(result.Message ?? "Not found."))
                    : BadRequest(ApiResponseDto<T>.Error(result.Message ?? "The request could not be completed."));
    }

    public class RevokeLicenceRequest
    {
        public string? Reason { get; set; }
    }
}
