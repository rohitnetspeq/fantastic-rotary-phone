using ATOGRegistration.Payment.Interfaces;
using ATOGRegistration.Payment.Models.Dtos;
using ATOGRegistration.Payment.Models.Entities;
using ATOGRegistration.Payment.Models.Enums;
using System.Globalization;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace ATOGRegistration.Payment.Services.Gateways
{
    /// <summary>
    /// Any gateway with an HTTP API, described on its account (utblPayMerchant.ApiConfigJson, <see cref="ApiGatewayDefinition"/>)
    /// instead of code: e.g. a state bank's own payment API with no webhook and no salt. The browser's return is never
    /// trusted unless it is signed and the account says so: the status API decides, and unfinished payments are asked
    /// about by the background check (PaymentReconciliationWorker) on the account's own schedule.
    /// </summary>
    public class ConfiguredGateway : IPaymentGateway
    {
        private readonly IHttpClientFactory _http;

        public ConfiguredGateway(IHttpClientFactory http)
        {
            _http = http;
        }

        public PayGateway Gateway => PayGateway.Configured;

        public async Task<GatewayCheckout> CreateCheckoutAsync(GatewayAccount account, utblPayTransaction transaction, CheckoutContext context, CancellationToken cancellationToken)
        {
            var definition = ApiGatewayDefinition.Read(account.Merchant);
            var values = ApiTemplate.Values(account, transaction, context);
            var checkout = definition.Checkout;

            switch (checkout.Mode.ToLowerInvariant())
            {
                case ApiCheckoutModes.Redirect:
                    {
                        var fields = ApiTemplate.Fields(checkout, definition, values);
                        var url = ApiTemplate.Fill(checkout.Url, values, escape: true);
                        if (fields.Count > 0)
                            url += (url.Contains('?') ? "&" : "?") + string.Join("&", fields.Select(f => Uri.EscapeDataString(f.Key) + "=" + Uri.EscapeDataString(f.Value)));
                        return new GatewayCheckout { Mode = CheckoutModes.Redirect, Url = url, GatewayOrderId = transaction.OrderId };
                    }
                case ApiCheckoutModes.Post:
                    return new GatewayCheckout
                    {
                        Mode = CheckoutModes.Post,
                        Url = ApiTemplate.Fill(checkout.Url, values, escape: true),
                        Fields = ApiTemplate.Fields(checkout, definition, values),
                        GatewayOrderId = transaction.OrderId
                    };
                default:
                    {
                        // The server asks the gateway for a payment page
                        var answer = await CallAsync(checkout, definition, values, cancellationToken);
                        var redirect = answer.Get(checkout.Response.RedirectUrl);
                        var status = MapStatus(answer.Get(checkout.Response.Status), checkout.Response.Values ?? definition.Values);
                        if (string.IsNullOrWhiteSpace(redirect) || status is PayStatus.Failed or PayStatus.Cancelled)
                            throw new PaymentException(PaymentErrorCode.Gateway, "The payment gateway refused the payment: "
                                + (answer.Get(checkout.Response.Message) ?? Shorten(answer.Raw)));
                        if (!Uri.TryCreate(redirect, UriKind.Absolute, out var page) || page.Scheme is not ("https" or "http"))
                            throw new PaymentException(PaymentErrorCode.Gateway, "The payment gateway did not give a payment page address.");
                        return new GatewayCheckout
                        {
                            Mode = CheckoutModes.Redirect,
                            Url = page.ToString(),
                            GatewayOrderId = answer.Get(checkout.Response.GatewayOrderId) is { Length: > 0 } id ? id : transaction.OrderId
                        };
                    }
            }
        }

        public Task<GatewayOutcome> ReadReturnAsync(GatewayAccount account, utblPayTransaction transaction, GatewayMessage message, CancellationToken cancellationToken)
        {
            var definition = ApiGatewayDefinition.Read(account.Merchant);
            var fields = message.Fields.Count > 0 ? new Dictionary<string, string>(message.Fields, StringComparer.OrdinalIgnoreCase) : ApiResponseData.ParseForm(message.Body);
            return Task.FromResult(ReadMessage(definition, definition.Return, account, fields));
        }

        public async Task<GatewayOutcome> QueryStatusAsync(GatewayAccount account, utblPayTransaction transaction, CancellationToken cancellationToken)
        {
            var definition = ApiGatewayDefinition.Read(account.Merchant);
            var values = ApiTemplate.Values(account, transaction, null);
            var answer = await CallAsync(definition.Status, definition, values, cancellationToken);
            var map = definition.Status.Response;
            var statusText = answer.Get(map.Status);
            return new GatewayOutcome
            {
                Verified = true, // asked server to server
                Status = statusText == null ? null : MapStatus(statusText, map.Values ?? definition.Values),
                OrderId = answer.Get(map.OrderId) is { Length: > 0 } order ? order : transaction.OrderId,
                Amount = ApiTemplate.ParseAmount(answer.Get(map.Amount), definition.AmountIn),
                GatewayOrderId = answer.Get(map.GatewayOrderId),
                GatewayPaymentId = answer.Get(map.PaymentId),
                BankReference = answer.Get(map.BankReference),
                PaymentMode = answer.Get(map.Mode),
                Message = answer.Get(map.Message) ?? (statusText == null ? "The status answer had no status: " + Shorten(answer.Raw) : statusText),
                Payload = answer.Payload
            };
        }

        /// <summary>
        /// A webhook only says "ask about this order": it is never applied as it is. The order is checked with the status
        /// API straight away (GatewayOutcome.CheckStatusNow).
        /// </summary>
        public Task<GatewayOutcome> ReadWebhookAsync(GatewayAccount account, GatewayMessage message, CancellationToken cancellationToken)
        {
            var definition = ApiGatewayDefinition.Read(account.Merchant);
            var fields = message.Fields.Count > 0 ? new Dictionary<string, string>(message.Fields, StringComparer.OrdinalIgnoreCase) : ApiResponseData.ParseForm(message.Body);
            var data = fields.Count > 0 ? new ApiResponseData(fields, message.Body ?? string.Empty) : ApiResponseData.Parse(message.Body ?? string.Empty, "auto", null);
            var orderId = data.Get(definition.Return.Response.OrderId ?? definition.Return.OrderIdField);
            return Task.FromResult(new GatewayOutcome
            {
                Verified = orderId != null,
                OrderId = orderId,
                CheckStatusNow = true,
                Message = "Webhook: the status is asked from the gateway.",
                Payload = data.Payload
            });
        }

        // ------------------------------------------------------------------ helpers

        private static GatewayOutcome ReadMessage(ApiGatewayDefinition definition, ApiReturn settings, GatewayAccount account, Dictionary<string, string> fields)
        {
            var data = new ApiResponseData(fields, string.Empty);
            if (settings.Response.Decrypt is { } decrypt && data.Get(decrypt.Field) is { Length: > 0 } secret)
                data = ApiResponseData.Parse(ApiCrypto.Decrypt(secret, decrypt, ApiTemplate.Values(account, null, null)), decrypt.InnerFormat, settings.Response.Delimiter);

            var map = settings.Response;
            var orderId = data.Get(map.OrderId ?? settings.OrderIdField);
            var verified = false;
            if (settings.TrustSigned && settings.Signature is { } signature && !string.IsNullOrEmpty(settings.SignatureField))
            {
                var values = ApiTemplate.Values(account, null, null);
                foreach (var (key, value) in data.Fields)
                    values["field:" + key] = value;
                verified = ApiCrypto.SameText(ApiCrypto.Sign(signature, values), data.Get(settings.SignatureField), signature.Encoding);
            }
            var statusText = data.Get(map.Status);
            return new GatewayOutcome
            {
                Verified = verified, // not signed (or not trusted): the status API decides
                Status = verified && statusText != null ? MapStatus(statusText, map.Values ?? definition.Values) : null,
                OrderId = orderId,
                Amount = ApiTemplate.ParseAmount(data.Get(map.Amount), definition.AmountIn),
                GatewayPaymentId = data.Get(map.PaymentId),
                BankReference = data.Get(map.BankReference),
                PaymentMode = data.Get(map.Mode),
                Message = data.Get(map.Message),
                Payload = data.Payload
            };
        }

        private async Task<ApiResponseData> CallAsync(ApiCall call, ApiGatewayDefinition definition, Dictionary<string, string> values, CancellationToken cancellationToken)
        {
            var request = ApiTemplate.Request(call, definition, values);
            var (status, body) = await GatewayHelpers.SendAsync(_http, request, cancellationToken);
            if (status is < 200 or >= 300)
                throw new PaymentException(PaymentErrorCode.Gateway, $"The payment gateway answered {status}: {Shorten(body)}");

            var data = ApiResponseData.Parse(body, call.Response.Format, call.Response.Delimiter);
            if (call.Response.Decrypt is { } decrypt)
            {
                var secret = string.IsNullOrEmpty(decrypt.Field) ? body.Trim() : data.Get(decrypt.Field);
                if (!string.IsNullOrEmpty(secret))
                    data = ApiResponseData.Parse(ApiCrypto.Decrypt(secret, decrypt, values), decrypt.InnerFormat, call.Response.Delimiter);
            }
            return data;
        }

        internal static PayStatus MapStatus(string? text, ApiStatusValues values)
        {
            var value = text?.Trim() ?? string.Empty;
            bool Is(List<string> list) => list.Any(v => string.Equals(v.Trim(), value, StringComparison.OrdinalIgnoreCase));
            if (Is(values.Success))
                return PayStatus.Success;
            if (Is(values.Failed))
                return PayStatus.Failed;
            if (Is(values.Cancelled))
                return PayStatus.Cancelled;
            return PayStatus.Pending; // unknown or pending: asked again later
        }

        private static string Shorten(string text) => text.Length <= 300 ? text : text[..300] + "…";
    }

    public static class ApiCheckoutModes
    {
        /// <summary>The browser goes to the URL with the fields in the query.</summary>
        public const string Redirect = "redirect";

        /// <summary>The browser posts the fields to the URL (a hidden form).</summary>
        public const string Post = "post";

        /// <summary>The server calls the API; its answer gives the payment page address (Response.RedirectUrl).</summary>
        public const string Api = "api";
    }

    /// <summary>
    /// The account's description of a gateway API (JSON on the account, camelCase). Templates use {orderId},
    /// {gatewayOrderId}, {amount} (0.00), {amountPaise}, {amountWhole}, {currency}, {merchantKey}, {clientId},
    /// {itemCode}, {secret}, {secret2} (the encryption key), {returnUrl}, {payerName}, {payerEmail}, {payerPhone},
    /// {purpose}, {subjectNumber}, {title}, {now:format} (India time, e.g. {now:yyyyMMddHHmmss}) and {signature}.
    /// </summary>
    public class ApiGatewayDefinition
    {
        private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { ReadCommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };

        public ApiCheckout Checkout { get; set; } = new();
        public ApiCall Status { get; set; } = new();
        public ApiReturn Return { get; set; } = new();

        /// <summary>The checksum {signature} stands for in a request, unless the request has its own.</summary>
        public ApiSignature? Signature { get; set; }

        /// <summary>Status words of the gateway (a response may have its own).</summary>
        public ApiStatusValues Values { get; set; } = new();

        /// <summary>Amounts in answers: "rupees" (default) or "paise".</summary>
        public string AmountIn { get; set; } = "rupees";

        public ApiPolling Polling { get; set; } = new();

        public static ApiGatewayDefinition Read(utblPayMerchant merchant) =>
            Parse(merchant.ApiConfigJson) ?? throw new PaymentException(PaymentErrorCode.InvalidState,
                $"The gateway account '{merchant.ServiceCode}' has no API configuration. Complete it in Payments → Gateway accounts.");

        public static ApiGatewayDefinition? Parse(string? json)
        {
            if (string.IsNullOrWhiteSpace(json))
                return null;
            try
            {
                return JsonSerializer.Deserialize<ApiGatewayDefinition>(json, Json);
            }
            catch (JsonException)
            {
                return null;
            }
        }

        /// <summary>Null when usable, otherwise what to fix.</summary>
        public static string? Check(string? json)
        {
            if (string.IsNullOrWhiteSpace(json))
                return "Enter the API configuration of the gateway (Load example shows its shape).";
            ApiGatewayDefinition? definition;
            try
            {
                definition = JsonSerializer.Deserialize<ApiGatewayDefinition>(json, Json);
            }
            catch (JsonException ex)
            {
                return "The API configuration is not valid JSON: " + ex.Message;
            }
            if (definition == null)
                return "Enter the API configuration of the gateway.";

            if (definition.Checkout.Mode.ToLowerInvariant() is not (ApiCheckoutModes.Redirect or ApiCheckoutModes.Post or ApiCheckoutModes.Api))
                return "checkout.mode must be redirect, post or api.";
            if (UrlProblem(definition.Checkout.Url, "checkout.url") is { } checkoutUrl)
                return checkoutUrl;
            if (definition.Checkout.Mode.ToLowerInvariant() == ApiCheckoutModes.Api && string.IsNullOrWhiteSpace(definition.Checkout.Response.RedirectUrl))
                return "checkout.response.redirectUrl must say where the payment page address is in the answer.";
            if (UrlProblem(definition.Status.Url, "status.url") is { } statusUrl)
                return statusUrl + " Payments are confirmed only by asking the gateway.";
            if (string.IsNullOrWhiteSpace(definition.Status.Response.Status))
                return "status.response.status must say where the payment status is in the answer.";
            foreach (var (call, name) in new[] { ((ApiCall)definition.Checkout, "checkout"), (definition.Status, "status") })
            {
                if (call.Method.ToUpperInvariant() is not ("GET" or "POST"))
                    return $"{name}.method must be GET or POST.";
                if (call.Format.ToLowerInvariant() is not ("form" or "json" or "query" or "raw"))
                    return $"{name}.format must be form, json, query or raw.";
                if (call.Response.Format.ToLowerInvariant() is not ("auto" or "json" or "form" or "text" or "xml"))
                    return $"{name}.response.format must be auto, json, form, text or xml.";
                if ((call.Signature ?? definition.Signature) is { } sign && ApiCrypto.SignProblem(sign) is { } signProblem)
                    return $"{name}: {signProblem}";
                if (call.Encrypt != null && ApiCrypto.CipherProblem(call.Encrypt, needsTemplate: true) is { } encrypt)
                    return $"{name}.encrypt: {encrypt}";
                if (call.Response.Decrypt != null && ApiCrypto.CipherProblem(call.Response.Decrypt, needsTemplate: false) is { } decrypt)
                    return $"{name}.response.decrypt: {decrypt}";
            }
            if (definition.Return.TrustSigned && (definition.Return.Signature == null || string.IsNullOrWhiteSpace(definition.Return.SignatureField)))
                return "return.trustSigned needs return.signature and return.signatureField.";
            if (definition.Return.Signature != null && ApiCrypto.SignProblem(definition.Return.Signature) is { } returnSign)
                return "return: " + returnSign;
            if (definition.AmountIn.ToLowerInvariant() is not ("rupees" or "paise"))
                return "amountIn must be rupees or paise.";
            if (definition.Polling.AfterMinutes is < 1 or > 1440 || definition.Polling.EveryMinutes is < 1 or > 1440)
                return "polling.afterMinutes and polling.everyMinutes must be 1 to 1440.";
            return null;
        }

        private static string? UrlProblem(string? url, string name)
        {
            if (string.IsNullOrWhiteSpace(url))
                return $"Enter {name}.";
            var fixedPart = url.Split('{')[0];
            if (!Uri.TryCreate(fixedPart.Length > 8 ? fixedPart : url, UriKind.Absolute, out var uri) || uri.Scheme is not ("https" or "http"))
                return $"{name} must be a full address starting with https://.";
            if (uri.Scheme == "http" && !uri.IsLoopback)
                return $"{name} must use https:// (http only for localhost).";
            return null;
        }

        /// <summary>An example to start from (shown by Load example in the account dialog).</summary>
        public const string Example = """
            {
              "checkout": {
                "mode": "post",
                "url": "https://pay.examplebank.in/gateway/initiate",
                "fields": {
                  "merchantId": "{merchantKey}",
                  "orderNo": "{orderId}",
                  "amount": "{amount}",
                  "returnUrl": "{returnUrl}",
                  "checksum": "{signature}"
                }
              },
              "signature": { "algorithm": "sha256", "template": "{merchantKey}|{orderId}|{amount}|{secret}", "encoding": "hex" },
              "return": { "orderIdField": "orderNo" },
              "status": {
                "url": "https://pay.examplebank.in/gateway/status",
                "method": "POST",
                "format": "form",
                "fields": { "merchantId": "{merchantKey}", "orderNo": "{orderId}", "checksum": "{signature}" },
                "response": {
                  "format": "json",
                  "status": "data.status",
                  "amount": "data.amount",
                  "orderId": "data.orderNo",
                  "paymentId": "data.transactionId",
                  "bankReference": "data.bankRefNo",
                  "message": "data.statusMessage"
                }
              },
              "values": { "success": [ "SUCCESS" ], "failed": [ "FAILED" ], "cancelled": [ "CANCELLED" ], "pending": [ "PENDING" ] },
              "polling": { "afterMinutes": 2, "everyMinutes": 5 }
            }
            """;
    }

    public class ApiCall
    {
        /// <summary>The address; may hold templates ({merchantKey}, …), escaped.</summary>
        public string Url { get; set; } = string.Empty;
        public string Method { get; set; } = "POST";

        /// <summary>form | json | query (Fields in the URL) | raw (Body as given).</summary>
        public string Format { get; set; } = "form";

        public Dictionary<string, string> Fields { get; set; } = new();
        public string? Body { get; set; }
        public string? ContentType { get; set; }
        public Dictionary<string, string> Headers { get; set; } = new();

        /// <summary>This request's own {signature}; null: the definition's.</summary>
        public ApiSignature? Signature { get; set; }

        /// <summary>Optional: the request's data encrypted into one field (a common bank-kit pattern).</summary>
        public ApiCipher? Encrypt { get; set; }

        public ApiResponseMap Response { get; set; } = new();
    }

    public class ApiCheckout : ApiCall
    {
        /// <summary>redirect | post | api (<see cref="ApiCheckoutModes"/>).</summary>
        public string Mode { get; set; } = ApiCheckoutModes.Post;
    }

    /// <summary>Where the values are in an answer: JSON paths (data.items[0].status), form keys, text positions (0, 1, …) or XML paths (a/b).</summary>
    public class ApiResponseMap
    {
        /// <summary>auto | json | form | text | xml.</summary>
        public string Format { get; set; } = "auto";

        /// <summary>For text answers: the separator (default |).</summary>
        public string? Delimiter { get; set; }

        /// <summary>Optional: the answer (or one of its fields) is encrypted.</summary>
        public ApiCipher? Decrypt { get; set; }

        public string? Status { get; set; }
        public string? Amount { get; set; }
        public string? OrderId { get; set; }
        public string? GatewayOrderId { get; set; }
        public string? PaymentId { get; set; }
        public string? BankReference { get; set; }
        public string? Mode { get; set; }
        public string? Message { get; set; }

        /// <summary>Checkout by api: the payment page address.</summary>
        public string? RedirectUrl { get; set; }

        /// <summary>This answer's own status words; null: the definition's.</summary>
        public ApiStatusValues? Values { get; set; }
    }

    /// <summary>What comes back with the payer's browser.</summary>
    public class ApiReturn
    {
        /// <summary>The field with our order id (default orderId; Response.OrderId wins when set).</summary>
        public string OrderIdField { get; set; } = "orderId";

        /// <summary>
        /// Trust the browser's answer when its signature checks out (Signature over {field:name} values, compared with
        /// SignatureField). Off (default): the status API is always asked.
        /// </summary>
        public bool TrustSigned { get; set; }

        public ApiSignature? Signature { get; set; }
        public string? SignatureField { get; set; }
        public ApiResponseMap Response { get; set; } = new() { Format = "form" };
    }

    public class ApiStatusValues
    {
        public List<string> Success { get; set; } = new() { "success", "successful", "paid", "captured", "s", "y" };
        public List<string> Failed { get; set; } = new() { "failed", "failure", "declined", "f", "n" };
        public List<string> Cancelled { get; set; } = new() { "cancelled", "canceled", "aborted", "c" };

        /// <summary>For reading only: anything not listed above is pending too (asked again later).</summary>
        public List<string> Pending { get; set; } = new() { "pending", "initiated", "p" };
    }

    public class ApiSignature
    {
        /// <summary>none | md5 | sha1 | sha256 | sha512 | hmacsha256 | hmacsha512.</summary>
        public string Algorithm { get; set; } = "sha256";

        /// <summary>The text that is hashed, e.g. "{merchantKey}|{orderId}|{amount}|{secret}".</summary>
        public string Template { get; set; } = string.Empty;

        /// <summary>For HMAC: the key (default {secret}).</summary>
        public string? Key { get; set; }

        /// <summary>hex (lower case) | HEX (upper case) | base64.</summary>
        public string Encoding { get; set; } = "hex";
    }

    /// <summary>AES of a payload: key (and IV) from templates, e.g. {secret2}.</summary>
    public class ApiCipher
    {
        /// <summary>aes-cbc | aes-ecb (PKCS7 padding).</summary>
        public string Algorithm { get; set; } = "aes-cbc";
        public string Key { get; set; } = "{secret2}";

        /// <summary>utf8 | base64 | hex.</summary>
        public string KeyEncoding { get; set; } = "utf8";

        /// <summary>For CBC; empty: the first 16 bytes of the key.</summary>
        public string? Iv { get; set; }
        public string IvEncoding { get; set; } = "utf8";

        /// <summary>base64 | hex (the encrypted text).</summary>
        public string Output { get; set; } = "base64";

        /// <summary>Encrypt: the field the encrypted text goes in. Decrypt: the field holding it (empty: the whole answer).</summary>
        public string Field { get; set; } = string.Empty;

        /// <summary>Encrypt: the text encrypted, e.g. "{merchantKey}|{orderId}|{amount}|{returnUrl}".</summary>
        public string? Template { get; set; }

        /// <summary>Decrypt: how the decrypted text reads (form, json, text, xml).</summary>
        public string InnerFormat { get; set; } = "form";
    }

    public class ApiPolling
    {
        /// <summary>The first status check this many minutes after the payment started.</summary>
        public int AfterMinutes { get; set; } = 2;

        /// <summary>Then every this many minutes (until Payment:Worker:StopCheckingAfterDays).</summary>
        public int EveryMinutes { get; set; } = 5;
    }

    internal static class ApiTemplate
    {
        private static readonly Regex Placeholder = new(@"\{(?<name>[A-Za-z0-9_:.\-]+?)(?::(?<format>[^{}]+))?\}", RegexOptions.Compiled);

        public static Dictionary<string, string> Values(GatewayAccount account, utblPayTransaction? transaction, CheckoutContext? context)
        {
            var m = account.Merchant;
            var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["merchantKey"] = m.MerchantKey,
                ["clientId"] = m.ClientId ?? string.Empty,
                ["itemCode"] = m.ItemCode ?? string.Empty,
                ["secret"] = account.Secret,
                ["secret2"] = account.EncryptionKey ?? string.Empty,
                ["currency"] = "INR"
            };
            if (transaction != null)
            {
                values["orderId"] = transaction.OrderId;
                values["gatewayOrderId"] = transaction.GatewayOrderId ?? transaction.OrderId;
                values["amount"] = GatewayHelpers.Amount(transaction.Amount);
                values["amountPaise"] = ((long)Math.Round(transaction.Amount * 100, MidpointRounding.AwayFromZero)).ToString(CultureInfo.InvariantCulture);
                values["amountWhole"] = ((long)Math.Round(transaction.Amount, MidpointRounding.AwayFromZero)).ToString(CultureInfo.InvariantCulture);
                values["currency"] = transaction.Currency;
                values["payerName"] = transaction.PayerName;
                values["payerEmail"] = transaction.PayerEmail ?? m.DefaultEmail ?? string.Empty;
                values["payerPhone"] = GatewayHelpers.Digits(transaction.PayerPhone) ?? GatewayHelpers.Digits(m.DefaultPhone) ?? string.Empty;
                values["purpose"] = transaction.Purpose;
                values["subjectNumber"] = transaction.SubjectNumber ?? string.Empty;
            }
            if (context != null)
            {
                values["returnUrl"] = context.ReturnUrl;
                values["title"] = context.Title ?? "Application fee";
            }
            return values;
        }

        /// <summary>Fills {name} and {name:format} ({now:yyyyMMdd…}); unknown names are left as they are.</summary>
        public static string Fill(string template, IReadOnlyDictionary<string, string> values, bool escape)
        {
            return Placeholder.Replace(template, match =>
            {
                var name = match.Groups["name"].Value;
                var format = match.Groups["format"].Success ? match.Groups["format"].Value : null;
                string? value;
                if (name.Equals("now", StringComparison.OrdinalIgnoreCase))
                    value = GatewayHelpers.IndiaNow().ToString(format ?? "yyyyMMddHHmmss", CultureInfo.InvariantCulture);
                else if (!values.TryGetValue(format != null && !values.ContainsKey(name) ? name + ":" + format : name, out value))
                    return match.Value;
                return escape ? Uri.EscapeDataString(value) : value;
            });
        }

        /// <summary>The request's fields with {signature} worked out first (over the same values), and the encrypted field.</summary>
        public static Dictionary<string, string> Fields(ApiCall call, ApiGatewayDefinition definition, Dictionary<string, string> values)
        {
            var signed = WithSignature(call, definition, values);
            var fields = call.Fields.ToDictionary(f => f.Key, f => Fill(f.Value, signed, escape: false));
            if (call.Encrypt is { } encrypt && !string.IsNullOrEmpty(encrypt.Field))
                fields[encrypt.Field] = ApiCrypto.Encrypt(Fill(encrypt.Template ?? string.Empty, signed, escape: false), encrypt, signed);
            return fields;
        }

        public static HttpRequestMessage Request(ApiCall call, ApiGatewayDefinition definition, Dictionary<string, string> values)
        {
            var signed = WithSignature(call, definition, values);
            var fields = Fields(call, definition, values);
            var url = Fill(call.Url, signed, escape: true);
            var get = string.Equals(call.Method, "GET", StringComparison.OrdinalIgnoreCase);
            var format = call.Format.ToLowerInvariant();
            if ((get || format == "query") && fields.Count > 0)
                url += (url.Contains('?') ? "&" : "?") + string.Join("&", fields.Select(f => Uri.EscapeDataString(f.Key) + "=" + Uri.EscapeDataString(f.Value)));

            var request = new HttpRequestMessage(get ? HttpMethod.Get : HttpMethod.Post, url);
            if (!get)
            {
                request.Content = format switch
                {
                    "json" => new StringContent(JsonSerializer.Serialize(fields), Encoding.UTF8, "application/json"),
                    "raw" => new StringContent(Fill(call.Body ?? string.Empty, signed, escape: false), Encoding.UTF8),
                    "query" => new StringContent(string.Empty),
                    _ => new FormUrlEncodedContent(fields)
                };
                if (!string.IsNullOrWhiteSpace(call.ContentType))
                    request.Content.Headers.ContentType = MediaTypeHeaderValue.Parse(call.ContentType);
            }
            foreach (var header in call.Headers)
                request.Headers.TryAddWithoutValidation(header.Key, Fill(header.Value, signed, escape: false));
            return request;
        }

        private static Dictionary<string, string> WithSignature(ApiCall call, ApiGatewayDefinition definition, Dictionary<string, string> values)
        {
            var signature = call.Signature ?? definition.Signature;
            if (signature == null || values.ContainsKey("signature"))
                return values;
            var signed = new Dictionary<string, string>(values, StringComparer.OrdinalIgnoreCase)
            {
                ["signature"] = ApiCrypto.Sign(signature, values)
            };
            return signed;
        }

        public static decimal? ParseAmount(string? value, string amountIn)
        {
            var amount = GatewayHelpers.ParseAmount(value?.Trim());
            return amount == null ? null : string.Equals(amountIn, "paise", StringComparison.OrdinalIgnoreCase) ? amount / 100m : amount;
        }
    }

    internal static class ApiCrypto
    {
        public static string Sign(ApiSignature signature, IReadOnlyDictionary<string, string> values)
        {
            var text = ApiTemplate.Fill(signature.Template, values, escape: false);
            var data = Encoding.UTF8.GetBytes(text);
            var key = Encoding.UTF8.GetBytes(ApiTemplate.Fill(signature.Key ?? "{secret}", values, escape: false));
            byte[] hash = signature.Algorithm.ToLowerInvariant() switch
            {
                "none" => data,
                "md5" => MD5.HashData(data),
                "sha1" => SHA1.HashData(data),
                "sha512" => SHA512.HashData(data),
                "hmacsha256" => HMACSHA256.HashData(key, data),
                "hmacsha512" => HMACSHA512.HashData(key, data),
                _ => SHA256.HashData(data)
            };
            if (signature.Algorithm.Equals("none", StringComparison.OrdinalIgnoreCase))
                return text;
            return signature.Encoding switch
            {
                "base64" => Convert.ToBase64String(hash),
                "HEX" => Convert.ToHexString(hash),
                _ => Convert.ToHexString(hash).ToLowerInvariant()
            };
        }

        public static bool SameText(string expected, string? received, string encoding) =>
            received != null && GatewayHelpers.SameText(encoding == "base64" ? expected : expected.ToLowerInvariant(),
                encoding == "base64" ? received.Trim() : received.Trim().ToLowerInvariant());

        public static string? SignProblem(ApiSignature signature)
        {
            if (signature.Algorithm.ToLowerInvariant() is not ("none" or "md5" or "sha1" or "sha256" or "sha512" or "hmacsha256" or "hmacsha512"))
                return "signature.algorithm must be none, md5, sha1, sha256, sha512, hmacsha256 or hmacsha512.";
            if (string.IsNullOrWhiteSpace(signature.Template))
                return "signature.template must say what is signed, e.g. {merchantKey}|{orderId}|{amount}|{secret}.";
            if (signature.Encoding is not ("hex" or "HEX" or "base64"))
                return "signature.encoding must be hex, HEX or base64.";
            return null;
        }

        public static string? CipherProblem(ApiCipher cipher, bool needsTemplate)
        {
            if (cipher.Algorithm.ToLowerInvariant() is not ("aes-cbc" or "aes-ecb"))
                return "algorithm must be aes-cbc or aes-ecb.";
            if (cipher.KeyEncoding is not ("utf8" or "base64" or "hex") || cipher.IvEncoding is not ("utf8" or "base64" or "hex") || cipher.Output is not ("base64" or "hex"))
                return "keyEncoding / ivEncoding must be utf8, base64 or hex, and output base64 or hex.";
            if (needsTemplate && (string.IsNullOrWhiteSpace(cipher.Field) || string.IsNullOrWhiteSpace(cipher.Template)))
                return "field and template are needed (the text encrypted and the field it goes in).";
            return null;
        }

        public static string Encrypt(string plain, ApiCipher cipher, IReadOnlyDictionary<string, string> values)
        {
            using var aes = Create(cipher, values);
            var data = Encoding.UTF8.GetBytes(plain);
            var encrypted = cipher.Algorithm.Equals("aes-ecb", StringComparison.OrdinalIgnoreCase)
                ? aes.EncryptEcb(data, PaddingMode.PKCS7)
                : aes.EncryptCbc(data, aes.IV, PaddingMode.PKCS7);
            return cipher.Output == "hex" ? Convert.ToHexString(encrypted) : Convert.ToBase64String(encrypted);
        }

        public static string Decrypt(string text, ApiCipher cipher, IReadOnlyDictionary<string, string> values)
        {
            try
            {
                using var aes = Create(cipher, values);
                var data = cipher.Output == "hex" ? Convert.FromHexString(text.Trim()) : Convert.FromBase64String(text.Trim());
                var plain = cipher.Algorithm.Equals("aes-ecb", StringComparison.OrdinalIgnoreCase)
                    ? aes.DecryptEcb(data, PaddingMode.PKCS7)
                    : aes.DecryptCbc(data, aes.IV, PaddingMode.PKCS7);
                return Encoding.UTF8.GetString(plain);
            }
            catch (Exception ex) when (ex is CryptographicException or FormatException)
            {
                throw new PaymentException(PaymentErrorCode.Gateway, "The gateway's answer could not be decrypted with the account's key.", ex);
            }
        }

        private static Aes Create(ApiCipher cipher, IReadOnlyDictionary<string, string> values)
        {
            var key = Bytes(ApiTemplate.Fill(cipher.Key, values, escape: false), cipher.KeyEncoding);
            if (key.Length is not (16 or 24 or 32))
                throw new PaymentException(PaymentErrorCode.InvalidState, "The gateway's encryption key must be 16, 24 or 32 bytes.");
            var aes = Aes.Create();
            aes.Key = key;
            var iv = string.IsNullOrEmpty(cipher.Iv) ? key[..16] : Bytes(ApiTemplate.Fill(cipher.Iv, values, escape: false), cipher.IvEncoding);
            aes.IV = iv.Length == 16 ? iv : throw new PaymentException(PaymentErrorCode.InvalidState, "The gateway's IV must be 16 bytes.");
            return aes;
        }

        private static byte[] Bytes(string text, string encoding) => encoding switch
        {
            "base64" => Convert.FromBase64String(text),
            "hex" => Convert.FromHexString(text),
            _ => Encoding.UTF8.GetBytes(text)
        };
    }

    /// <summary>A gateway's answer, read by path whatever its format.</summary>
    internal sealed class ApiResponseData
    {
        private readonly JsonElement? _json;
        private readonly XElement? _xml;
        private readonly string[]? _parts;

        public string Raw { get; }
        public Dictionary<string, string> Fields { get; }
        public object Payload => _json.HasValue ? _json.Value : Fields.Count > 0 ? Fields : Raw;

        public ApiResponseData(Dictionary<string, string> fields, string raw)
        {
            Fields = fields;
            Raw = raw;
        }

        private ApiResponseData(string raw, JsonElement? json, XElement? xml, string[]? parts, Dictionary<string, string> fields)
        {
            Raw = raw;
            _json = json;
            _xml = xml;
            _parts = parts;
            Fields = fields;
        }

        public static ApiResponseData Parse(string body, string format, string? delimiter)
        {
            var text = body ?? string.Empty;
            format = (format ?? "auto").ToLowerInvariant();
            if (format is "json" or "auto" && GatewayHelpers.ParseJson(text) is { } json)
                return new ApiResponseData(text, json, null, null, new(StringComparer.OrdinalIgnoreCase));
            if (format is "xml" or "auto" && text.TrimStart().StartsWith('<'))
            {
                try
                {
                    return new ApiResponseData(text, null, XElement.Parse(text), null, new(StringComparer.OrdinalIgnoreCase));
                }
                catch (System.Xml.XmlException) when (format == "auto")
                {
                }
            }
            if (format == "text")
                return new ApiResponseData(text, null, null, text.Trim().Split(string.IsNullOrEmpty(delimiter) ? "|" : delimiter), new(StringComparer.OrdinalIgnoreCase));
            return new ApiResponseData(text, null, null, null, ParseForm(text));
        }

        public static Dictionary<string, string> ParseForm(string? body)
        {
            var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var pair in (body ?? string.Empty).Trim().TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
            {
                var index = pair.IndexOf('=');
                if (index <= 0)
                    continue;
                result[Uri.UnescapeDataString(pair[..index].Replace('+', ' '))] = Uri.UnescapeDataString(pair[(index + 1)..].Replace('+', ' '));
            }
            return result;
        }

        public string? Get(string? path)
        {
            if (string.IsNullOrWhiteSpace(path))
                return null;
            path = path.Trim();
            if (_json is { } json)
                return JsonAt(json, path);
            if (_xml != null)
            {
                IEnumerable<XElement> current = new[] { _xml };
                foreach (var name in path.Split('/', '.'))
                    current = current.SelectMany(e => e.Elements().Where(c => c.Name.LocalName.Equals(name, StringComparison.OrdinalIgnoreCase)));
                var found = current.FirstOrDefault();
                if (found != null)
                    return found.Value;
                var attribute = _xml.Attributes().FirstOrDefault(a => a.Name.LocalName.Equals(path, StringComparison.OrdinalIgnoreCase));
                return attribute?.Value;
            }
            if (_parts != null)
                return int.TryParse(path, out var position) && position >= 0 && position < _parts.Length ? _parts[position].Trim() : null;
            return Fields.TryGetValue(path, out var value) ? value : null;
        }

        private static string? JsonAt(JsonElement element, string path)
        {
            var current = element;
            foreach (var raw in path.Split('.'))
            {
                var part = raw;
                var index = -1;
                var bracket = raw.IndexOf('[');
                if (bracket >= 0 && raw.EndsWith(']') && int.TryParse(raw[(bracket + 1)..^1], out var i))
                {
                    part = raw[..bracket];
                    index = i;
                }
                if (part.Length > 0)
                {
                    if (current.ValueKind != JsonValueKind.Object)
                        return null;
                    var match = current.EnumerateObject().FirstOrDefault(p => p.Name.Equals(part, StringComparison.OrdinalIgnoreCase));
                    if (match.Value.ValueKind == JsonValueKind.Undefined)
                        return null;
                    current = match.Value;
                }
                if (index >= 0)
                {
                    if (current.ValueKind != JsonValueKind.Array || index >= current.GetArrayLength())
                        return null;
                    current = current[index];
                }
            }
            return current.ValueKind switch
            {
                JsonValueKind.String => current.GetString(),
                JsonValueKind.Null or JsonValueKind.Undefined => null,
                _ => current.GetRawText()
            };
        }
    }
}
