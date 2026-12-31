using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ATOGRegistration.Application.DTOs;
using ATOGRegistration.Application.Helpers;
using ATOGRegistration.Domain.Entities;
using ATOGRegistration.Http.Abstractions;
using ATOGRegistration.Shared.Models;
using ATOGRegistration.Web.Services.Permission;

namespace ATOGRegistration.Web.Areas.Admin.Controllers
{
    /// <summary>
    /// Approver signatures: an administrator uploads, replaces or removes the signature and rubber stamp of any officer,
    /// printed on the certificates that officer finally approves (templates: final_approval.signature / .stamp).
    /// </summary>
    [Authorize]
    [RequirePermission(PlatformPermissions.ManageApproverSignatures)]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public class ApproverSignaturesController : AdminBaseController
    {
        private const long MaxImageBytes = 512 * 1024;

        private readonly IHttpService _httpService;

        public ApproverSignaturesController(IHttpService httpService)
        {
            _httpService = httpService;
        }

        [HttpGet]
        public async Task<IActionResult> Index(string? search, string? role, int pageNumber = 1)
        {
            var response = await _httpService.GetAsync<ApiResponseDto<ApproverSignaturePageDto>>("api/approver-signatures" + QueryString.Create(new Dictionary<string, string?>
            {
                ["search"] = search,
                ["role"] = role,
                ["pageNumber"] = pageNumber.ToString()
            }));
            if (response is not { Success: true })
                ViewData["LoadError"] = response?.Message ?? "The officers could not be listed.";
            ViewData["Search"] = search;
            ViewData["Role"] = role;
            return View(response?.Data ?? new ApproverSignaturePageDto());
        }

        [HttpGet]
        public async Task<IActionResult> Edit(string userId)
        {
            var response = await _httpService.GetAsync<ApiResponseDto<ApproverSignatureDto>>($"api/approver-signatures/user?userId={Uri.EscapeDataString(userId ?? string.Empty)}");
            if (response is { Success: true, Data: { } officer })
                return View(officer);
            TempData["SignatureError"] = response?.Message ?? "The officer was not found.";
            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Save(string userId, UserSignatureKind kind, IFormFile? image)
        {
            if (!ModelState.IsValid || image is not { Length: > 0 })
                return Back(userId, false, "Choose an image.");
            if (image.Length > MaxImageBytes)
                return Back(userId, false, "The image must be at most 512 KB.");

            using var stream = new MemoryStream();
            await image.CopyToAsync(stream);
            var response = await _httpService.PostAsync<ApiResponseDto<bool>>("api/approver-signatures/save",
                new SaveSignatureDto { UserId = userId, Kind = kind, ImageBase64 = Convert.ToBase64String(stream.ToArray()) });
            return Back(userId, response is { Success: true }, response?.Message ?? "The image could not be saved.");
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Remove(string userId, UserSignatureKind kind)
        {
            if (!ModelState.IsValid)
                return Back(userId, false, "Choose the image to remove.");
            var response = await _httpService.PostAsync<ApiResponseDto<bool>>("api/approver-signatures/remove", new RemoveSignatureDto { UserId = userId, Kind = kind });
            return Back(userId, response is { Success: true }, response?.Message ?? "The image could not be removed.");
        }

        private IActionResult Back(string userId, bool success, string message)
        {
            TempData[success ? "SignatureSaved" : "SignatureError"] = message;
            return RedirectToAction(nameof(Edit), new { userId });
        }
    }
}
