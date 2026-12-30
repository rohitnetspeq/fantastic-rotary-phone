using ATOGRegistration.Payment.Interfaces;
using ATOGRegistration.Payment.Models.Dtos;
using ATOGRegistration.Payment.Models.Entities;
using ATOGRegistration.Payment.Models.Enums;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace ATOGRegistration.Payment.Services.Gateways
{
    /// <summary>
    /// Razorpay Standard Checkout:
    /// order     POST /v1/orders (amount in paise, receipt = our order id), basic auth key id : key secret
    /// pay       checkout.js with the order id; with callback_url it posts razorpay_payment_id/order_id/signature back
    /// return    signature = hmac_sha256(order_id|payment_id, key secret)
    /// status    GET /v1/orders/{order id}/payments (captured = paid)
    /// webhook   X-Razorpay-Signature = hmac_sha256(raw body, webhook secret); events payment.captured, order.paid, payment.failed
    /// Test and live use the same URLs; the keys decide the mode.
    /// </summary>
    public class RazorpayGateway : IPaymentGateway
    {

        private readonly IHttpClientFactory _http;
        private readonly GatewayUrls _urls;

        public RazorpayGateway(IHttpClientFactory http, GatewayUrls urls)
        {
            _http = http;
            _urls = urls;
        }

        public PayGateway Gateway => PayGateway.Razorpay;

        public async Task<GatewayCheckout> CreateCheckoutAsync(GatewayAccount account, utblPayTransaction transaction, CheckoutContext context, CancellationToken cancellationToken)
        {
            var order = new JsonObject
            {
                ["amount"] = Paise(transaction.Amount),
                ["currency"] = transaction.Currency,
                ["receipt"] = transaction.OrderId,
                ["notes"] = new JsonObject
                {
                    ["application"] = transaction.SubjectNumber ?? transaction.SubjectId,
                    ["purpose"] = transaction.Purpose
                }
            };

            var request = Request(account, HttpMethod.Post, "orders");
            request.Content = new StringContent(order.ToJsonString(), Encoding.UTF8, "application/json");
            var (status, body) = await GatewayHelpers.SendAsync(_http, request, cancellationToken);
            var json = GatewayHelpers.ParseJson(body);
            var orderId = json?.Text("id");
            if (status is < 200 or >= 300 || string.IsNullOrEmpty(orderId))
                throw new PaymentException(PaymentErrorCode.Gateway, "Razorpay refused the payment: " + (json?.Child("error")?.Text("description") ?? $"HTTP {status}"));

            var options = new JsonObject
            {
                ["key"] = account.Merchant.MerchantKey,
                ["amount"] = Paise(transaction.Amount),
                ["currency"] = transaction.Currency,
                ["name"] = account.Merchant.DisplayName,
                ["description"] = context.Title ?? "Application fee",
                ["order_id"] = orderId,
                ["callback_url"] = context.ReturnUrl,
                ["redirect"] = true,
                ["prefill"] = new JsonObject
                {
                    ["name"] = transaction.PayerName,
                    ["email"] = transaction.PayerEmail ?? string.Empty,
                    ["contact"] = GatewayHelpers.Digits(transaction.PayerPhone) ?? string.Empty
                },
                ["notes"] = new JsonObject { ["order"] = transaction.OrderId }
            };

            return new GatewayCheckout
            {
                Mode = CheckoutModes.Razorpay,
                Url = _urls.PaymentPage(account.Merchant),
                Options = options.ToJsonString(),
                GatewayOrderId = orderId
            };
        }

        public async Task<GatewayOutcome> ReadReturnAsync(GatewayAccount account, utblPayTransaction transaction, GatewayMessage message, CancellationToken cancellationToken)
        {
            var paymentId = message.Fields.GetValueOrDefault("razorpay_payment_id");
            var orderId = message.Fields.GetValueOrDefault("razorpay_order_id");
            var signature = message.Fields.GetValueOrDefault("razorpay_signature");

            var verified = !string.IsNullOrEmpty(paymentId)
                && orderId == transaction.GatewayOrderId
                && GatewayHelpers.SameText(GatewayHelpers.HmacSha256Hex(account.Secret, $"{orderId}|{paymentId}"), signature);
            if (!verified)
            {
                // A failed/cancelled checkout posts error[...] fields, which are not signed: the status query decides
                return new GatewayOutcome
                {
                    Verified = false,
                    OrderId = transaction.OrderId,
                    Message = message.Fields.GetValueOrDefault("error[description]"),
                    Payload = message.Fields
                };
            }

            // The signature proves the payment belongs to the order; its state and amount come from Razorpay
            var status = await QueryStatusAsync(account, transaction, cancellationToken);
            return new GatewayOutcome
            {
                Verified = true,
                Status = status.Status,
                OrderId = transaction.OrderId,
                Amount = status.Amount,
                GatewayOrderId = orderId,
                GatewayPaymentId = status.GatewayPaymentId ?? paymentId,
                BankReference = status.BankReference,
                PaymentMode = status.PaymentMode,
                Message = status.Message,
                Payload = message.Fields.Where(f => f.Key != "razorpay_signature").ToDictionary(f => f.Key, f => f.Value)
            };
        }

        public async Task<GatewayOutcome> QueryStatusAsync(GatewayAccount account, utblPayTransaction transaction, CancellationToken cancellationToken)
        {
            if (string.IsNullOrEmpty(transaction.GatewayOrderId))
                return new GatewayOutcome { Verified = true, OrderId = transaction.OrderId };

            var (status, body) = await GatewayHelpers.SendAsync(_http,
                Request(account, HttpMethod.Get, $"orders/{Uri.EscapeDataString(transaction.GatewayOrderId)}/payments"), cancellationToken);
            var json = GatewayHelpers.ParseJson(body);
            if (status is < 200 or >= 300 || json?.Child("items") is not { ValueKind: JsonValueKind.Array } items)
                throw new PaymentException(PaymentErrorCode.Gateway, "Razorpay did not return the payment status: " + (json?.Child("error")?.Text("description") ?? $"HTTP {status}"));

            var payments = items.EnumerateArray().ToList();
            var payment = payments.FirstOrDefault(p => p.Text("status") == "captured") is { ValueKind: JsonValueKind.Object } captured ? captured
                : payments.FirstOrDefault(p => p.Text("status") == "authorized") is { ValueKind: JsonValueKind.Object } authorized ? authorized
                : payments.Count > 0 ? payments[0] : (JsonElement?)null;

            if (payment == null)
                return new GatewayOutcome { Verified = true, OrderId = transaction.OrderId, Payload = json };

            return PaymentOutcome(payment.Value, transaction.OrderId, verified: true);
        }

        public Task<GatewayOutcome> ReadWebhookAsync(GatewayAccount account, GatewayMessage message, CancellationToken cancellationToken)
        {
            var body = message.Body ?? string.Empty;
            var verified = !string.IsNullOrEmpty(account.WebhookSecret)
                && GatewayHelpers.SameText(GatewayHelpers.HmacSha256Hex(account.WebhookSecret!, body), message.Headers.GetValueOrDefault("X-Razorpay-Signature"));

            var json = GatewayHelpers.ParseJson(body);
            var payment = json?.Child("payload")?.Child("payment")?.Child("entity");
            var receipt = json?.Child("payload")?.Child("order")?.Child("entity")?.Text("receipt");
            if (!verified || payment == null)
                return Task.FromResult(new GatewayOutcome { Verified = verified, OrderId = receipt, Payload = json });

            var outcome = PaymentOutcome(payment.Value, receipt, verified);
            return Task.FromResult(outcome);
        }

        // ------------------------------------------------------------------ helpers

        private static GatewayOutcome PaymentOutcome(JsonElement payment, string? orderId, bool verified)
        {
            var amountPaise = decimal.TryParse(payment.Text("amount"), out var paise) ? paise : (decimal?)null;
            return new GatewayOutcome
            {
                Verified = verified,
                Status = payment.Text("status") switch
                {
                    "captured" => PayStatus.Success,
                    "failed" => PayStatus.Failed,
                    "refunded" => PayStatus.Failed,
                    _ => PayStatus.Pending
                },
                OrderId = orderId ?? payment.Child("notes")?.Text("order"),
                Amount = amountPaise / 100m,
                GatewayOrderId = payment.Text("order_id"),
                GatewayPaymentId = payment.Text("id"),
                BankReference = payment.Child("acquirer_data")?.Text("bank_transaction_id") ?? payment.Child("acquirer_data")?.Text("rrn"),
                PaymentMode = payment.Text("method"),
                Message = payment.Text("error_description"),
                Payload = payment
            };
        }

        private static long Paise(decimal amount) => (long)Math.Round(amount * 100m, MidpointRounding.AwayFromZero);

        private HttpRequestMessage Request(GatewayAccount account, HttpMethod method, string path)
        {
            var request = new HttpRequestMessage(method, GatewayUrls.Join(_urls.Api(account.Merchant), path));
            request.Headers.Authorization = new AuthenticationHeaderValue("Basic",
                Convert.ToBase64String(Encoding.UTF8.GetBytes($"{account.Merchant.MerchantKey}:{account.Secret}")));
            return request;
        }
    }
}
