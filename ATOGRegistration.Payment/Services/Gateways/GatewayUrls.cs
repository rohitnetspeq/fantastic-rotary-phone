using Microsoft.Extensions.Options;
using ATOGRegistration.Payment.Models.Dtos;
using ATOGRegistration.Payment.Models.Entities;
using ATOGRegistration.Payment.Models.Enums;

namespace ATOGRegistration.Payment.Services.Gateways
{
    /// <summary>
    /// The URLs a gateway account uses: the account's own (Admin → Payments → gateway account → Gateway URLs), else the
    /// standard URL of its gateway and mode from appsettings ("Payment:Gateways:&lt;Gateway&gt;:&lt;Test|Live&gt;"), else the
    /// built-in one.
    ///   API URL      – Easebuzz payment API (initiateLink), Razorpay API, BillDesk API
    ///   Payment page – Easebuzz payment page (…/pay/&lt;access key&gt;), Razorpay checkout script; BillDesk sends its own
    ///   Status URL   – Easebuzz transaction status (dashboard API); Razorpay / BillDesk use the API URL
    ///   State Bank of Sikkim: payment page (PaymentRequestGOS) and status API (GetStatus) only
    /// </summary>
    public class GatewayUrls
    {
        private readonly PaymentOptions _options;

        public GatewayUrls(IOptions<PaymentOptions> options)
        {
            _options = options.Value;
        }

        /// <summary>Built-in URLs only (no appsettings).</summary>
        public GatewayUrls() : this(Options.Create(new PaymentOptions()))
        {
        }

        /// <summary>The gateway's URLs in a mode as shipped (used where appsettings leaves one out).</summary>
        public static GatewayUrlsDto BuiltIn(PayGateway gateway, PayEnvironment environment)
        {
            var live = environment == PayEnvironment.Live;
            return gateway switch
            {
                PayGateway.Easebuzz => new GatewayUrlsDto
                {
                    Gateway = gateway, Environment = environment,
                    ApiUrl = live ? "https://pay.easebuzz.in" : "https://testpay.easebuzz.in",
                    PaymentPageUrl = live ? "https://pay.easebuzz.in/pay" : "https://testpay.easebuzz.in/pay",
                    StatusApiUrl = live ? "https://dashboard.easebuzz.in" : "https://testdashboard.easebuzz.in"
                },
                PayGateway.Razorpay => new GatewayUrlsDto
                {
                    Gateway = gateway, Environment = environment,
                    ApiUrl = "https://api.razorpay.com/v1",
                    PaymentPageUrl = "https://checkout.razorpay.com/v1/checkout.js"
                },
                PayGateway.BillDesk => new GatewayUrlsDto
                {
                    Gateway = gateway, Environment = environment,
                    ApiUrl = live ? "https://api.billdesk.com" : "https://uat1.billdesk.com/u2"
                },
                // SBS gives its live addresses with the live merchant code: appsettings or the account's own URLs
                PayGateway.Sbs => live
                    ? new GatewayUrlsDto { Gateway = gateway, Environment = environment }
                    : new GatewayUrlsDto
                    {
                        Gateway = gateway, Environment = environment,
                        PaymentPageUrl = "https://www.sbsebr.com/sbsuat/UATInitiateTransaction/PaymentRequestGOS",
                        StatusApiUrl = "https://www.sbsebr.com/sbsuatscheduler/api/GetStatus"
                    },
                // A configured API has its addresses in its own definition
                _ => new GatewayUrlsDto { Gateway = gateway, Environment = environment }
            };
        }

        /// <summary>The gateway's standard URLs in a mode: appsettings, else built in.</summary>
        public GatewayUrlsDto Standard(PayGateway gateway, PayEnvironment environment)
        {
            var urls = BuiltIn(gateway, environment);
            var configured = _options.Gateways.TryGetValue(gateway.ToString(), out var modes)
                ? environment == PayEnvironment.Live ? modes.Live : modes.Test
                : null;
            if (configured != null)
            {
                urls.ApiUrl = Own(configured.ApiUrl) ?? urls.ApiUrl;
                urls.PaymentPageUrl = Own(configured.PaymentPageUrl) ?? urls.PaymentPageUrl;
                urls.StatusApiUrl = Own(configured.StatusApiUrl) ?? urls.StatusApiUrl;
            }
            return urls;
        }

        /// <summary>The standard URLs of every gateway and mode (the account dialog's placeholders); a configured API has none.</summary>
        public IReadOnlyList<GatewayUrlsDto> AllStandard() =>
            Enum.GetValues<PayGateway>().Where(g => g is not (PayGateway.Configured or PayGateway.External)).SelectMany(g => Enum.GetValues<PayEnvironment>().Select(e => Standard(g, e))).ToList();

        public string Api(utblPayMerchant m) => Own(m.ApiUrl) ?? Standard(m.Gateway, m.Environment).ApiUrl!;

        public string PaymentPage(utblPayMerchant m) => Own(m.PaymentPageUrl) ?? Standard(m.Gateway, m.Environment).PaymentPageUrl
            ?? (m.Gateway == PayGateway.Sbs ? Missing(m, "payment page URL") : Api(m));

        public string StatusApi(utblPayMerchant m) => Own(m.StatusApiUrl) ?? Standard(m.Gateway, m.Environment).StatusApiUrl
            ?? (m.Gateway == PayGateway.Sbs ? Missing(m, "status URL") : Api(m));

        /// <summary>A gateway without a standard URL in this mode (e.g. SBS live) needs it on the account or in appsettings.</summary>
        private static string Missing(utblPayMerchant m, string label) =>
            throw new PaymentException(PaymentErrorCode.Validation,
                $"The gateway account \"{m.DisplayName}\" has no {label}: enter it under Gateway URLs (Admin → Payments) or in Payment:Gateways:{m.Gateway}:{m.Environment}.");

        /// <summary>A base URL and a path, with exactly one '/' between them.</summary>
        public static string Join(string baseUrl, string path) => baseUrl.TrimEnd('/') + "/" + path.TrimStart('/');

        /// <summary>
        /// Null when the URL is fine (or empty), else why not: absolute, https (http only for localhost), no query or
        /// fragment.
        /// </summary>
        public static string? Check(string? url, string label)
        {
            if (string.IsNullOrWhiteSpace(url))
                return null;
            if (!Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri) || uri.Scheme is not ("https" or "http"))
                return $"The {label} must be a full address starting with https://.";
            if (uri.Scheme == "http" && !uri.IsLoopback)
                return $"The {label} must use https:// (http only for localhost).";
            if (!string.IsNullOrEmpty(uri.Query) || !string.IsNullOrEmpty(uri.Fragment))
                return $"The {label} must not have a query (?…) or fragment (#…).";
            return null;
        }

        private static string? Own(string? url) => string.IsNullOrWhiteSpace(url) ? null : url.Trim();
    }
}
