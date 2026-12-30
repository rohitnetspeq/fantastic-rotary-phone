using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ATOGRegistration.Application.DTOs;
using ATOGRegistration.Http.Abstractions;
using ATOGRegistration.Shared.Models;
using System.Text.Json;

namespace ATOGRegistration.Web.Areas.Admin.Controllers
{
    /// <summary>
    /// Payment settings page (merchant accounts, fee lines, transactions). The account and fee dialogs are partial
    /// forms with unobtrusive validation (GET form, POST form → ModelState → API); the lists are AJAX relays to
    /// /api/payments/admin/*, passed through as-is.
    /// </summary>
    [Authorize]
    public class PaymentSettingsController : AdminBaseController
    {
        private readonly IHttpService _httpService;

        public PaymentSettingsController(IHttpService httpService)
        {
            _httpService = httpService;
        }

        public IActionResult Index() => View();

        [HttpGet]
        public Task<IActionResult> Services() => RelayGet("api/workflow/services/list");

        [HttpGet]
        public Task<IActionResult> Districts() => RelayGet("api/workflow/directory/zones?level=1");

        [HttpGet]
        public Task<IActionResult> Merchants() => RelayGet("api/payments/admin/merchants");

        /// <summary>Gateway account dialog (partial form).</summary>
        [HttpGet]
        public async Task<IActionResult> MerchantForm(int? id)
        {
            var model = new PaymentMerchantFormDto();
            if (id != null)
            {
                var merchants = await _httpService.GetAsync<ApiResponseDto<List<PaymentMerchantFormDto>>>("api/payments/admin/merchants");
                var found = merchants?.Data?.FirstOrDefault(m => m.Id == id);
                if (found == null)
                    return Json(new { success = false, message = merchants?.Message ?? "The gateway account was not found." });
                model = found;
                // Ticked application types; codes that are not one are listed under "Other codes"
                var known = (await ServiceChoicesAsync(id)).Select(c => c.Code).ToHashSet(StringComparer.OrdinalIgnoreCase);
                model.OtherServiceCodes = string.Join(", ", model.ServiceCodes.Where(c => !known.Contains(c)));
                model.ServiceCodes = model.ServiceCodes.Where(known.Contains).ToList();
            }
            return await MerchantFormView(model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SaveMerchant(PaymentMerchantFormDto model)
        {
            var codes = model.ServiceCodes
                .Concat((model.OtherServiceCodes ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                .Select(c => c.Trim().ToUpperInvariant())
                .Where(c => c.Length > 0)
                .Distinct()
                .ToList();
            if (codes.Count == 0)
                ModelState.AddModelError(nameof(model.ServiceCodes), "Tick the application types whose fees are paid into this account.");
            // A new account without a code is named after its first application type
            model.ServiceCode = string.IsNullOrWhiteSpace(model.ServiceCode) ? codes.FirstOrDefault() : model.ServiceCode.Trim().ToUpperInvariant();

            if (ModelState.IsValid)
            {
                var result = await _httpService.PostAsync<ApiResponseDto<JsonElement>>(
                    "api/payments/admin/merchants/save" + (model.Id == null ? string.Empty : $"?id={model.Id}"),
                    new
                    {
                        model.ServiceCode, ServiceCodes = codes, model.DisplayName, model.Gateway, model.Environment, model.MerchantKey,
                        model.ClientId, model.Secret, model.WebhookSecret, model.EncryptionKey, model.ClearEncryptionKey,
                        model.SigningKeyId, model.EncryptionKeyId, model.ItemCode, model.IsActive, model.DefaultEmail, model.DefaultPhone,
                        model.ApiUrl, model.PaymentPageUrl, model.StatusApiUrl, model.ReturnBaseUrl, model.WebhookBaseUrl,
                        ApiConfig = model.Gateway == 10 ? model.ApiConfig : null
                    });
                if (result is { Success: true })
                    return Json(new { success = true, message = result.Message ?? "Gateway account saved." });
                ModelState.AddModelError(string.Empty, result?.Message ?? "The gateway account could not be saved.");
            }

            // Secrets are never sent back to the browser
            model.Secret = model.WebhookSecret = model.EncryptionKey = null;
            return await MerchantFormView(model);
        }

        private async Task<IActionResult> MerchantFormView(PaymentMerchantFormDto model)
        {
            ViewData["ServiceChoices"] = await ServiceChoicesAsync(model.Id);
            // The gateways' standard URLs per mode, as the URL inputs' placeholders
            var urls = await _httpService.GetAsync<JsonElement>("api/payments/admin/gateway-urls");
            ViewData["GatewayUrlDefaults"] = urls.ValueKind == JsonValueKind.Object && urls.TryGetProperty("data", out var data) ? data.GetRawText() : "[]";
            return PartialView("_pvMerchantForm", model);
        }

        /// <summary>
        /// The application types an account can collect for: each with its form's name, and the other account it already
        /// pays into (<paramref name="accountId"/> is the account being edited).
        /// </summary>
        private async Task<List<PaymentServiceChoiceDto>> ServiceChoicesAsync(int? accountId)
        {
            var services = await _httpService.GetAsync<JsonElement>("api/workflow/services/list");
            var forms = await _httpService.GetAsync<JsonElement>("api/workflow/lookups/forms");
            var merchants = await _httpService.GetAsync<JsonElement>("api/payments/admin/merchants");

            static IEnumerable<JsonElement> Items(JsonElement response) =>
                response.ValueKind == JsonValueKind.Object && response.TryGetProperty("data", out var data) && data.ValueKind == JsonValueKind.Array
                    ? data.EnumerateArray()
                    : Enumerable.Empty<JsonElement>();
            static string? Text(JsonElement item, string name) =>
                item.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

            var formNames = Items(forms)
                .Where(f => Text(f, "value") != null)
                .GroupBy(f => Text(f, "value")!, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => Text(g.First(), "text"), StringComparer.OrdinalIgnoreCase);
            var usedBy = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var merchant in Items(merchants))
            {
                if (merchant.TryGetProperty("id", out var id) && id.ValueKind == JsonValueKind.Number && id.GetInt32() == accountId)
                    continue;
                if (merchant.TryGetProperty("serviceCodes", out var codes) && codes.ValueKind == JsonValueKind.Array)
                {
                    foreach (var code in codes.EnumerateArray())
                        usedBy[code.GetString() ?? string.Empty] = Text(merchant, "displayName") ?? Text(merchant, "serviceCode") ?? "another account";
                }
            }

            return Items(services)
                .Select(s => new PaymentServiceChoiceDto
                {
                    Code = Text(s, "code") ?? string.Empty,
                    Name = Text(s, "name") ?? string.Empty,
                    FormName = Text(s, "formId") is { } formId && formNames.TryGetValue(formId, out var formName) ? formName : null,
                    OtherAccount = usedBy.TryGetValue(Text(s, "code") ?? string.Empty, out var other) ? other : null
                })
                .Where(c => c.Code.Length > 0)
                .OrderBy(c => c.Name)
                .ToList();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public Task<IActionResult> DeleteMerchant(int id) => RelayPost($"api/payments/admin/merchants/{id}/delete", new { });

        [HttpGet]
        public Task<IActionResult> Fees(string? serviceCode) =>
            RelayGet("api/payments/admin/fees" + (string.IsNullOrEmpty(serviceCode) ? string.Empty : "?serviceCode=" + Uri.EscapeDataString(serviceCode)));

        /// <summary>
        /// Fee line dialog (partial form) for a service. A new line may start as renewal-only (<paramref name="appliesTo"/>
        /// 2, from the Licences page) and with a purpose.
        /// </summary>
        [HttpGet]
        public async Task<IActionResult> FeeForm(int? id, string serviceCode, int? appliesTo, string? purpose)
        {
            var model = new PaymentFeeRuleFormDto
            {
                ServiceCode = serviceCode,
                AppliesTo = appliesTo is >= 0 and <= 2 ? appliesTo.Value : 0,
                Purpose = string.IsNullOrWhiteSpace(purpose) ? "payment" : purpose.Trim()
            };
            if (id != null)
            {
                var fees = await _httpService.GetAsync<ApiResponseDto<List<PaymentFeeRuleFormDto>>>(
                    "api/payments/admin/fees?serviceCode=" + Uri.EscapeDataString(serviceCode ?? string.Empty));
                var found = fees?.Data?.FirstOrDefault(f => f.Id == id);
                if (found == null)
                    return Json(new { success = false, message = fees?.Message ?? "The fee line was not found." });
                model = found;
            }
            return await FeeFormView(model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SaveFee(PaymentFeeRuleFormDto model)
        {
            if (ModelState.IsValid)
            {
                var result = await _httpService.PostAsync<ApiResponseDto<JsonElement>>(
                    "api/payments/admin/fees/save" + (model.Id == null ? string.Empty : $"?id={model.Id}"), model);
                if (result is { Success: true })
                    return Json(new { success = true, message = result.Message ?? "Fee line saved." });
                ModelState.AddModelError(string.Empty, result?.Message ?? "The fee line could not be saved.");
            }
            return await FeeFormView(model);
        }

        private async Task<IActionResult> FeeFormView(PaymentFeeRuleFormDto model)
        {
            var districts = await _httpService.GetAsync<ApiResponseDto<List<PaymentOptionDto>>>("api/workflow/directory/zones?level=1");
            ViewData["Districts"] = districts?.Data ?? new List<PaymentOptionDto>();
            return PartialView("_pvFeeForm", model);
        }

        // ------------------------------------------------------------------ payer details

        [HttpGet]
        public Task<IActionResult> PayerFields(string serviceCode) =>
            RelayGet("api/payments/admin/payer-fields?serviceCode=" + Uri.EscapeDataString(serviceCode ?? string.Empty));

        [HttpPost]
        [ValidateAntiForgeryToken]
        public Task<IActionResult> SavePayerFields([FromBody] JsonElement request) => RelayPost("api/payments/admin/payer-fields/save", request);

        // ------------------------------------------------------------------ fee stages

        [HttpGet]
        public Task<IActionResult> Stages(string? serviceCode) =>
            RelayGet("api/payments/admin/stages" + (string.IsNullOrEmpty(serviceCode) ? string.Empty : "?serviceCode=" + Uri.EscapeDataString(serviceCode)));

        /// <summary>Fee stage dialog (partial form) for a service.</summary>
        [HttpGet]
        public async Task<IActionResult> StageForm(int? id, string serviceCode)
        {
            var model = new PaymentCollectPointFormDto { ServiceCode = serviceCode };
            if (id != null)
            {
                var stages = await _httpService.GetAsync<ApiResponseDto<List<PaymentCollectPointFormDto>>>(
                    "api/payments/admin/stages?serviceCode=" + Uri.EscapeDataString(serviceCode ?? string.Empty));
                var found = stages?.Data?.FirstOrDefault(s => s.Id == id);
                if (found == null)
                    return Json(new { success = false, message = stages?.Message ?? "The fee stage was not found." });
                model = found;
            }
            return await StageFormView(model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SaveStage(PaymentCollectPointFormDto model)
        {
            if (ModelState.IsValid)
            {
                var result = await _httpService.PostAsync<ApiResponseDto<JsonElement>>(
                    "api/payments/admin/stages/save" + (model.Id == null ? string.Empty : $"?id={model.Id}"), model);
                if (result is { Success: true })
                    return Json(new { success = true, message = result.Message ?? "Fee stage saved." });
                ModelState.AddModelError(string.Empty, result?.Message ?? "The fee stage could not be saved.");
            }
            return await StageFormView(model);
        }

        private async Task<IActionResult> StageFormView(PaymentCollectPointFormDto model)
        {
            ViewData["StageOptions"] = await StageOptionsAsync(model.ServiceCode);
            return PartialView("_pvStageForm", model);
        }

        /// <summary>
        /// "submit" and the Applicant Action steps of the service's workflow (its latest version), offered as stages;
        /// any other key may be typed (pages with their own stages).
        /// </summary>
        private async Task<List<PaymentOptionDto>> StageOptionsAsync(string serviceCode)
        {
            var options = new List<PaymentOptionDto> { new() { Value = "submit", Text = "When the application is submitted" } };
            try
            {
                var services = await _httpService.GetAsync<JsonElement>("api/workflow/services/list");
                var workflowCode = services.ValueKind == JsonValueKind.Object && services.TryGetProperty("data", out var list) && list.ValueKind == JsonValueKind.Array
                    ? list.EnumerateArray()
                        .Where(s => s.TryGetProperty("code", out var code) && string.Equals(code.GetString(), serviceCode, StringComparison.OrdinalIgnoreCase))
                        .Select(s => s.TryGetProperty("workflowCode", out var wf) ? wf.GetString() : null)
                        .FirstOrDefault()
                    : null;
                if (string.IsNullOrEmpty(workflowCode))
                    return options;

                var versions = await _httpService.GetAsync<JsonElement>("api/workflow/definitions/versions/" + Uri.EscapeDataString(workflowCode));
                var latest = versions.ValueKind == JsonValueKind.Object && versions.TryGetProperty("data", out var items) && items.ValueKind == JsonValueKind.Array
                    ? items.EnumerateArray().OrderByDescending(v => v.TryGetProperty("version", out var n) ? n.GetInt32() : 0)
                        .Select(v => v.TryGetProperty("id", out var id) ? id.GetString() : null)
                        .FirstOrDefault()
                    : null;
                if (string.IsNullOrEmpty(latest))
                    return options;

                var definition = await _httpService.GetAsync<JsonElement>("api/workflow/definitions/" + Uri.EscapeDataString(latest));
                if (definition.ValueKind != JsonValueKind.Object || !definition.TryGetProperty("data", out var data)
                    || !data.TryGetProperty("definitionJson", out var json) || json.GetString() is not { Length: > 0 } text)
                    return options;

                using var graph = JsonDocument.Parse(text);
                if (graph.RootElement.TryGetProperty("nodes", out var nodes) && nodes.ValueKind == JsonValueKind.Array)
                {
                    foreach (var node in nodes.EnumerateArray())
                    {
                        if (node.TryGetProperty("type", out var type) && type.GetString() == "applicantAction"
                            && node.TryGetProperty("id", out var id) && id.GetString() is { Length: > 0 } nodeId)
                        {
                            var name = node.TryGetProperty("name", out var n) ? n.GetString() : null;
                            options.Add(new PaymentOptionDto { Value = nodeId, Text = "Step: " + (string.IsNullOrWhiteSpace(name) ? nodeId : name) });
                        }
                    }
                }
            }
            catch (Exception ex) when (ex is JsonException or InvalidOperationException or HttpRequestException)
            {
                // Suggestions only: the stage key can still be typed
            }
            return options;
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public Task<IActionResult> DeleteStage(int id) => RelayPost($"api/payments/admin/stages/{id}/delete", new { });

        [HttpPost]
        [ValidateAntiForgeryToken]
        public Task<IActionResult> DeleteFee(int id) => RelayPost($"api/payments/admin/fees/{id}/delete", new { });

        /// <summary>Works out a fee for sample data; <paramref name="renewalDaysLate"/> works it out as a renewal that late.</summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        public Task<IActionResult> PreviewFee([FromBody] JsonElement request, int? renewalDaysLate) =>
            RelayPost("api/payments/admin/fees/preview" + (renewalDaysLate == null ? string.Empty : $"?renewalDaysLate={renewalDaysLate}"), request);

        /// <summary>
        /// The questions of a form (names, titles, types, choices, the columns of row lists), offered while writing fee
        /// lines: <paramref name="formId"/> when given, otherwise the form linked to the service. Answers
        /// { success, data: questions, formId } (formId null: no form linked and none chosen).
        /// </summary>
        [HttpGet]
        public async Task<IActionResult> FormFields(string serviceCode, string? formId)
        {
            if (string.IsNullOrWhiteSpace(formId))
            {
                var services = await _httpService.GetAsync<JsonElement>("api/workflow/services/list");
                formId = services.ValueKind == JsonValueKind.Object && services.TryGetProperty("data", out var list) && list.ValueKind == JsonValueKind.Array
                    ? list.EnumerateArray()
                        .Where(s => s.TryGetProperty("code", out var code) && string.Equals(code.GetString(), serviceCode, StringComparison.OrdinalIgnoreCase))
                        .Select(s => s.TryGetProperty("formId", out var form) && form.ValueKind == JsonValueKind.String ? form.GetString() : null)
                        .FirstOrDefault()
                    : null;
            }
            if (string.IsNullOrWhiteSpace(formId))
                return Json(new { success = true, data = Array.Empty<object>(), formId = (string?)null });

            var fields = await _httpService.GetAsync<JsonElement>("api/workflow/lookups/forms/" + Uri.EscapeDataString(formId) + "/fields");
            var data = fields.ValueKind == JsonValueKind.Object && fields.TryGetProperty("data", out var items) ? items : default;
            return Json(new { success = data.ValueKind == JsonValueKind.Array, data = data.ValueKind == JsonValueKind.Array ? data : (object)Array.Empty<object>(), formId });
        }

        /// <summary>Application forms, to take the questions from when the service has no linked form.</summary>
        [HttpGet]
        public Task<IActionResult> Forms() => RelayGet("api/workflow/lookups/forms");

        /// <summary>Report forms officers fill at a step, for fee lines that read one.</summary>
        [HttpGet]
        public Task<IActionResult> StageForms() => RelayGet("api/workflow/lookups/stage-forms");

        [HttpPost]
        [ValidateAntiForgeryToken]
        public Task<IActionResult> Transactions([FromBody] JsonElement query) => RelayPost("api/payments/admin/transactions", query);

        [HttpPost]
        [ValidateAntiForgeryToken]
        public Task<IActionResult> Collections([FromBody] JsonElement query) => RelayPost("api/payments/admin/collections", query);

        [HttpPost]
        [ValidateAntiForgeryToken]
        public Task<IActionResult> RefreshTransaction(Guid id) => RelayPost($"api/payments/transactions/{id}/refresh", new { });

        [HttpPost]
        [ValidateAntiForgeryToken]
        public Task<IActionResult> RetryNotify(Guid id) => RelayPost($"api/payments/admin/transactions/{id}/notify", new { });

        /// <summary>Accepts or rejects (remarks) an uploaded bank receipt: { approve, remarks }.</summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        public Task<IActionResult> VerifyOffline(Guid id, [FromBody] JsonElement request) =>
            RelayPost($"api/payments/admin/transactions/{id}/verify", request);

        private async Task<IActionResult> RelayGet(string url) =>
            Relay(await _httpService.GetAsync<JsonElement>(url));

        /// <summary>Every POST relay checks ModelState (binding of the body and route values) before calling the API.</summary>
        private async Task<IActionResult> RelayPost(string url, object payload)
        {
            if (!ModelState.IsValid)
                return Json(new { success = false, message = FirstModelError() });
            return Relay(await _httpService.PostAsync<JsonElement>(url, payload));
        }

        private string FirstModelError() =>
            ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage).FirstOrDefault(m => !string.IsNullOrWhiteSpace(m))
            ?? "The request is not valid.";

        /// <summary>The API always answers with { success, message, data }; an empty body becomes a generic error.</summary>
        private IActionResult Relay(JsonElement response) =>
            response.ValueKind == JsonValueKind.Object
                ? Json(response)
                : Json(new { success = false, message = "No response from the server." });
    }
}
