using ATOGRegistration.Payment.Interfaces;
using ATOGRegistration.Payment.Models.Dtos;
using ATOGRegistration.Payment.Models.Entities;
using ATOGRegistration.Payment.Models.Enums;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace ATOGRegistration.Payment.Services.Gateways
{
    /// <summary>
    /// BillDesk v1.2 (Neo – full redirect), HMAC or symmetric JOSE:
    /// order     POST {base}/payments/ve1_2/orders/create (application/jose; BD-Traceid, BD-Timestamp headers)
    /// pay       auto-post merchantid, bdorderid, rdata to the "redirect" link of the order
    /// return    transaction_response (signed, possibly encrypted) posted to ru; auth_status 0300 paid, 0002 pending, 0399 failed
    /// status    POST {base}/payments/ve1_2/transactions/get with mercid + orderid
    /// webhook   the transaction object, signed like the API responses
    /// Base: UAT https://uat1.billdesk.com/u2, production https://api.billdesk.com.
    /// </summary>
    public class BillDeskGateway : IPaymentGateway
    {
        private readonly IHttpClientFactory _http;
        private readonly GatewayUrls _urls;

        public BillDeskGateway(IHttpClientFactory http, GatewayUrls urls)
        {
            _http = http;
            _urls = urls;
        }

        public PayGateway Gateway => PayGateway.BillDesk;


        public async Task<GatewayCheckout> CreateCheckoutAsync(GatewayAccount account, utblPayTransaction transaction, CheckoutContext context, CancellationToken cancellationToken)
        {
            var merchant = account.Merchant;
            var order = new JsonObject
            {
                ["mercid"] = merchant.MerchantKey,
                ["orderid"] = transaction.OrderId,
                ["amount"] = GatewayHelpers.Amount(transaction.Amount),
                ["order_date"] = GatewayHelpers.IndiaNow().ToString("yyyy-MM-dd'T'HH:mm:sszzz"),
                ["currency"] = "356",
                ["ru"] = context.ReturnUrl,
                ["additional_info"] = new JsonObject
                {
                    ["additional_info1"] = Info(transaction.SubjectNumber),
                    ["additional_info2"] = Info(transaction.Purpose),
                    ["additional_info3"] = "NA",
                    ["additional_info4"] = "NA",
                    ["additional_info5"] = "NA",
                    ["additional_info6"] = "NA",
                    ["additional_info7"] = "NA"
                },
                ["itemcode"] = string.IsNullOrWhiteSpace(merchant.ItemCode) ? "DIRECT" : merchant.ItemCode,
                ["device"] = new JsonObject
                {
                    ["init_channel"] = "internet",
                    ["ip"] = context.ClientIp ?? string.Empty,
                    ["user_agent"] = context.UserAgent ?? string.Empty,
                    ["accept_header"] = "text/html"
                }
            };

            var response = await CallAsync(account, "/payments/ve1_2/orders/create", order, cancellationToken);
            var link = response.Child("links") is { ValueKind: JsonValueKind.Array } links
                ? links.EnumerateArray().FirstOrDefault(l => l.Text("rel") == "redirect")
                : default;
            var parameters = link.ValueKind == JsonValueKind.Object ? link.Child("parameters") : null;
            var bdOrderId = parameters?.Text("bdorderid") ?? response.Text("bdorderid");
            if (parameters == null || string.IsNullOrEmpty(link.Text("href")) || string.IsNullOrEmpty(bdOrderId))
                throw new PaymentException(PaymentErrorCode.Gateway, "BillDesk did not return a payment link.");

            return new GatewayCheckout
            {
                Mode = CheckoutModes.Post,
                Url = link.Text("href")!,
                Fields = new Dictionary<string, string>
                {
                    ["merchantid"] = parameters.Value.Text("mercid") ?? merchant.MerchantKey,
                    ["bdorderid"] = bdOrderId,
                    ["rdata"] = parameters.Value.Text("rdata") ?? string.Empty
                },
                GatewayOrderId = bdOrderId
            };
        }

        public Task<GatewayOutcome> ReadReturnAsync(GatewayAccount account, utblPayTransaction transaction, GatewayMessage message, CancellationToken cancellationToken)
        {
            var signed = message.Fields.GetValueOrDefault("transaction_response");
            if (string.IsNullOrEmpty(signed))
            {
                // terminal_state=111: the payer closed the page. Not signed, so the status query decides.
                return Task.FromResult(new GatewayOutcome { Verified = false, OrderId = transaction.OrderId, Payload = message.Fields });
            }
            return Task.FromResult(ReadTransaction(account, signed));
        }

        public Task<GatewayOutcome> ReadWebhookAsync(GatewayAccount account, GatewayMessage message, CancellationToken cancellationToken)
        {
            var signed = message.Fields.GetValueOrDefault("transaction_response") ?? message.Body;
            return Task.FromResult(string.IsNullOrWhiteSpace(signed)
                ? new GatewayOutcome { Verified = false }
                : ReadTransaction(account, signed));
        }

        public async Task<GatewayOutcome> QueryStatusAsync(GatewayAccount account, utblPayTransaction transaction, CancellationToken cancellationToken)
        {
            var query = new JsonObject { ["mercid"] = account.Merchant.MerchantKey, ["orderid"] = transaction.OrderId };
            JsonElement response;
            try
            {
                response = await CallAsync(account, "/payments/ve1_2/transactions/get", query, cancellationToken);
            }
            catch (PaymentException ex) when (ex.Message.Contains("not found", StringComparison.OrdinalIgnoreCase))
            {
                return new GatewayOutcome { Verified = true, OrderId = transaction.OrderId, Message = ex.Message };
            }
            return Outcome(response, verified: true);
        }

        // ------------------------------------------------------------------ helpers

        private GatewayOutcome ReadTransaction(GatewayAccount account, string signed)
        {
            string? json;
            try
            {
                json = BillDeskJose.Unprotect(signed, account.Secret, account.EncryptionKey);
            }
            catch (CryptographicException)
            {
                json = null;
            }

            if (json == null || GatewayHelpers.ParseJson(json) is not { } transaction)
                return new GatewayOutcome { Verified = false, Payload = BillDeskJose.PeekPayload(signed) };
            return Outcome(transaction, verified: true);
        }

        private static GatewayOutcome Outcome(JsonElement transaction, bool verified) => new()
        {
            Verified = verified,
            Status = transaction.Text("auth_status") switch
            {
                "0300" => PayStatus.Success,
                "0002" => PayStatus.Pending,
                "0399" => PayStatus.Failed,
                _ => null
            },
            OrderId = transaction.Text("orderid"),
            Amount = GatewayHelpers.ParseAmount(transaction.Text("amount")),
            GatewayOrderId = transaction.Text("bdorderid"),
            GatewayPaymentId = transaction.Text("transactionid"),
            BankReference = transaction.Text("bank_ref_no"),
            PaymentMode = transaction.Text("payment_method_type"),
            Message = transaction.Text("transaction_error_desc"),
            Payload = transaction
        };

        /// <summary>Signs (and encrypts) the request, sends it, verifies (and decrypts) the answer.</summary>
        private async Task<JsonElement> CallAsync(GatewayAccount account, string path, JsonObject body, CancellationToken cancellationToken)
        {
            var merchant = account.Merchant;
            if (string.IsNullOrWhiteSpace(merchant.ClientId))
                throw new PaymentException(PaymentErrorCode.InvalidState, "The BillDesk client id is not configured for this service.");

            var token = BillDeskJose.Protect(body.ToJsonString(), merchant.ClientId!, account.Secret, merchant.SigningKeyId,
                account.EncryptionKey, merchant.EncryptionKeyId);

            var request = new HttpRequestMessage(HttpMethod.Post, GatewayUrls.Join(_urls.Api(merchant), path))
            {
                Content = new StringContent(token, Encoding.UTF8)
            };
            request.Content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/jose");
            request.Headers.Accept.ParseAdd("application/jose");
            request.Headers.Add("BD-Traceid", Guid.NewGuid().ToString("N"));
            request.Headers.Add("BD-Timestamp", DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString());

            var (status, responseBody) = await GatewayHelpers.SendAsync(_http, request, cancellationToken);

            // Errors may come back signed or as plain JSON
            string? json;
            try
            {
                json = responseBody.TrimStart().StartsWith('{') ? responseBody : BillDeskJose.Unprotect(responseBody, account.Secret, account.EncryptionKey);
            }
            catch (CryptographicException ex)
            {
                throw new PaymentException(PaymentErrorCode.Gateway, "BillDesk's answer could not be read: " + ex.Message, ex);
            }

            var parsed = json == null ? null : GatewayHelpers.ParseJson(json);
            if (parsed == null)
                throw new PaymentException(PaymentErrorCode.Gateway, $"BillDesk's answer could not be verified (HTTP {status}).");
            if (status is < 200 or >= 300 || parsed.Value.Text("status") is "400" or "401" or "404" or "422" or "500")
                throw new PaymentException(PaymentErrorCode.Gateway,
                    "BillDesk refused the request: " + (parsed.Value.Text("message") ?? parsed.Value.Text("error_type") ?? $"HTTP {status}"));
            return parsed.Value;
        }

        private static string Info(string? value)
        {
            var cleaned = GatewayHelpers.Clean(value, c => char.IsLetterOrDigit(c) || c is '-' or '_' or '/' or ' ', 100, "NA");
            return cleaned;
        }
    }
}
