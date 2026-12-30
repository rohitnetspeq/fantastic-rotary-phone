using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ATOGRegistration.Application.DTOs;
using ATOGRegistration.Http.Abstractions;
using ATOGRegistration.Shared.Models;

namespace ATOGRegistration.Web.Controllers
{
    /// <summary>
    /// The VLE service fee paid from the CSC wallet: the fee page, the hand-over to CSC's wallet, the wallet's answer,
    /// the result, and the register of CSC payments. The API decides what is due and verifies CSC's signature; this
    /// controller only relays.
    /// </summary>
    [Authorize]
    public class CscController : Controller
    {
        private readonly IHttpService _httpService;

        public CscController(IHttpService httpService)
        {
            _httpService = httpService;
        }

        /// <summary>The VLE's fee of the application and the "Pay from CSC wallet" button; returnTo is the page to go back to.</summary>
        [HttpGet]
        public async Task<IActionResult> Pay(string applicationId, string? returnTo)
        {
            var back = LocalUrl(returnTo) ?? "/Applications/Index";
            var response = await _httpService.GetAsync<ApiResponseDto<CscGateDto?>>($"api/csc/fee/{Uri.EscapeDataString(applicationId ?? string.Empty)}");
            if (response is not { Success: true })
            {
                TempData["Error"] = response?.Message ?? "The VLE service fee could not be loaded.";
                return Redirect(back);
            }
            if (response.Data is not { } fee || (!fee.Required && !fee.Paid))
            {
                return Redirect(back);
            }

            ViewData["ApplicationId"] = applicationId;
            ViewData["ReturnTo"] = back;
            return View(fee);
        }

        /// <summary>Creates the wallet payment and sends the browser on to CSC's payment page.</summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Start(CscPayFormDto model)
        {
            if (!ModelState.IsValid)
            {
                TempData["Error"] = "The payment request is not valid.";
                return Redirect("/Applications/Index");
            }

            var response = await _httpService.PostAsync<ApiResponseDto<CscCheckoutViewDto>>("api/csc/start", new CscStartDto
            {
                SubjectId = model.ApplicationId,
                ContinueUrl = LocalUrl(model.ReturnTo),
                ReturnUrl = Url.Action(nameof(Callback), "Csc", null, Request.Scheme)
            });
            if (response is not { Success: true } || response.Data == null)
            {
                TempData["Error"] = response?.Message ?? "The CSC wallet payment could not be started.";
                return RedirectToAction(nameof(Pay), new { applicationId = model.ApplicationId, returnTo = model.ReturnTo });
            }

            var checkout = response.Data;
            return View("~/Views/Payments/Checkout.cshtml", new PaymentCheckoutDto
            {
                TransactionId = checkout.PaymentId,
                OrderId = checkout.MerchantTxn,
                Amount = checkout.Amount,
                Mode = "post",
                Url = checkout.Url,
                Fields = checkout.Fields
            });
        }

        /// <summary>
        /// The CSC wallet sends the VLE back here (a POST from CSC's site, so the sign-in cookie may be missing). The
        /// message is relayed to the API, which applies it only when CSC's signature checks out.
        /// </summary>
        [AllowAnonymous]
        [IgnoreAntiforgeryToken]
        [HttpPost]
        public async Task<IActionResult> Callback()
        {
            var message = Request.HasFormContentType ? (await Request.ReadFormAsync())["bridgeResponseMessage"].ToString() : null;
            var response = string.IsNullOrWhiteSpace(message)
                ? null
                : await _httpService.PostAsync<ApiResponseDto<CscCallbackResultDto>>("api/csc/callback", new CscCallbackDto { Message = message });

            if (response is not { Success: true } || response.Data == null)
            {
                TempData["Error"] = response?.Message ?? "The CSC wallet's answer could not be read. If money was taken, check the payment again later.";
                return Redirect("/Applications/Index");
            }
            // A GET back to our own site carries the sign-in cookie again
            return RedirectToAction(nameof(Result), new { id = response.Data.PaymentId });
        }

        [HttpGet]
        public async Task<IActionResult> Result(Guid id)
        {
            var response = await _httpService.GetAsync<ApiResponseDto<CscPaymentViewDto>>($"api/csc/payments/{id}");
            if (response is not { Success: true } || response.Data == null)
            {
                TempData["Error"] = response?.Message ?? "The payment could not be found.";
                return Redirect("/Applications/Index");
            }
            ViewData["ContinueUrl"] = LocalUrl(response.Data.ContinueUrl) ?? "/Applications/Index";
            return View(response.Data);
        }

        /// <summary>"Check again": asks CSC Bridge for a payment awaiting CSC's answer.</summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Refresh(CscRefreshFormDto model)
        {
            if (!ModelState.IsValid)
            {
                TempData["Error"] = "The payment could not be found.";
                return Redirect("/Applications/Index");
            }
            var response = await _httpService.PostAsync<ApiResponseDto<CscPaymentViewDto>>($"api/csc/payments/{model.Id}/refresh", new { });
            if (response is not { Success: true })
                TempData["Error"] = response?.Message ?? "CSC could not be asked now. Please try again later.";
            return RedirectToAction(nameof(Result), new { id = model.Id });
        }

        /// <summary>The register of VLE service fee payments: administrators see all, a VLE their own.</summary>
        [HttpGet]
        public IActionResult Payments() => View();

        /// <summary>A page of the register (Csc/Payments, AJAX).</summary>
        [HttpGet]
        public async Task<IActionResult> PaymentList(string? search, int? status, string? from, string? to, int page = 1)
        {
            var query = new List<string> { "page=" + Math.Max(1, page), "pageSize=25" };
            if (!string.IsNullOrWhiteSpace(search)) query.Add("search=" + Uri.EscapeDataString(search.Trim()));
            if (status is >= 1 and <= 3) query.Add("status=" + status);
            if (DateTime.TryParse(from, out var f)) query.Add("from=" + f.ToString("yyyy-MM-dd"));
            if (DateTime.TryParse(to, out var t)) query.Add("to=" + t.ToString("yyyy-MM-dd"));

            var response = await _httpService.GetAsync<ApiResponseDto<CscPaymentPageDto>>("api/csc/payments?" + string.Join("&", query));
            if (response is not { Success: true } || response.Data == null)
                return Content($"<div class=\"alert alert-danger\">{System.Net.WebUtility.HtmlEncode(response?.Message ?? "The payments could not be loaded.")}</div>", "text/html");
            return PartialView("_pvCscPaymentList", response.Data);
        }

        /// <summary>Every answer CSC gave about a payment (administrators; AJAX).</summary>
        [HttpGet]
        public async Task<IActionResult> PaymentLogs(Guid id)
        {
            var response = await _httpService.GetAsync<ApiResponseDto<List<CscPaymentLogViewDto>>>($"api/csc/payments/{id}/logs");
            return PartialView("_pvCscPaymentLogs", response is { Success: true, Data: not null } ? response.Data : new List<CscPaymentLogViewDto>());
        }

        /// <summary>Only a path on this site is a place to send the VLE back to.</summary>
        private static string? LocalUrl(string? url) =>
            !string.IsNullOrWhiteSpace(url) && url.StartsWith('/') && !url.StartsWith("//") && !url.StartsWith("/\\") ? url : null;
    }
}
