using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ATOGRegistration.Application.DTOs;
using ATOGRegistration.Application.Helpers;
using ATOGRegistration.Http.Abstractions;
using ATOGRegistration.Shared.Models;
using ATOGRegistration.Web.Models;
using ATOGRegistration.Web.Services.Permission;

namespace ATOGRegistration.Web.Controllers
{
    /// <summary>
    /// Taking over an application filed by someone else (e.g. by another VLE): the application number, then the
    /// one-time code the applicant received. The API checks everything; this controller only relays.
    /// </summary>
    [Authorize]
    [RequirePermission(PlatformPermissions.TakeOverApplications)]
    public class HandoverController : Controller
    {
        private readonly IHttpService _httpService;

        public HandoverController(IHttpService httpService)
        {
            _httpService = httpService;
        }

        [HttpGet]
        public IActionResult Index() => View(new HandoverRequestDto());

        /// <summary>Sends the applicant the code and asks for it.</summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SendCode(HandoverRequestDto model)
        {
            if (!ModelState.IsValid)
                return View(nameof(Index), model);

            var response = await _httpService.PostAsync<ApiResponseDto<HandoverChallengeDto>>("api/application-handover/send-code", model);
            if (response is not { Success: true } || response.Data == null)
            {
                ModelState.AddModelError(string.Empty, response?.Message ?? "The code could not be sent.");
                return View(nameof(Index), model);
            }
            return View("Verify", new HandoverCodeViewModel { Challenge = response.Data, Form = new HandoverVerifyDto { HandoverId = response.Data.HandoverId } });
        }

        /// <summary>Checks the applicant's code; the application is then the VLE's.</summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Verify(HandoverVerifyDto model, string? applicationNumber, string? mobileMasked)
        {
            var challenge = new HandoverChallengeDto { HandoverId = model.HandoverId, ApplicationNumber = applicationNumber, MobileMasked = mobileMasked };
            if (!ModelState.IsValid)
                return View(new HandoverCodeViewModel { Challenge = challenge, Form = model });

            var response = await _httpService.PostAsync<ApiResponseDto<HandoverDoneDto>>("api/application-handover/verify", model);
            if (response is not { Success: true } || response.Data == null)
            {
                ModelState.AddModelError(string.Empty, response?.Message ?? "The code could not be checked.");
                return View(new HandoverCodeViewModel { Challenge = challenge, Form = new HandoverVerifyDto { HandoverId = model.HandoverId } });
            }

            TempData["Type"] = "success";
            TempData["Message"] = $"Application {response.Data.ApplicationNumber} is now yours. Open it to correct, pay and submit it.";
            return Redirect("/Applications/Index");
        }
    }
}
