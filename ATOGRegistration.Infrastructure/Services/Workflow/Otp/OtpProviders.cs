using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ATOGRegistration.Application.Interfaces;
using ATOGRegistration.Infrastructure.Data;
using ATOGRegistration.Workflow.Interfaces.Adapters;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace ATOGRegistration.Infrastructure.Services.Workflow.Otp
{
    /// <summary>
    /// Configuration section "Otp": how one-time codes for workflow buttons (ActionDefinition.Otp) are delivered.
    /// Providers are offered in the order of <see cref="Channels"/>; a button that names none uses the first.
    /// Your own provider: implement IWorkflowOtpProvider and register it (services.AddScoped&lt;IWorkflowOtpProvider, …&gt;()).
    /// </summary>
    public class OtpOptions
    {
        public const string Section = "Otp";

        /// <summary>Built-in providers to offer, in order: "sms", "email", "log" (development: the code is only logged).</summary>
        public List<string> Channels { get; set; } = new() { OtpChannels.Sms, OtpChannels.Email };

        /// <summary>
        /// Testing only: every code is this value and nothing is sent (provider "fixed", offered first). Never set it on
        /// a live site.
        /// </summary>
        public string? FixedCode { get; set; }

        public SmsGatewayOptions Sms { get; set; } = new();

        /// <summary>Subject of the e-mail with the code.</summary>
        public string EmailSubject { get; set; } = "Your one-time code";
    }

    /// <summary>
    /// "Otp:Sms": any SMS gateway with an HTTP API. Url, Body, Fields and header values may use {mobile}, {message},
    /// {code}, {minutes}, {templateId}, {senderId}, {apiKey} and any name in <see cref="Values"/>. E.g. SMSC:
    /// http://smsc.co.in/api/mt/SendSMS?APIKey={apiKey}&amp;senderid={senderId}&amp;channel=2&amp;DCS=0&amp;flashsms=0&amp;number={mobile}&amp;text={message}&amp;route=1
    /// with MobileFormat "91". Keep the API key out of appsettings.json: set Otp__Sms__ApiKey (environment) or user secrets.
    /// </summary>
    public class SmsGatewayOptions
    {
        public string? Url { get; set; }

        /// <summary>The gateway's API key ({apiKey}).</summary>
        public string? ApiKey { get; set; }

        /// <summary>Other fixed values the templates use by name, e.g. { "route": "1", "channel": "2" }.</summary>
        public Dictionary<string, string> Values { get; set; } = new();

        /// <summary>
        /// The text sent when a button gives none of its own: the DLT-approved template, word for word, with {code},
        /// {minutes}, {action}, {number} (application number) and {step}. Empty: the built-in text.
        /// </summary>
        public string? Message { get; set; }

        /// <summary>GET (values in the URL) or POST.</summary>
        public string Method { get; set; } = "GET";

        /// <summary>For POST: "form" (Fields as form fields), "json" (Fields as a JSON object) or "raw" (Body as given).</summary>
        public string Format { get; set; } = "form";

        public Dictionary<string, string> Fields { get; set; } = new();
        public string? Body { get; set; }
        public string? ContentType { get; set; }
        public Dictionary<string, string> Headers { get; set; } = new();

        public string? SenderId { get; set; }

        /// <summary>The template id used when a button gives none (e.g. a DLT template in India).</summary>
        public string? TemplateId { get; set; }

        /// <summary>How the mobile is sent: "10" (last 10 digits, default), "91" (with country code 91) or "+91".</summary>
        public string MobileFormat { get; set; } = "10";

        /// <summary>Optional: the response must contain this text to count as sent (some gateways answer 200 for errors).</summary>
        public string? SuccessContains { get; set; }

        /// <summary>
        /// Optional, for gateways answering JSON: the field (path, e.g. ErrorCode or data.status) that says whether it was
        /// sent, and its value then (<see cref="SuccessValue"/>, e.g. 000).
        /// </summary>
        public string? SuccessField { get; set; }
        public string? SuccessValue { get; set; }
    }

    public static class OtpChannels
    {
        public const string Sms = "sms";
        public const string Email = "email";
        public const string Log = "log";
        public const string Fixed = "fixed";

        public static string MaskEmail(string email)
        {
            var at = email.IndexOf('@');
            return at <= 1 ? "***" + email[Math.Max(at, 0)..] : email[0] + new string('*', Math.Min(at - 1, 5)) + email[at..];
        }

        public static string MaskMobile(string digits) => digits.Length <= 4 ? digits : new string('*', digits.Length - 4) + digits[^4..];
    }

    /// <summary>The code by e-mail to the address in the user's account.</summary>
    public class EmailOtpProvider : IWorkflowOtpProvider
    {
        private readonly IEmailService _email;
        private readonly OtpOptions _options;

        public EmailOtpProvider(IEmailService email, IOptions<OtpOptions> options)
        {
            _email = email;
            _options = options.Value;
        }

        public string Key => OtpChannels.Email;
        public string Label => "E-mail to the user's address";
        public bool VerifiesOwnCodes => false;

        public async Task<WorkflowOtpSendResult> SendAsync(WorkflowOtpMessage message, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(message.Email))
                return WorkflowOtpSendResult.Fail("There is no e-mail address in your account to send the code to.");
            var body = $"<p>Dear {System.Net.WebUtility.HtmlEncode(message.UserName ?? "user")},</p><p>{System.Net.WebUtility.HtmlEncode(message.Text)}</p>";
            return await _email.SendEmailAsync(message.Email.Trim(), _options.EmailSubject, body)
                ? WorkflowOtpSendResult.Ok(OtpChannels.MaskEmail(message.Email.Trim()))
                : WorkflowOtpSendResult.Fail("The code could not be e-mailed. Try again.");
        }

        public Task<bool> VerifyAsync(WorkflowOtpCheck check, CancellationToken cancellationToken = default) => Task.FromResult(false);
    }

    /// <summary>The code by SMS to the mobile in the user's account, through the gateway in "Otp:Sms".</summary>
    public class SmsOtpProvider : IWorkflowOtpProvider
    {
        public const string HttpClientName = "ATOGRegistration.Otp.Sms";

        private readonly ApplicationDbContext _db;
        private readonly IHttpClientFactory _http;
        private readonly SmsGatewayOptions _sms;
        private readonly ILogger<SmsOtpProvider> _logger;

        public SmsOtpProvider(ApplicationDbContext db, IHttpClientFactory http, IOptions<OtpOptions> options, ILogger<SmsOtpProvider> logger)
        {
            _db = db;
            _http = http;
            _sms = options.Value.Sms;
            _logger = logger;
        }

        public string Key => OtpChannels.Sms;
        public string Label => "SMS to the user's mobile";
        public bool VerifiesOwnCodes => false;

        public async Task<WorkflowOtpSendResult> SendAsync(WorkflowOtpMessage message, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(_sms.Url)
                || (_sms.Url.Contains("{apiKey}", StringComparison.OrdinalIgnoreCase) && string.IsNullOrWhiteSpace(_sms.ApiKey)))
                return WorkflowOtpSendResult.Fail("SMS is not set up on this site. Contact the administrator.");

            var phone = await _db.Users.AsNoTracking().Where(u => u.Id == message.UserId).Select(u => u.PhoneNumber).FirstOrDefaultAsync(cancellationToken);
            var digits = Digits(phone);
            if (digits == null)
                return WorkflowOtpSendResult.Fail("There is no mobile number in your account to send the code to.");

            var values = new Dictionary<string, string>(_sms.Values, StringComparer.OrdinalIgnoreCase)
            {
                ["mobile"] = _sms.MobileFormat switch { "91" => "91" + digits, "+91" => "+91" + digits, _ => digits },
                ["message"] = Text(message, _sms.Message),
                ["apiKey"] = _sms.ApiKey ?? string.Empty,
                ["code"] = message.Code ?? string.Empty,
                ["minutes"] = message.ValidMinutes.ToString(),
                ["templateId"] = message.TemplateId ?? _sms.TemplateId ?? string.Empty,
                ["senderId"] = _sms.SenderId ?? string.Empty
            };

            var request = Build(values);
            try
            {
                using var response = await _http.CreateClient(HttpClientName).SendAsync(request, cancellationToken);
                var body = await response.Content.ReadAsStringAsync(cancellationToken);
                if (response.IsSuccessStatusCode && Accepted(body, _sms))
                {
                    _logger.LogInformation("SMS gateway took the one-time code for {User}: {Body}", message.UserId, Shorten(body));
                    return WorkflowOtpSendResult.Ok(OtpChannels.MaskMobile(digits));
                }
                _logger.LogWarning("SMS gateway refused the one-time code for {User}: {Status} {Body}", message.UserId, (int)response.StatusCode, Shorten(body));
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
            {
                _logger.LogWarning(ex, "SMS gateway could not be reached for {User}", message.UserId);
            }
            return WorkflowOtpSendResult.Fail("The code could not be sent by SMS. Try again.");
        }

        public Task<bool> VerifyAsync(WorkflowOtpCheck check, CancellationToken cancellationToken = default) => Task.FromResult(false);

        /// <summary>
        /// The button's own text as it is; otherwise the site's DLT text (Otp:Sms:Message) filled in exactly, otherwise
        /// the built-in text.
        /// </summary>
        public static string Text(WorkflowOtpMessage message, string? siteMessage)
        {
            if (!message.IsDefaultText || string.IsNullOrWhiteSpace(siteMessage))
                return message.Text;
            return siteMessage
                .Replace("{code}", message.Code ?? string.Empty, StringComparison.OrdinalIgnoreCase)
                .Replace("{minutes}", message.ValidMinutes.ToString(), StringComparison.OrdinalIgnoreCase)
                .Replace("{action}", message.ActionLabel, StringComparison.OrdinalIgnoreCase)
                .Replace("{number}", message.SubjectNumber ?? message.SubjectId, StringComparison.OrdinalIgnoreCase)
                .Replace("{step}", message.StepName ?? string.Empty, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>The gateway's answer says it was sent (Otp:Sms:SuccessContains / SuccessField = SuccessValue).</summary>
        public static bool Accepted(string body, SmsGatewayOptions sms)
        {
            if (!string.IsNullOrEmpty(sms.SuccessContains) && !body.Contains(sms.SuccessContains, StringComparison.OrdinalIgnoreCase))
                return false;
            if (string.IsNullOrWhiteSpace(sms.SuccessField))
                return true;
            try
            {
                using var json = JsonDocument.Parse(body);
                var current = json.RootElement;
                foreach (var part in sms.SuccessField.Split('.'))
                {
                    if (current.ValueKind != JsonValueKind.Object)
                        return false;
                    var match = current.EnumerateObject().FirstOrDefault(p => p.Name.Equals(part, StringComparison.OrdinalIgnoreCase));
                    if (match.Value.ValueKind == JsonValueKind.Undefined)
                        return false;
                    current = match.Value;
                }
                var value = current.ValueKind == JsonValueKind.String ? current.GetString() : current.GetRawText();
                return string.Equals(value?.Trim(), sms.SuccessValue?.Trim(), StringComparison.OrdinalIgnoreCase);
            }
            catch (JsonException)
            {
                return false;
            }
        }

        internal HttpRequestMessage Build(IReadOnlyDictionary<string, string> values) => BuildRequest(_sms, values);

        /// <summary>The gateway request of "Otp:Sms" (URL, method, fields / body, headers) with the values filled in.</summary>
        internal static HttpRequestMessage BuildRequest(SmsGatewayOptions sms, IReadOnlyDictionary<string, string> values)
        {
            var post = string.Equals(sms.Method, "POST", StringComparison.OrdinalIgnoreCase);
            var request = new HttpRequestMessage(post ? HttpMethod.Post : HttpMethod.Get, Fill(sms.Url!, values, escape: true));
            if (post)
            {
                var fields = sms.Fields.ToDictionary(f => f.Key, f => Fill(f.Value, values, escape: false));
                request.Content = sms.Format.ToLowerInvariant() switch
                {
                    "json" => new StringContent(JsonSerializer.Serialize(fields), Encoding.UTF8, "application/json"),
                    "raw" => new StringContent(Fill(sms.Body ?? string.Empty, values, escape: false), Encoding.UTF8),
                    _ => new FormUrlEncodedContent(fields)
                };
                if (!string.IsNullOrWhiteSpace(sms.ContentType))
                    request.Content.Headers.ContentType = MediaTypeHeaderValue.Parse(sms.ContentType);
            }
            foreach (var header in sms.Headers)
                request.Headers.TryAddWithoutValidation(header.Key, Fill(header.Value, values, escape: false));
            return request;
        }

        public static string Fill(string template, IReadOnlyDictionary<string, string> values, bool escape)
        {
            var result = template;
            foreach (var (key, value) in values)
                result = result.Replace("{" + key + "}", escape ? Uri.EscapeDataString(value) : value, StringComparison.OrdinalIgnoreCase);
            return result;
        }

        public static string? Digits(string? phone)
        {
            var digits = new string((phone ?? string.Empty).Where(char.IsDigit).ToArray());
            if (digits.Length > 10 && digits.StartsWith("91"))
                digits = digits[^10..];
            if (digits.Length == 11 && digits.StartsWith('0'))
                digits = digits[1..];
            return digits.Length == 10 ? digits : null;
        }

        private static string Shorten(string text) => text.Length <= 300 ? text : text[..300] + "…";
    }

    /// <summary>
    /// Any SMS through the gateway of "Otp:Sms" (the same URL, sender id, API key and DLT entity), e.g. workflow
    /// notifications. The text must be the DLT-registered text with its variables filled in, and its template id.
    /// </summary>
    public class SmsGateway
    {
        private readonly IHttpClientFactory _http;
        private readonly SmsGatewayOptions _sms;
        private readonly ILogger<SmsGateway> _logger;

        public SmsGateway(IHttpClientFactory http, IOptions<OtpOptions> options, ILogger<SmsGateway> logger)
        {
            _http = http;
            _sms = options.Value.Sms;
            _logger = logger;
        }

        public bool IsConfigured => !string.IsNullOrWhiteSpace(_sms.Url)
            && !(_sms.Url.Contains("{apiKey}", StringComparison.OrdinalIgnoreCase) && string.IsNullOrWhiteSpace(_sms.ApiKey));

        /// <summary>True when the gateway took it; a mobile that is not 10 digits (after +91 / 0) is skipped.</summary>
        public async Task<bool> SendAsync(string? phone, string text, string? templateId, CancellationToken cancellationToken = default)
        {
            var digits = SmsOtpProvider.Digits(phone);
            if (!IsConfigured || digits == null || string.IsNullOrWhiteSpace(text))
                return false;
            var values = new Dictionary<string, string>(_sms.Values, StringComparer.OrdinalIgnoreCase)
            {
                ["mobile"] = _sms.MobileFormat switch { "91" => "91" + digits, "+91" => "+91" + digits, _ => digits },
                ["message"] = text,
                ["apiKey"] = _sms.ApiKey ?? string.Empty,
                ["code"] = string.Empty,
                ["minutes"] = string.Empty,
                ["templateId"] = templateId ?? _sms.TemplateId ?? string.Empty,
                ["senderId"] = _sms.SenderId ?? string.Empty
            };
            try
            {
                using var request = SmsOtpProvider.BuildRequest(_sms, values);
                using var response = await _http.CreateClient(SmsOtpProvider.HttpClientName).SendAsync(request, cancellationToken);
                var body = await response.Content.ReadAsStringAsync(cancellationToken);
                if (response.IsSuccessStatusCode && SmsOtpProvider.Accepted(body, _sms))
                    return true;
                _logger.LogWarning("SMS gateway refused a message to {Mobile}: {Status} {Body}", OtpChannels.MaskMobile(digits), (int)response.StatusCode,
                    body.Length <= 300 ? body : body[..300]);
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
            {
                _logger.LogWarning(ex, "SMS gateway could not be reached for {Mobile}", OtpChannels.MaskMobile(digits));
            }
            return false;
        }
    }

    /// <summary>Development: the code is written to the log only (provider "log" in Otp:Channels).</summary>
    public class LogOtpProvider : IWorkflowOtpProvider
    {
        private readonly ILogger<LogOtpProvider> _logger;

        public LogOtpProvider(ILogger<LogOtpProvider> logger)
        {
            _logger = logger;
        }

        public string Key => OtpChannels.Log;
        public string Label => "Log only (development)";
        public bool VerifiesOwnCodes => false;

        public Task<WorkflowOtpSendResult> SendAsync(WorkflowOtpMessage message, CancellationToken cancellationToken = default)
        {
            _logger.LogWarning("One-time code for {User} ({Action} on {Subject}): {Code}", message.UserId, message.ActionLabel, message.SubjectNumber ?? message.SubjectId, message.Code);
            return Task.FromResult(WorkflowOtpSendResult.Ok("the application log"));
        }

        public Task<bool> VerifyAsync(WorkflowOtpCheck check, CancellationToken cancellationToken = default) => Task.FromResult(false);
    }

    /// <summary>Testing only (Otp:FixedCode): nothing is sent and the code is always the configured one.</summary>
    public class FixedCodeOtpProvider : IWorkflowOtpProvider
    {
        private readonly string _code;

        public FixedCodeOtpProvider(IOptions<OtpOptions> options)
        {
            _code = options.Value.FixedCode?.Trim() ?? string.Empty;
        }

        public string Key => OtpChannels.Fixed;
        public string Label => "Fixed test code";
        public bool VerifiesOwnCodes => true;

        public Task<WorkflowOtpSendResult> SendAsync(WorkflowOtpMessage message, CancellationToken cancellationToken = default) =>
            Task.FromResult(WorkflowOtpSendResult.Ok("nobody (test code)"));

        public Task<bool> VerifyAsync(WorkflowOtpCheck check, CancellationToken cancellationToken = default) =>
            Task.FromResult(_code.Length > 0 && string.Equals(check.Code, _code, StringComparison.OrdinalIgnoreCase));
    }
}
