using ATOGRegistration.Application.DTOs;
using ATOGRegistration.Http.Abstractions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ATOGRegistration.Application.DTOs;
using ATOGRegistration.Http.Abstractions;
using ATOGRegistration.Shared.Models;

namespace ATOGRegistration.Web.Controllers
{
    /// <summary>
    /// Paying an application's fee: the fee page, the hand-over to the gateway, the gateway's return and the result.
    /// The API decides what is due and verifies every gateway message; this controller only relays.
    /// </summary>
    [Authorize]
    public class PaymentsController : Controller
    {
        private readonly IHttpService _httpService;
        private readonly ATOGRegistration.Web.Services.IWorkflowActionDialog _actionDialog;

        public PaymentsController(IHttpService httpService, ATOGRegistration.Web.Services.IWorkflowActionDialog actionDialog)
        {
            _httpService = httpService;
            _actionDialog = actionDialog;
        }

        /// <summary>
        /// The fee, its lines, earlier attempts and the Pay button. Any page can link here: applicationId is the
        /// record paid for, purpose the fee (default "payment"), serviceCode the account/fee when the page names it,
        /// returnTo the page to go back to, stage the fee stage paid for (Admin → Payments → Fee stages).
        /// </summary>
        [HttpGet]
        public async Task<IActionResult> Pay(string applicationId, string? purpose, string? serviceCode, string? returnTo, string? stage)
        {
            var response = await _httpService.GetAsync<ApiResponseDto<PaymentQuoteDto>>(QuoteUrl(applicationId, purpose, serviceCode, stage));
            var back = LocalUrl(returnTo) ?? "/Applications/Index";
            if (response is not { Success: true } || response.Data == null)
            {
                TempData["Error"] = response?.Message ?? "The fee could not be loaded.";
                return Redirect(back);
            }

            ViewData["ServiceCode"] = serviceCode;
            ViewData["ReturnTo"] = back;
            ViewData["Stage"] = response.Data.StageKey;
            return View(response.Data);
        }

        /// <summary>
        /// The fee the applicant pays before submitting this form now (fee stages), for payment-gate.js: formId for a
        /// form not saved yet, applicationId for a draft or the applicant's workflow step.
        /// </summary>
        [HttpGet]
        public async Task<IActionResult> Gate(string? formId, string? applicationId, string? stage)
        {
            var query = new List<string>();
            if (!string.IsNullOrWhiteSpace(formId)) query.Add("formId=" + Uri.EscapeDataString(formId));
            if (!string.IsNullOrWhiteSpace(applicationId)) query.Add("subjectId=" + Uri.EscapeDataString(applicationId));
            if (!string.IsNullOrWhiteSpace(stage)) query.Add("stage=" + Uri.EscapeDataString(stage));

            var response = await _httpService.GetAsync<ApiResponseDto<PaymentGateDto>>("api/payments/gate?" + string.Join("&", query));
            return response is { Success: true, Data: not null }
                ? Json(new { success = true, data = response.Data })
                : Json(new { success = false, message = response?.Message ?? "The fee could not be loaded." });
        }

        /// <summary>
        /// The applicant paid offline (payment-gate.js): the bank receipt, already uploaded with Files/Upload, is
        /// recorded for an officer to verify. The applicant may then submit; at a "Pay & submit" fee stage it is submitted now.
        /// </summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SubmitOffline([FromBody] PaymentOfflineRequestDto request)
        {
            if (!ModelState.IsValid)
                return Json(new { success = false, message = ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage).FirstOrDefault(m => !string.IsNullOrWhiteSpace(m)) ?? "Check the receipt details." });

            var response = await _httpService.PostAsync<ApiResponseDto<System.Text.Json.JsonElement>>("api/payments/offline", request);
            if (response is not { Success: true })
                return Json(new { success = false, message = response?.Message ?? "The bank receipt could not be saved." });

            // At a "Pay & submit" fee stage the receipt also submits the application
            var submitted = response.Data.ValueKind == System.Text.Json.JsonValueKind.Object
                && response.Data.TryGetProperty("submitted", out var flag) && flag.ValueKind == System.Text.Json.JsonValueKind.True;
            return Json(new { success = true, submitted, message = response.Message ?? "Your bank receipt has been sent for verification." });
        }

        /// <summary>
        /// The challan to pay the fee at the bank (payment-offline.js): the applicant's open one, or a new one. The
        /// challan page prints it.
        /// </summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> GenerateChallan([FromBody] PaymentChallanRequestDto request)
        {
            if (!ModelState.IsValid)
                return Json(new { success = false, message = ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage).FirstOrDefault(m => !string.IsNullOrWhiteSpace(m)) ?? "The challan request is not valid." });

            var response = await _httpService.PostAsync<ApiResponseDto<PaymentChallanDto>>("api/payments/challan", request);
            return response is { Success: true, Data: not null }
                ? Json(new { success = true, data = response.Data })
                : Json(new { success = false, message = response?.Message ?? "The challan could not be generated." });
        }

        /// <summary>
        /// Bank Receipts: fees paid at the bank waiting for this officer to accept or return the receipt (the
        /// application's workflow decides who verifies which).
        /// </summary>
        [HttpGet]
        public async Task<IActionResult> Receipts()
        {
            var response = await _httpService.GetAsync<ApiResponseDto<List<BankReceiptDeskItemDto>>>("api/payments/receipts");
            if (response is not { Success: true })
                ViewData["Error"] = response?.Message ?? "The bank receipts could not be loaded.";
            return View(response?.Data ?? new List<BankReceiptDeskItemDto>());
        }

        /// <summary>Saves the fee assessment of the step the officer acts at (workflow panel).</summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SaveAssessment([FromBody] FeeAssessmentSaveDto request)
        {
            if (!ModelState.IsValid)
                return Json(new { success = false, message = ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage).FirstOrDefault(m => !string.IsNullOrWhiteSpace(m)) ?? "Check the charges." });

            var response = await _httpService.PostAsync<ApiResponseDto<System.Text.Json.JsonElement>>("api/payments/assessment", request);
            return Json(new { success = response is { Success: true }, message = response?.Message ?? "The fee assessment could not be saved." });
        }

        /// <summary>Accepts or returns a receipt from Bank Receipts.</summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> VerifyReceipt(Guid id, [FromBody] BankReceiptVerifyDto request)
        {
            if (!ModelState.IsValid)
                return Json(new { success = false, message = ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage).FirstOrDefault(m => !string.IsNullOrWhiteSpace(m)) ?? "Check the remarks." });
            if (!request.Approve && string.IsNullOrWhiteSpace(request.Remarks))
                return Json(new { success = false, message = "Say why the bank receipt is not accepted." });

            var response = await _httpService.PostAsync<ApiResponseDto<System.Text.Json.JsonElement>>($"api/payments/receipts/{id}/verify", request);
            return Json(new { success = response is { Success: true }, message = response?.Message ?? "The bank receipt could not be verified." });
        }

        /// <summary>
        /// "Waive charges" dialog of a workflow button (Custom code → dialog form /Payments/WaiverForm?purpose=…): the
        /// standard dialog fields plus the fee's lines that can be waived (or are waived, to take back).
        /// </summary>
        [HttpGet]
        public async Task<IActionResult> WaiverForm(string subjectId, string actionKey, string? mode, string? formId, string? purpose, bool revoke = false)
        {
            var model = new FeeWaiverActionFormDto { SubjectId = subjectId, ActionKey = actionKey, Mode = mode ?? "action", FormId = formId, Purpose = purpose ?? "payment", Revoke = revoke };
            var error = await _actionDialog.DescribeAsync(model) ?? await LoadWaiverLinesAsync(model);
            return error == null ? PartialView("_pvWaiverForm", model) : Json(new { success = false, message = error });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SubmitWaiver(FeeWaiverActionFormDto model)
        {
            // What the action needs comes from the workflow, not from the posted form
            var error = await _actionDialog.DescribeAsync(model) ?? await LoadWaiverLinesAsync(model);
            if (error != null)
                return Json(new { success = false, message = error });

            _actionDialog.Validate(model, ModelState);
            if (model.RuleIds.Count == 0)
                ModelState.AddModelError(nameof(model.RuleIds), model.Revoke ? "Tick the waivers to take back." : "Tick the charges to waive.");
            if (!model.Revoke && string.IsNullOrWhiteSpace(model.Remarks))
                ModelState.AddModelError(nameof(model.Remarks), "Give the order reference or reason in the remarks.");
            if (ModelState.IsValid)
            {
                var result = await _actionDialog.SubmitAsync(model, "api/payments/waivers/action",
                    wf => new { workflow = wf, purpose = model.Purpose, ruleIds = model.RuleIds, revoke = model.Revoke });
                if (result is { Success: true })
                    return Json(new { success = true, message = result.Message ?? "Done." });
                ModelState.AddModelError(string.Empty, result?.Message ?? "The charges could not be waived.");
            }
            return PartialView("_pvWaiverForm", model);
        }

        /// <summary>The fee's lines for the dialog; null, or why it cannot be shown.</summary>
        private async Task<string?> LoadWaiverLinesAsync(FeeWaiverActionFormDto model)
        {
            var fee = await _httpService.GetAsync<ApiResponseDto<PaymentQuoteDto>>(
                $"api/payments/waivers/fee/{Uri.EscapeDataString(model.SubjectId)}?purpose={Uri.EscapeDataString(model.Purpose)}");
            if (fee is not { Success: true } || fee.Data == null)
                return fee?.Message ?? "The fee could not be loaded.";
            model.Lines = fee.Data.Lines.Where(l => l.CanBeWaived && l.RuleId != null && (model.Revoke ? l.WaivedAmount != null : l.WaivedAmount == null)).ToList();
            model.Total = fee.Data.Total;
            return model.Lines.Count == 0
                ? model.Revoke ? "No charge of this fee is waived." : "No charge of this fee can be waived now."
                : null;
        }

        /// <summary>The challan to print (bank copy and applicant copy).</summary>
        [HttpGet]
        public async Task<IActionResult> Challan(Guid id)
        {
            var response = await _httpService.GetAsync<ApiResponseDto<PaymentChallanDto>>($"api/payments/challans/{id}");
            if (response is not { Success: true } || response.Data == null)
            {
                TempData["Error"] = response?.Message ?? "The challan could not be found.";
                return Redirect("/Applications/Index");
            }
            return View(response.Data);
        }

        /// <summary>The payment box of _PaymentPanel (partial): fee, status and Pay button; empty when no fee is set up.</summary>
        [HttpGet]
        public async Task<IActionResult> Panel(string applicationId, string? purpose, string? serviceCode, string? returnTo, string? label)
        {
            var response = await _httpService.GetAsync<ApiResponseDto<PaymentQuoteDto>>(QuoteUrl(applicationId, purpose, serviceCode));
            var quote = response?.Data;
            if (response is not { Success: true } || quote == null || (quote.Lines.Count == 0 && quote.Paid == null))
                return Content(string.Empty);

            ViewData["PayUrl"] = Url.Action(nameof(Pay), new { applicationId, purpose = quote.Purpose, serviceCode, returnTo = LocalUrl(returnTo) });
            ViewData["Label"] = string.IsNullOrWhiteSpace(label) ? "Fee" : label;
            return PartialView("_pvPaymentPanel", quote);
        }

        /// <summary>Creates the payment and sends the browser on to the gateway.</summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Start(PaymentStartFormDto model)
        {
            var (applicationId, purpose, serviceCode, returnTo, stage) = (model.ApplicationId, model.Purpose, model.ServiceCode, model.ReturnTo, model.Stage);
            if (!ModelState.IsValid)
            {
                TempData["Error"] = "The payment request is not valid.";
                return string.IsNullOrEmpty(applicationId)
                    ? Redirect("/Applications/Index")
                    : RedirectToAction(nameof(Pay), new { applicationId, purpose, serviceCode, returnTo, stage });
            }

            var returnUrl = Url.Action(nameof(Return), "Payments", new { id = "__ID__" }, Request.Scheme)!.Replace("__ID__", "{id}");
            var response = await _httpService.PostAsync<ApiResponseDto<PaymentCheckoutDto>>("api/payments/initiate", new PaymentInitiateDto
            {
                SubjectId = applicationId,
                Purpose = purpose ?? "payment",
                ServiceCode = string.IsNullOrWhiteSpace(serviceCode) ? null : serviceCode,
                ContinueUrl = LocalUrl(returnTo),
                StageKey = string.IsNullOrWhiteSpace(stage) ? null : stage,
                ReturnUrl = returnUrl,
                ClientIp = HttpContext.Connection.RemoteIpAddress?.MapToIPv4().ToString(),
                UserAgent = Request.Headers.UserAgent.ToString()
            });

            if (response is not { Success: true } || response.Data == null)
            {
                TempData["Error"] = response?.Message ?? "The payment could not be started.";
                return RedirectToAction(nameof(Pay), new { applicationId, purpose, serviceCode, returnTo, stage });
            }

            var checkout = response.Data;
            return checkout.Mode == "redirect" && Uri.TryCreate(checkout.Url, UriKind.Absolute, out var target) && target.Scheme == "https"
                ? Redirect(checkout.Url)
                : View("Checkout", checkout);
        }

        /// <summary>
        /// The gateway sends the payer back here (POST from the gateway's site, so the sign-in cookie may be missing).
        /// The fields are relayed to the API, which verifies them; nothing here is trusted.
        /// </summary>
        [AllowAnonymous]
        [IgnoreAntiforgeryToken]
        [HttpGet, HttpPost]
        public async Task<IActionResult> Return(Guid id)
        {
            var message = new PaymentGatewayMessageDto();
            foreach (var pair in Request.Query)
                message.Fields[pair.Key] = pair.Value.ToString();
            if (Request.HasFormContentType)
            {
                foreach (var pair in await Request.ReadFormAsync())
                    message.Fields[pair.Key] = pair.Value.ToString();
            }

            await _httpService.PostAsync<ApiResponseDto<PaymentTransactionDto>>($"api/payments/return/{id}", message);

            // A GET back to our own site carries the sign-in cookie again
            return RedirectToAction(nameof(Result), new { id });
        }

        [HttpGet]
        public async Task<IActionResult> Result(Guid id)
        {
            var response = await _httpService.GetAsync<ApiResponseDto<PaymentTransactionDto>>($"api/payments/transactions/{id}");
            if (response is not { Success: true } || response.Data == null)
            {
                TempData["Error"] = response?.Message ?? "The payment could not be found.";
                return Redirect("/Applications/Index");
            }
            ViewData["ContinueUrl"] = LocalUrl(response.Data.ContinueUrl) ?? "/Applications/Index";
            return View(response.Data);
        }

        /// <summary>"Check again" on a payment awaiting confirmation.</summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Refresh(Guid id)
        {
            if (!ModelState.IsValid || id == Guid.Empty)
            {
                TempData["Error"] = "The payment could not be found.";
                return Redirect("/Applications/Index");
            }

            var response = await _httpService.PostAsync<ApiResponseDto<PaymentTransactionDto>>($"api/payments/transactions/{id}/refresh", new { });
            if (response is not { Success: true })
                TempData["Error"] = response?.Message ?? "The gateway could not be asked right now. Please try again later.";
            return RedirectToAction(nameof(Result), new { id });
        }

        private static string QuoteUrl(string applicationId, string? purpose, string? serviceCode, string? stage = null) =>
            $"api/payments/quote/{Uri.EscapeDataString(applicationId)}?purpose={Uri.EscapeDataString(purpose ?? "payment")}"
            + (string.IsNullOrWhiteSpace(serviceCode) ? string.Empty : "&serviceCode=" + Uri.EscapeDataString(serviceCode))
            + (string.IsNullOrWhiteSpace(stage) ? string.Empty : "&stage=" + Uri.EscapeDataString(stage));

        /// <summary>Only pages of this site are returned to.</summary>
        private string? LocalUrl(string? url) => !string.IsNullOrEmpty(url) && Url.IsLocalUrl(url) ? url : null;
    }
}
