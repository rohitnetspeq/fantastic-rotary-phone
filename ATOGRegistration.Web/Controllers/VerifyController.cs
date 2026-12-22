using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ATOGRegistration.Http.Abstractions;
using ATOGRegistration.Shared.Models;
using System.Text.Json;

namespace ATOGRegistration.Web.Controllers
{
    /// <summary>
    /// The public verification page (QR codes on licences, certificates, payment receipts and challans): anyone may check
    /// a document by its number. The API returns only what the document shows, with names masked.
    /// </summary>
    [AllowAnonymous]
    public class VerifyController : Controller
    {
        private readonly IHttpService _httpService;

        public VerifyController(IHttpService httpService)
        {
            _httpService = httpService;
        }

        /// <summary>Search: a licence / certificate number, or a payment receipt / challan / bank receipt number.</summary>
        [HttpGet]
        public IActionResult Index(string? type, string? reference)
        {
            if (!string.IsNullOrWhiteSpace(reference))
                return type == "payment" ? RedirectToAction(nameof(Payment), new { reference }) : RedirectToAction(nameof(Licence), new { number = reference });
            return View("Verify", new VerifyPageModel());
        }

        [HttpGet]
        public async Task<IActionResult> Licence(string? number)
        {
            var model = new VerifyPageModel { Type = "licence", Reference = number };
            if (!string.IsNullOrWhiteSpace(number))
            {
                var response = await _httpService.GetAsync<ApiResponseDto<JsonElement>>($"api/public/verify/licence?number={Uri.EscapeDataString(number)}");
                (model.Found, model.Result, model.Message) = (response is { Success: true }, response?.Data, response?.Message);
            }
            return View("Verify", model);
        }

        [HttpGet]
        public async Task<IActionResult> Payment(string? reference)
        {
            var model = new VerifyPageModel { Type = "payment", Reference = reference };
            if (!string.IsNullOrWhiteSpace(reference))
            {
                var response = await _httpService.GetAsync<ApiResponseDto<JsonElement>>($"api/public/verify/payment?reference={Uri.EscapeDataString(reference)}");
                (model.Found, model.Result, model.Message) = (response is { Success: true }, response?.Data, response?.Message);
            }
            return View("Verify", model);
        }
    }

    public class VerifyPageModel
    {
        public string Type { get; set; } = "licence";
        public string? Reference { get; set; }
        public bool Found { get; set; }
        public JsonElement? Result { get; set; }
        public string? Message { get; set; }

        public string? Text(string name) =>
            Result is { ValueKind: JsonValueKind.Object } r && r.TryGetProperty(name, out var v) && v.ValueKind != JsonValueKind.Null
                ? v.ValueKind == JsonValueKind.String ? v.GetString() : v.GetRawText()
                : null;

        public bool Flag(string name) => Result is { ValueKind: JsonValueKind.Object } r && r.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.True;

        public string Day(string name) =>
            DateTime.TryParse(Text(name), out var d) ? d.ToString("dd MMM yyyy") : "—";
    }
}
