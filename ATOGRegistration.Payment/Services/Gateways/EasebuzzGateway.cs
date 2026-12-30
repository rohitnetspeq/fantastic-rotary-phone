using ATOGRegistration.Payment.Interfaces;
using ATOGRegistration.Payment.Models.Dtos;
using ATOGRegistration.Payment.Models.Entities;
using ATOGRegistration.Payment.Models.Enums;
using System.Text.Json;

namespace ATOGRegistration.Payment.Services.Gateways
{
    /// <summary>
    /// Easebuzz hosted checkout (as in Easebuzz's own integration kit):
    /// initiate  POST {pay}/payment/initiateLink, hash sha512(key|txnid|amount|productinfo|firstname|email|udf1..udf10|salt) → access key
    /// pay       redirect to {pay}/pay/{access key}; the result is posted to surl/furl
    /// response  hash sha512(salt|status|udf10..udf1|email|firstname|productinfo|amount|txnid|key)
    /// status    POST {dashboard}/transaction/v2/retrieve, hash sha512(key|txnid|salt)
    /// </summary>
    public class EasebuzzGateway : IPaymentGateway
    {
        private static readonly string[] Udfs = { "udf1", "udf2", "udf3", "udf4", "udf5", "udf6", "udf7", "udf8", "udf9", "udf10" };

        private readonly IHttpClientFactory _http;
        private readonly GatewayUrls _urls;

        public EasebuzzGateway(IHttpClientFactory http, GatewayUrls urls)
        {
            _http = http;
            _urls = urls;
        }

        public PayGateway Gateway => PayGateway.Easebuzz;


        public async Task<GatewayCheckout> CreateCheckoutAsync(GatewayAccount account, utblPayTransaction transaction, CheckoutContext context, CancellationToken cancellationToken)
        {
            var phone = GatewayHelpers.Digits(transaction.PayerPhone);
            if (string.IsNullOrWhiteSpace(transaction.PayerEmail) || phone == null)
                throw new PaymentException(PaymentErrorCode.Validation,
                    "Easebuzz needs the payer's email address and mobile number, and none was found in the application, your profile or the payment settings. Please contact the office.");

            var fields = new Dictionary<string, string>
            {
                ["key"] = account.Merchant.MerchantKey,
                ["txnid"] = transaction.OrderId,
                ["amount"] = GatewayHelpers.Amount(transaction.Amount),
                ["productinfo"] = GatewayHelpers.Clean(context.Title, c => char.IsLetterOrDigit(c) || c is ' ' or '-' or '|', 45, "Application fee"),
                ["firstname"] = GatewayHelpers.Clean(transaction.PayerName, c => char.IsLetterOrDigit(c) || "&'-._ ()/,@".Contains(c), 150, "Applicant"),
                ["email"] = transaction.PayerEmail!.Trim(),
                ["phone"] = phone,
                ["surl"] = context.ReturnUrl,
                ["furl"] = context.ReturnUrl,
                ["udf1"] = transaction.SubjectNumber ?? string.Empty,
                ["udf2"] = transaction.Purpose
            };
            fields["hash"] = RequestHash(fields, account.Secret);

            // udf8-10 are part of the hash but not sent; empty values are not sent
            var body = fields.Where(f => f.Value.Length > 0 && f.Key is not ("udf8" or "udf9" or "udf10")).ToDictionary(f => f.Key, f => f.Value);
            if (!string.IsNullOrWhiteSpace(account.Merchant.ItemCode))
                body["sub_merchant_id"] = account.Merchant.ItemCode!;

            var (_, responseBody) = await GatewayHelpers.SendAsync(_http,
                new HttpRequestMessage(HttpMethod.Post, GatewayUrls.Join(_urls.Api(account.Merchant), "payment/initiateLink")) { Content = new FormUrlEncodedContent(body) },
                cancellationToken);

            var json = GatewayHelpers.ParseJson(responseBody);
            var accessKey = json?.Text("data");
            if (json?.Text("status") != "1" || string.IsNullOrEmpty(accessKey) || accessKey.Length != 64 || !accessKey.All(Uri.IsHexDigit))
                throw new PaymentException(PaymentErrorCode.Gateway, "Easebuzz refused the payment: " + (json?.Text("error_desc") ?? accessKey ?? "no response"));

            return new GatewayCheckout
            {
                Mode = CheckoutModes.Redirect,
                Url = GatewayUrls.Join(_urls.PaymentPage(account.Merchant), accessKey),
                GatewayOrderId = accessKey
            };
        }

        public Task<GatewayOutcome> ReadReturnAsync(GatewayAccount account, utblPayTransaction transaction, GatewayMessage message, CancellationToken cancellationToken) =>
            Task.FromResult(ReadResponse(account, message.Fields));

        /// <summary>Easebuzz webhooks post the same fields (and hash) as the browser response.</summary>
        public Task<GatewayOutcome> ReadWebhookAsync(GatewayAccount account, GatewayMessage message, CancellationToken cancellationToken)
        {
            var fields = message.Fields.Count > 0 ? message.Fields : ParseBody(message.Body);
            return Task.FromResult(ReadResponse(account, fields));
        }

        public async Task<GatewayOutcome> QueryStatusAsync(GatewayAccount account, utblPayTransaction transaction, CancellationToken cancellationToken)
        {
            var fields = new Dictionary<string, string>
            {
                ["key"] = account.Merchant.MerchantKey,
                ["txnid"] = transaction.OrderId
            };
            fields["hash"] = GatewayHelpers.Sha512Hex($"{fields["key"]}|{fields["txnid"]}|{account.Secret}");

            var (_, body) = await GatewayHelpers.SendAsync(_http,
                new HttpRequestMessage(HttpMethod.Post, GatewayUrls.Join(_urls.StatusApi(account.Merchant), "transaction/v2/retrieve")) { Content = new FormUrlEncodedContent(fields) },
                cancellationToken);

            var json = GatewayHelpers.ParseJson(body);
            var record = PickRecord(json?.Child("msg"));
            if (record == null)
                return new GatewayOutcome { Verified = true, OrderId = transaction.OrderId, Message = json?.Child("msg")?.ToString(), Payload = json };

            return Outcome(record.Value.EnumerateObject().ToDictionary(p => p.Name, p => p.Value.ToString(), StringComparer.OrdinalIgnoreCase),
                verified: true, payload: record);
        }

        // ------------------------------------------------------------------ helpers

        private static GatewayOutcome ReadResponse(GatewayAccount account, IReadOnlyDictionary<string, string> fields)
        {
            var verified = fields.TryGetValue("hash", out var hash)
                && string.Equals(fields.GetValueOrDefault("key"), account.Merchant.MerchantKey, StringComparison.Ordinal)
                && GatewayHelpers.SameText(ResponseHash(fields, account.Secret), hash?.ToLowerInvariant());
            return Outcome(fields, verified, fields.Where(f => f.Key != "hash").ToDictionary(f => f.Key, f => f.Value));
        }

        private static GatewayOutcome Outcome(IReadOnlyDictionary<string, string> fields, bool verified, object payload) => new()
        {
            Verified = verified,
            Status = MapStatus(fields.GetValueOrDefault("status")),
            OrderId = fields.GetValueOrDefault("txnid"),
            Amount = GatewayHelpers.ParseAmount(fields.GetValueOrDefault("amount")),
            GatewayPaymentId = fields.GetValueOrDefault("easepayid"),
            BankReference = fields.GetValueOrDefault("bank_ref_num"),
            PaymentMode = fields.GetValueOrDefault("mode"),
            Message = fields.GetValueOrDefault("error_Message") ?? fields.GetValueOrDefault("error"),
            Payload = payload
        };

        internal static string RequestHash(IReadOnlyDictionary<string, string> fields, string salt)
        {
            var sequence = new[] { "key", "txnid", "amount", "productinfo", "firstname", "email" }.Concat(Udfs);
            return GatewayHelpers.Sha512Hex(string.Join('|', sequence.Select(f => fields.GetValueOrDefault(f) ?? string.Empty)) + "|" + salt);
        }

        internal static string ResponseHash(IReadOnlyDictionary<string, string> fields, string salt)
        {
            var sequence = Udfs.Reverse().Concat(new[] { "email", "firstname", "productinfo", "amount", "txnid", "key" });
            return GatewayHelpers.Sha512Hex(salt + "|" + fields.GetValueOrDefault("status") + "|"
                + string.Join('|', sequence.Select(f => fields.GetValueOrDefault(f) ?? string.Empty)));
        }

        private static PayStatus? MapStatus(string? status) => status?.Trim().ToLowerInvariant() switch
        {
            "success" => PayStatus.Success,
            "failure" or "failed" or "bounced" => PayStatus.Failed,
            "usercancelled" or "dropped" => PayStatus.Cancelled,
            null or "" => null,
            _ => PayStatus.Pending
        };

        /// <summary>The retrieve API answers one record or a list of attempts for the txnid: a successful one wins.</summary>
        private static JsonElement? PickRecord(JsonElement? msg)
        {
            if (msg is not { } value)
                return null;
            if (value.ValueKind == JsonValueKind.Object)
                return value.TryGetProperty("txnid", out _) ? value : null;
            if (value.ValueKind != JsonValueKind.Array)
                return null;

            var records = value.EnumerateArray().Where(r => r.ValueKind == JsonValueKind.Object).ToList();
            return records.FirstOrDefault(r => r.Text("status") == "success") is { ValueKind: JsonValueKind.Object } success
                ? success
                : records.Count > 0 ? records[^1] : null;
        }

        private static Dictionary<string, string> ParseBody(string? body)
        {
            var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var pair in (body ?? string.Empty).Split('&', StringSplitOptions.RemoveEmptyEntries))
            {
                var index = pair.IndexOf('=');
                var key = Uri.UnescapeDataString((index < 0 ? pair : pair[..index]).Replace('+', ' '));
                result[key] = index < 0 ? string.Empty : Uri.UnescapeDataString(pair[(index + 1)..].Replace('+', ' '));
            }
            return result;
        }
    }
}
