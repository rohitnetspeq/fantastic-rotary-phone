using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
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
    [Route("api/landing-sections")]
    public class LandingSectionsController : ControllerBase
    {
        private readonly ILandingSectionService _sections;
        private readonly ILandingAssetService? _assets;
        public LandingSectionsController(ILandingSectionService sections, ILandingAssetService? assets = null)
        {
            _sections = sections;
            _assets = assets;
        }

        [AllowAnonymous]
        [HttpGet("published")]
        public async Task<IActionResult> Published(CancellationToken cancellationToken) =>
            Ok(ApiResponseDto<IReadOnlyList<PublishedLandingSectionDto>>.Ok(await _sections.GetPublishedAsync(cancellationToken)));

        [Authorize(Roles = AppRoles.SuperAdmin)]
        [HttpGet]
        [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
        public async Task<IActionResult> List(CancellationToken cancellationToken)
        {
            try
            {
                return Ok(ApiResponseDto<IReadOnlyList<LandingSectionDto>>.Ok(await _sections.GetAllAsync(Actor(), cancellationToken)));
            }
            catch (ArgumentException ex) { return BadRequest(ApiResponseDto<object>.Error(ex.Message)); }
            catch (DbUpdateException ex) when (IsConflict(ex)) { return Conflict(ConflictResponse()); }
            catch (SqlException ex) when (ex.Number == 1205) { return Conflict(ConflictResponse()); }
        }

        [Authorize(Roles = AppRoles.SuperAdmin)]
        [HttpGet("{key}/draft")]
        [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
        public async Task<IActionResult> Draft(string key, CancellationToken cancellationToken)
        {
            try
            {
                var section = await _sections.GetDraftAsync(key, cancellationToken);
                return section == null ? NotFound(ApiResponseDto<object>.Error("Section not found.")) : Ok(ApiResponseDto<LandingSectionDto>.Ok(section));
            }
            catch (ArgumentException ex) { return BadRequest(ApiResponseDto<object>.Error(ex.Message)); }
        }

        [Authorize(Roles = AppRoles.SuperAdmin)]
        [HttpPost]
        public async Task<IActionResult> Create(SaveLandingSectionRequest request, CancellationToken cancellationToken)
        {
            try { return Ok(ApiResponseDto<LandingSectionDto>.Ok(await _sections.CreateAsync(request, Actor(), cancellationToken))); }
            catch (ArgumentException ex) { return BadRequest(ApiResponseDto<object>.Error(ex.Message)); }
            catch (DbUpdateException ex) when (IsConflict(ex)) { return Conflict(ConflictResponse()); }
            catch (SqlException ex) when (ex.Number == 1205) { return Conflict(ConflictResponse()); }
        }

        [Authorize(Roles = AppRoles.SuperAdmin)]
        [HttpPost("{key}/draft")]
        public async Task<IActionResult> Save(string key, SaveLandingSectionRequest request, CancellationToken cancellationToken)
        {
            try { return Ok(ApiResponseDto<LandingSectionDto>.Ok(await _sections.SaveAsync(key, request, Actor(), cancellationToken))); }
            catch (ArgumentException ex) { return BadRequest(ApiResponseDto<object>.Error(ex.Message)); }
            catch (KeyNotFoundException ex) { return NotFound(ApiResponseDto<object>.Error(ex.Message)); }
            catch (DbUpdateConcurrencyException) { return Conflict(ConflictResponse()); }
            catch (DbUpdateException ex) when (IsConflict(ex)) { return Conflict(ConflictResponse()); }
            catch (SqlException ex) when (ex.Number == 1205) { return Conflict(ConflictResponse()); }
        }

        [Authorize(Roles = AppRoles.SuperAdmin)]
        [HttpPost("{key}/assets")]
        [RequestSizeLimit(10 * 1024 * 1024 + 65536)]
        public async Task<IActionResult> UploadAsset(string key, IFormFile file, CancellationToken cancellationToken)
        {
            if (_assets == null) return StatusCode(503, ApiResponseDto<object>.Error("Landing asset storage is unavailable."));
            try
            {
                var asset = await _assets.UploadDraftAsync(key, file, Actor(), cancellationToken);
                return Ok(ApiResponseDto<LandingAssetUploadDto>.Ok(asset));
            }
            catch (ArgumentException ex) { return BadRequest(ApiResponseDto<object>.Error(ex.Message)); }
            catch (KeyNotFoundException ex) { return NotFound(ApiResponseDto<object>.Error(ex.Message)); }
        }

        [Authorize(Roles = AppRoles.SuperAdmin)]
        [HttpGet("{key}/assets/{assetKey}/info")]
        [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
        public async Task<IActionResult> DraftAssetInfo(string key, string assetKey, CancellationToken cancellationToken)
        {
            if (_assets == null) return StatusCode(503, ApiResponseDto<object>.Error("Landing asset storage is unavailable."));
            var asset = await _assets.GetDraftInfoAsync(key, assetKey, cancellationToken);
            return asset == null
                ? NotFound(ApiResponseDto<object>.Error("The draft attachment could not be found."))
                : Ok(ApiResponseDto<LandingAssetInfoDto>.Ok(asset));
        }

        [Authorize(Roles = AppRoles.SuperAdmin)]
        [HttpGet("{key}/assets/{assetKey}/file")]
        [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
        public async Task<IActionResult> DraftAssetFile(string key, string assetKey, CancellationToken cancellationToken)
        {
            if (_assets == null) return StatusCode(503);
            var asset = await _assets.GetDraftFileAsync(key, assetKey, cancellationToken);
            if (asset == null) return NotFound();
            Response.Headers["X-Content-Type-Options"] = "nosniff";
            return File(asset.Value.Content, asset.Value.ContentType, asset.Value.FileName);
        }

        [Authorize(Roles = AppRoles.SuperAdmin)]
        [HttpPost("{key}/publish")]
        public async Task<IActionResult> Publish(string key, LandingSectionVersionRequest request, CancellationToken cancellationToken)
        {
            try
            {
                await _sections.PublishAsync(key, request.Version, Actor(), cancellationToken);
                return Ok(ApiResponseDto<object>.Ok(null, "Section published."));
            }
            catch (InvalidOperationException ex) { return BadRequest(ApiResponseDto<object>.Error(ex.Message)); }
            catch (ArgumentException ex) { return BadRequest(ApiResponseDto<object>.Error(ex.Message)); }
            catch (KeyNotFoundException ex) { return NotFound(ApiResponseDto<object>.Error(ex.Message)); }
            catch (DbUpdateConcurrencyException) { return Conflict(ConflictResponse()); }
            catch (DbUpdateException ex) when (IsConflict(ex)) { return Conflict(ConflictResponse()); }
            catch (SqlException ex) when (ex.Number == 1205) { return Conflict(ConflictResponse()); }
        }

        [Authorize(Roles = AppRoles.SuperAdmin)]
        [HttpPost("{key}/delete")]
        public async Task<IActionResult> Delete(string key, LandingSectionVersionRequest request, CancellationToken cancellationToken)
        {
            try
            {
                await _sections.DeleteAsync(key, request.Version, cancellationToken);
                return Ok(ApiResponseDto<object>.Ok(null, "Section deleted."));
            }
            catch (ArgumentException ex) { return BadRequest(ApiResponseDto<object>.Error(ex.Message)); }
            catch (KeyNotFoundException ex) { return NotFound(ApiResponseDto<object>.Error(ex.Message)); }
            catch (DbUpdateConcurrencyException) { return Conflict(ConflictResponse()); }
            catch (DbUpdateException ex) when (IsConflict(ex)) { return Conflict(ConflictResponse()); }
            catch (SqlException ex) when (ex.Number == 1205) { return Conflict(ConflictResponse()); }
        }

        [AllowAnonymous]
        [HttpGet("/api/landing-assets/{key}")]
        [ResponseCache(Duration = 300, Location = ResponseCacheLocation.Any)]
        public async Task<IActionResult> DownloadAsset(string key, CancellationToken cancellationToken)
        {
            if (_assets == null) return NotFound();
            var asset = await _assets.GetPublishedAsync(key, cancellationToken);
            if (asset == null) return NotFound();
            return File(asset.Value.Content, asset.Value.ContentType, asset.Value.FileName);
        }

        private string Actor() => SsoClaims.UserId(User) ?? string.Empty;
        private static bool IsConflict(DbUpdateException ex) => ex.InnerException is SqlException { Number: 1205 or 2601 or 2627 };
        private static ApiResponseDto<object> ConflictResponse() => ApiResponseDto<object>.Error("The section changed or another operation is in progress. Reload and retry.");
    }

    public sealed class LandingSectionVersionRequest
    {
        [Required]
        public string Version { get; set; } = string.Empty;
    }
}
