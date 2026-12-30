using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using ATOGRegistration.Application.Helpers;
using ATOGRegistration.CMS.Interfaces;
using ATOGRegistration.CMS.Models;
using ATOGRegistration.Shared.Models;

namespace ATOGRegistration.Api.Controllers.CMS
{
    [ApiController]
    [Route("api/website-policies")]
    public class WebsitePoliciesController : ControllerBase
    {
        private readonly IWebsitePolicyService _policies;
        public WebsitePoliciesController(IWebsitePolicyService policies) => _policies = policies;

        [AllowAnonymous]
        [HttpGet("published")]
        public async Task<IActionResult> Published(CancellationToken cancellationToken)
        {
            return Ok(ApiResponseDto<IReadOnlyList<PublishedPolicyDto>>.Ok(await _policies.GetPublishedAsync(cancellationToken)));
        }

        [Authorize(Roles = AppRoles.SuperAdmin)]
        [HttpGet]
        [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
        public async Task<IActionResult> List(CancellationToken cancellationToken)
        {
            return Ok(ApiResponseDto<IReadOnlyList<PolicyListItemDto>>.Ok(await _policies.GetAllAsync(cancellationToken)));
        }

        [Authorize(Roles = AppRoles.SuperAdmin)]
        [HttpPost]
        public async Task<IActionResult> Create(SavePolicyDraftRequest request, CancellationToken cancellationToken)
        {
            try
            {
                var draft = await _policies.CreateDraftAsync(request, SsoClaims.UserId(User) ?? string.Empty, cancellationToken);
                return Ok(ApiResponseDto<PolicyDraftDto>.Ok(draft));
            }
            catch (ArgumentException ex) { return BadRequest(ApiResponseDto<object>.Error(ex.Message)); }
        }

        [Authorize(Roles = AppRoles.SuperAdmin)]
        [HttpGet("{key}/draft")]
        [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
        public async Task<IActionResult> Draft(string key, CancellationToken cancellationToken)
        {
            try
            {
                var draft = await _policies.GetDraftAsync(key, cancellationToken);
                return Ok(ApiResponseDto<PolicyDraftDto>.Ok(draft));
            }
            catch (ArgumentException ex) { return BadRequest(ApiResponseDto<object>.Error(ex.Message)); }
        }

        [Authorize(Roles = AppRoles.SuperAdmin)]
        [HttpPost("{key}/draft")]
        public async Task<IActionResult> Save(string key, SavePolicyDraftRequest request, CancellationToken cancellationToken)
        {
            try
            {
                var actor = SsoClaims.UserId(User) ?? string.Empty;
                var result = await _policies.SaveDraftAsync(key, request, actor, cancellationToken);
                return Ok(ApiResponseDto<PolicyDraftDto>.Ok(result));
            }
            catch (ArgumentException ex) { return BadRequest(ApiResponseDto<object>.Error(ex.Message)); }
            catch (DbUpdateConcurrencyException) { return Conflict(ApiResponseDto<object>.Error("This policy changed. Reload it before saving.")); }
            catch (DbUpdateException ex) when (ex.InnerException is SqlException { Number: 2601 or 2627 })
            {
                return Conflict(ApiResponseDto<object>.Error("This policy was created by another editor. Reload it before saving."));
            }
        }

        [Authorize(Roles = AppRoles.SuperAdmin)]
        [HttpPost("{key}/publish")]
        public async Task<IActionResult> Publish(string key, PublishPolicyRequest request, CancellationToken cancellationToken)
        {
            try
            {
                var actor = SsoClaims.UserId(User) ?? string.Empty;
                await _policies.PublishAsync(key, request.Version, actor, cancellationToken);
                return Ok(ApiResponseDto<object>.Ok(null, "Policy published."));
            }
            catch (ArgumentException ex) { return BadRequest(ApiResponseDto<object>.Error(ex.Message)); }
            catch (KeyNotFoundException ex) { return NotFound(ApiResponseDto<object>.Error(ex.Message)); }
            catch (DbUpdateConcurrencyException) { return Conflict(ApiResponseDto<object>.Error("This policy changed. Reload it before publishing.")); }
        }

        [Authorize(Roles = AppRoles.SuperAdmin)]
        [HttpPost("{key}/delete")]
        public async Task<IActionResult> Delete(string key, PublishPolicyRequest request, CancellationToken cancellationToken)
        {
            try
            {
                await _policies.DeleteAsync(key, request.Version, cancellationToken);
                return Ok(ApiResponseDto<object>.Ok(null, "Policy deleted."));
            }
            catch (ArgumentException ex) { return BadRequest(ApiResponseDto<object>.Error(ex.Message)); }
            catch (KeyNotFoundException ex) { return NotFound(ApiResponseDto<object>.Error(ex.Message)); }
            catch (DbUpdateConcurrencyException) { return Conflict(ApiResponseDto<object>.Error("This policy changed. Reload the list before deleting.")); }
        }
    }
}
