using ATOGRegistration.Payment.Interfaces;
using ATOGRegistration.Payment.Models.Dtos;
using ATOGRegistration.Payment.Models.Entities;
using ATOGRegistration.Payment.Models.Enums;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace ATOGRegistration.Payment.Services.Gateways
{
    /// <summary>
    /// State Bank of Sikkim payment gateway (SBSePAY merchant integration, May 2021; Transaction Query API, Feb 2023).
    /// The account: merchant code (MerchantKey), salt (Secret), major head code (ClientId, 4 digits) and sub major head
    /// (ItemCode, e.g. 800.01).
    /// pay       POST encdata = "merchant_code=…|merchant_ref_no=…|amount=…|return_url=…|payee_name=…|major_head_code=…|
    ///           sub_major_head=…|prod_desc=…|checkSum=" + sha256(the same string + "|salt=" + salt) to the payment page
    /// response  POST encdata = "sbs_ref_no=…|merchant_ref_no=…|amount=…|status=…|status_desc=…|checkSum=…" to the
    ///           return URL; checkSum = sha256(everything before "|checkSum" + "|salt=" + salt)
    /// status    POST JSON { merchant_code, merchant_ref_no, amount, hash = sha256(code|ref|amount|salt) } to the status
    ///           API; the answer's hash = sha256(merchant_code|merchant_ref_no|amount|sbs_ref_no|status|status_description|salt)
    /// SBS has no webhook: payments the payer never came back from are confirmed by the status worker.
    /// </summary>
    public class SbsGateway : IPaymentGateway
    {
        private readonly IHttpClientFactory _http;
        private readonly GatewayUrls _urls;

        public SbsGateway(IHttpClientFactory http, GatewayUrls urls)
        {
            _http = http;
            _urls = urls;
        }

        public PayGateway Gateway => PayGateway.Sbs;

        public Task<GatewayCheckout> CreateCheckoutAsync(GatewayAccount account, utblPayTransaction transaction, CheckoutContext context, CancellationToken cancellationToken)
        {
            var merchant = account.Merchant;
            if (string.IsNullOrWhiteSpace(merchant.ClientId) || string.IsNullOrWhiteSpace(merchant.ItemCode))
                throw new PaymentException(PaymentErrorCode.Validation,
                    "The State Bank of Sikkim account has no major head / sub major head. Please contact the office.");
            if (context.ReturnUrl.Length > 200)
                throw new PaymentException(PaymentErrorCode.Validation, "The return address is longer than State Bank of Sikkim allows (200 characters).");

            var fields = new (string Name, string Value)[]
            {
                ("merchant_code", merchant.MerchantKey),
                ("merchant_ref_no", transaction.OrderId),
                ("amount", GatewayHelpers.Amount(transaction.Amount)),
                ("return_url", context.ReturnUrl),
                ("payee_name", GatewayHelpers.Clean(transaction.PayerName, Plain, 50, "Applicant")),
                ("major_head_code", merchant.ClientId.Trim()),
                ("sub_major_head", merchant.ItemCode.Trim()),
                ("prod_desc", GatewayHelpers.Clean(context.Title, Plain, 100, "Application fee"))
            };
            var plain = string.Join('|', fields.Select(f => f.Name + "=" + f.Value));

            return Task.FromResult(new GatewayCheckout
            {
                Mode = CheckoutModes.Post,
                Url = _urls.PaymentPage(merchant),
                Fields = new Dictionary<string, string> { ["encdata"] = plain + "|checkSum=" + Checksum(plain, account.Secret) }
            });
        }

        public Task<GatewayOutcome> ReadReturnAsync(GatewayAccount account, utblPayTransaction transaction, GatewayMessage message, CancellationToken cancellationToken)
        {
            var encdata = message.Fields.GetValueOrDefault("encdata") ?? FormValue(message.Body, "encdata");
            return Task.FromResult(ReadResponse(encdata, account.Secret));
        }

        /// <summary>SBS sends no webhooks; anything posted here is not trusted.</summary>
        public Task<GatewayOutcome> ReadWebhookAsync(GatewayAccount account, GatewayMessage message, CancellationToken cancellationToken) =>
            Task.FromResult(new GatewayOutcome { Verified = false, Message = "State Bank of Sikkim sends no webhooks." });

        public async Task<GatewayOutcome> QueryStatusAsync(GatewayAccount account, utblPayTransaction transaction, CancellationToken cancellationToken)
        {
            var code = account.Merchant.MerchantKey;
            var amount = GatewayHelpers.Amount(transaction.Amount);
            var request = new Dictionary<string, string>
            {
                ["merchant_code"] = code,
                ["merchant_ref_no"] = transaction.OrderId,
                ["amount"] = amount,
                ["hash"] = Sha256Hex($"{code}|{transaction.OrderId}|{amount}|{account.Secret}")
            };

            var (_, body) = await GatewayHelpers.SendAsync(_http,
                new HttpRequestMessage(HttpMethod.Post, _urls.StatusApi(account.Merchant))
                {
                    Content = new StringContent(JsonSerializer.Serialize(request), Encoding.UTF8, "application/json")
                },
                cancellationToken);

            var json = GatewayHelpers.ParseJson(body);
            if (json is not { ValueKind: JsonValueKind.Object } answer)
                return new GatewayOutcome { Verified = true, OrderId = transaction.OrderId, Message = "State Bank of Sikkim gave no status.", Payload = body };

            var text = (string name) => answer.Text(name) ?? string.Empty;
            var verified = StatusHashes(text("merchant_code"), text("merchant_ref_no"), text("amount"), text("sbs_ref_no"), text("status"),
                    text("status_description"), account.Secret)
                .Any(h => GatewayHelpers.SameText(h, text("hash").ToLowerInvariant()));
            // An answer whose hash does not check out says nothing (asked again later)
            return new GatewayOutcome
            {
                Verified = true,
                Status = verified ? MapStatus(text("status")) : null,
                OrderId = answer.Text("merchant_ref_no") ?? transaction.OrderId,
                Amount = GatewayHelpers.ParseAmount(answer.Text("amount")),
                GatewayPaymentId = Reference(answer.Text("sbs_ref_no")),
                Message = verified ? answer.Text("status_description") : "State Bank of Sikkim's status answer failed its hash check.",
                Payload = answer.EnumerateObject().Where(p => p.Name != "hash").ToDictionary(p => p.Name, p => p.Value.ToString())
            };
        }

        // ------------------------------------------------------------------ helpers

        internal static GatewayOutcome ReadResponse(string? encdata, string salt)
        {
            var data = encdata ?? string.Empty;
            var marker = data.LastIndexOf("|checkSum=", StringComparison.Ordinal);
            var signed = marker < 0 ? data : data[..marker];
            var sent = marker < 0 ? null : data[(marker + "|checkSum=".Length)..].Trim();
            var fields = Parse(signed);
            var verified = sent != null && GatewayHelpers.SameText(Checksum(signed, salt), sent.ToLowerInvariant());

            return new GatewayOutcome
            {
                Verified = verified,
                Status = MapStatus(fields.GetValueOrDefault("status")),
                OrderId = fields.GetValueOrDefault("merchant_ref_no"),
                Amount = GatewayHelpers.ParseAmount(fields.GetValueOrDefault("amount")),
                GatewayPaymentId = Reference(fields.GetValueOrDefault("sbs_ref_no")),
                Message = fields.GetValueOrDefault("status_desc"),
                Payload = fields
            };
        }

        /// <summary>sha256 of the pipe string with the salt appended as "|salt=…" (request and browser response).</summary>
        internal static string Checksum(string plain, string salt) => Sha256Hex(plain + "|salt=" + salt);

        /// <summary>
        /// The status answer's hash as documented (with status), and as the document's field list reads it (without);
        /// both are salted, so either proves the answer came from SBS.
        /// </summary>
        internal static IEnumerable<string> StatusHashes(string code, string orderId, string amount, string reference, string status, string description, string salt)
        {
            yield return Sha256Hex($"{code}|{orderId}|{amount}|{reference}|{status}|{description}|{salt}");
            yield return Sha256Hex($"{code}|{orderId}|{amount}|{reference}|{description}|{salt}");
        }

        internal static string Sha256Hex(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value))).ToLowerInvariant();

        /// <summary>Success, Failure, Pending; anything else (Hash Mismatch, Error) says nothing definite.</summary>
        private static PayStatus? MapStatus(string? status) => status?.Trim().ToLowerInvariant() switch
        {
            "success" => PayStatus.Success,
            "failure" or "failed" => PayStatus.Failed,
            "pending" => PayStatus.Pending,
            _ => null
        };

        private static string? Reference(string? value) => string.IsNullOrWhiteSpace(value) || value.Trim() == "NA" ? null : value.Trim();

        /// <summary>Characters that cannot break the pipe string (no '|' or '=').</summary>
        private static bool Plain(char c) => char.IsLetterOrDigit(c) || c is ' ' or '-' or '.' or ',' or '(' or ')' or '/' or '&' or '\'';

        private static Dictionary<string, string> Parse(string data)
        {
            var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var pair in data.Split('|', StringSplitOptions.RemoveEmptyEntries))
            {
                var index = pair.IndexOf('=');
                if (index > 0)
                    result[pair[..index].Trim()] = pair[(index + 1)..].Trim();
            }
            return result;
        }

        private static string? FormValue(string? body, string name)
        {
            foreach (var pair in (body ?? string.Empty).Split('&', StringSplitOptions.RemoveEmptyEntries))
            {
                var index = pair.IndexOf('=');
                if (index > 0 && Uri.UnescapeDataString(pair[..index].Replace('+', ' ')) == name)
                    return Uri.UnescapeDataString(pair[(index + 1)..].Replace('+', ' '));
            }
            return null;
        }
    }
}
