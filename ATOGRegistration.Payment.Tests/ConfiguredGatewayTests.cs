using ATOGRegistration.Payment.Interfaces;
using ATOGRegistration.Payment.Models.Dtos;
using ATOGRegistration.Payment.Models.Entities;
using ATOGRegistration.Payment.Models.Enums;
using ATOGRegistration.Payment.Services.Gateways;
using System.Net;
using System.Security.Cryptography;
using System.Text;

namespace ATOGRegistration.Payment.Tests
{
    /// <summary>
    /// A gateway described on its account (a bank's own API, no webhook, no salt): requests filled from templates,
    /// signed and optionally AES-encrypted; answers read by path in any format; the browser's return not trusted.
    /// </summary>
    public class ConfiguredGatewayTests
    {
        private sealed class FakeHttp : HttpMessageHandler, IHttpClientFactory
        {
            public List<(HttpRequestMessage Request, string Body)> Requests { get; } = new();
            public Func<HttpRequestMessage, string> Answer { get; set; } = _ => "{}";

            public HttpClient CreateClient(string name) => new(this, disposeHandler: false);

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                var body = request.Content == null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken);
                Requests.Add((request, body));
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(Answer(request)) };
            }
        }

        private static readonly utblPayTransaction Transaction = new()
        {
            OrderId = "ORD123", Amount = 1250.5m, PayerName = "Karma Lepcha", PayerPhone = "+91 98765 43210", Purpose = "payment", SubjectNumber = "EC-2026-7"
        };

        private static GatewayAccount Account(string config, string secret = "", string? secret2 = null) => new()
        {
            Merchant = new utblPayMerchant { Gateway = PayGateway.Configured, MerchantKey = "SBS001", ServiceCode = "DC", ApiConfigJson = config },
            Secret = secret,
            EncryptionKey = secret2
        };

        private static string Sha256(string text) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text))).ToLowerInvariant();

        [Fact]
        public async Task A_post_checkout_fills_and_signs_the_fields()
        {
            var http = new FakeHttp();
            var checkout = await new ConfiguredGateway(http).CreateCheckoutAsync(Account(ApiGatewayDefinition.Example, secret: "S3CR3T"), Transaction,
                new CheckoutContext { ReturnUrl = "https://sdmis.example/Payments/Return/abc" }, default);

            Assert.Equal((CheckoutModes.Post, "https://pay.examplebank.in/gateway/initiate", "ORD123"), (checkout.Mode, checkout.Url, checkout.GatewayOrderId));
            Assert.Equal("1250.50", checkout.Fields["amount"]);
            Assert.Equal("https://sdmis.example/Payments/Return/abc", checkout.Fields["returnUrl"]);
            Assert.Equal(Sha256("SBS001|ORD123|1250.50|S3CR3T"), checkout.Fields["checksum"]);
            Assert.Empty(http.Requests);
        }

        [Fact]
        public async Task An_api_checkout_asks_the_bank_for_the_payment_page()
        {
            const string config = """
                {
                  "checkout": { "mode": "api", "url": "https://bank.example/api/orders", "format": "json",
                    "fields": { "mid": "{merchantKey}", "ref": "{orderId}", "amt": "{amountPaise}", "mobile": "{payerPhone}" },
                    "response": { "redirectUrl": "result.payUrl", "gatewayOrderId": "result.token", "status": "result.code", "message": "result.text" } },
                  "status": { "url": "https://bank.example/api/status", "response": { "status": "status" } },
                  "values": { "success": [ "00" ], "failed": [ "99" ] }
                }
                """;
            var http = new FakeHttp { Answer = _ => """{ "result": { "code": "01", "payUrl": "https://bank.example/pay/tok-9", "token": "tok-9" } }""" };
            var checkout = await new ConfiguredGateway(http).CreateCheckoutAsync(Account(config), Transaction, new CheckoutContext { ReturnUrl = "https://x/r" }, default);

            Assert.Equal((CheckoutModes.Redirect, "https://bank.example/pay/tok-9", "tok-9"), (checkout.Mode, checkout.Url, checkout.GatewayOrderId));
            var (request, body) = Assert.Single(http.Requests);
            Assert.Equal(HttpMethod.Post, request.Method);
            Assert.Equal("""{"mid":"SBS001","ref":"ORD123","amt":"125050","mobile":"9876543210"}""", body);

            // A refusal says why
            http.Answer = _ => """{ "result": { "code": "99", "text": "Merchant inactive" } }""";
            var refused = await Assert.ThrowsAsync<PaymentException>(() => new ConfiguredGateway(http).CreateCheckoutAsync(Account(config), Transaction, new CheckoutContext { ReturnUrl = "https://x/r" }, default));
            Assert.Contains("Merchant inactive", refused.Message);
        }

        [Fact]
        public async Task The_status_api_decides_and_its_answer_is_read_in_any_format()
        {
            const string config = """
                {
                  "checkout": { "mode": "redirect", "url": "https://bank.example/pay" },
                  "status": { "url": "https://bank.example/status?mid={merchantKey}", "method": "GET",
                    "fields": { "ref": "{orderId}" },
                    "response": { "format": "text", "delimiter": "|", "orderId": "0", "status": "1", "amount": "2", "bankReference": "3" } },
                  "values": { "success": [ "S" ], "failed": [ "F" ] },
                  "amountIn": "paise"
                }
                """;
            var http = new FakeHttp { Answer = _ => "ORD123|S|125050|BR778" };
            var gateway = new ConfiguredGateway(http);

            var paid = await gateway.QueryStatusAsync(Account(config), Transaction, default);
            Assert.Equal((true, PayStatus.Success, 1250.50m, "BR778", "ORD123"), (paid.Verified, paid.Status, paid.Amount, paid.BankReference, paid.OrderId));
            Assert.Equal("https://bank.example/status?mid=SBS001&ref=ORD123", http.Requests[0].Request.RequestUri!.ToString());

            http.Answer = _ => "ORD123|Q|125050|";
            Assert.Equal(PayStatus.Pending, (await gateway.QueryStatusAsync(Account(config), Transaction, default)).Status); // unknown: asked again later
        }

        [Fact]
        public async Task Xml_and_json_answers_are_read_by_path()
        {
            const string xml = """
                {
                  "checkout": { "mode": "redirect", "url": "https://bank.example/pay" },
                  "status": { "url": "https://bank.example/status", "response": { "format": "xml", "status": "Txn/Status", "amount": "Txn/Amount" } }
                }
                """;
            var http = new FakeHttp { Answer = _ => "<Response><Txn><Status>SUCCESS</Status><Amount>1250.50</Amount></Txn></Response>" };
            var outcome = await new ConfiguredGateway(http).QueryStatusAsync(Account(xml), Transaction, default);
            Assert.Equal((PayStatus.Success, 1250.50m), (outcome.Status, outcome.Amount));

            http.Answer = _ => """{ "items": [ { "state": "failed", "reason": "Declined by bank" } ] }""";
            var json = xml.Replace("\"format\": \"xml\", \"status\": \"Txn/Status\", \"amount\": \"Txn/Amount\"", "\"status\": \"items[0].state\", \"message\": \"items[0].reason\"");
            var failed = await new ConfiguredGateway(http).QueryStatusAsync(Account(json), Transaction, default);
            Assert.Equal((PayStatus.Failed, "Declined by bank"), (failed.Status, failed.Message));
        }

        [Fact]
        public async Task The_browsers_return_is_not_trusted_unless_signed()
        {
            var gateway = new ConfiguredGateway(new FakeHttp());
            var message = new GatewayMessage();
            message.Fields["orderNo"] = "ORD123";
            message.Fields["status"] = "SUCCESS";

            var unsigned = await gateway.ReadReturnAsync(Account(ApiGatewayDefinition.Example), Transaction, message, default);
            Assert.Equal((false, (PayStatus?)null, "ORD123"), (unsigned.Verified, unsigned.Status, unsigned.OrderId));

            const string signed = """
                {
                  "checkout": { "mode": "redirect", "url": "https://bank.example/pay" },
                  "status": { "url": "https://bank.example/status", "response": { "status": "status" } },
                  "return": { "orderIdField": "orderNo", "trustSigned": true, "signatureField": "hash",
                    "signature": { "algorithm": "hmacsha256", "template": "{field:orderNo}|{field:status}" },
                    "response": { "status": "status" } }
                }
                """;
            message.Fields["hash"] = Convert.ToHexString(HMACSHA256.HashData(Encoding.UTF8.GetBytes("K"), Encoding.UTF8.GetBytes("ORD123|SUCCESS")));
            var trusted = await gateway.ReadReturnAsync(Account(signed, secret: "K"), Transaction, message, default);
            Assert.Equal((true, (PayStatus?)PayStatus.Success), (trusted.Verified, trusted.Status));

            message.Fields["status"] = "FAILED"; // tampered
            Assert.False((await gateway.ReadReturnAsync(Account(signed, secret: "K"), Transaction, message, default)).Verified);
        }

        [Fact]
        public async Task Encrypted_requests_and_answers_use_the_accounts_key()
        {
            const string key = "0123456789ABCDEF";
            const string config = """
                {
                  "checkout": { "mode": "redirect", "url": "https://bank.example/pay" },
                  "status": { "url": "https://bank.example/status",
                    "fields": { "merchant": "{merchantKey}" },
                    "encrypt": { "field": "encData", "template": "ref={orderId}&amt={amount}" },
                    "response": { "format": "form", "decrypt": { "field": "encResp", "innerFormat": "form" }, "status": "st", "amount": "amt" } }
                }
                """;
            var cipher = new ApiCipher();
            var values = new Dictionary<string, string> { ["secret2"] = key };
            var http = new FakeHttp
            {
                Answer = _ => "encResp=" + Uri.EscapeDataString(ApiCrypto.Encrypt("st=success&amt=1250.50", cipher, values))
            };

            var outcome = await new ConfiguredGateway(http).QueryStatusAsync(Account(config, secret2: key), Transaction, default);
            Assert.Equal((PayStatus.Success, 1250.50m), (outcome.Status, outcome.Amount));

            var sent = ApiResponseData.ParseForm(http.Requests[0].Body);
            Assert.Equal("SBS001", sent["merchant"]);
            Assert.Equal("ref=ORD123&amt=1250.50", ApiCrypto.Decrypt(sent["encData"], cipher, values));
        }

        [Fact]
        public async Task A_webhook_only_names_the_order_to_ask_about()
        {
            var message = new GatewayMessage { Body = "orderNo=ORD123&status=SUCCESS" };
            var outcome = await new ConfiguredGateway(new FakeHttp()).ReadWebhookAsync(Account(ApiGatewayDefinition.Example), message, default);
            Assert.Equal((true, true, "ORD123", (PayStatus?)null), (outcome.Verified, outcome.CheckStatusNow, outcome.OrderId, outcome.Status));
        }

        [Theory]
        [InlineData("", "Enter the API configuration")]
        [InlineData("{ nope", "not valid JSON")]
        [InlineData("""{ "checkout": { "mode": "popup", "url": "https://b.in/p" }, "status": { "url": "https://b.in/s", "response": { "status": "s" } } }""", "checkout.mode")]
        [InlineData("""{ "checkout": { "url": "http://b.in/p" }, "status": { "url": "https://b.in/s", "response": { "status": "s" } } }""", "https://")]
        [InlineData("""{ "checkout": { "url": "https://b.in/p" } }""", "status.url")]
        [InlineData("""{ "checkout": { "mode": "api", "url": "https://b.in/p" }, "status": { "url": "https://b.in/s", "response": { "status": "s" } } }""", "redirectUrl")]
        [InlineData("""{ "checkout": { "url": "https://b.in/p" }, "status": { "url": "https://b.in/s", "response": { "status": "s" } }, "signature": { "algorithm": "crc32", "template": "x" } }""", "signature.algorithm")]
        public void A_definition_is_checked_before_it_is_saved(string json, string problem) =>
            Assert.Contains(problem, ApiGatewayDefinition.Check(json));

        [Fact]
        public void The_example_is_valid() => Assert.Null(ApiGatewayDefinition.Check(ApiGatewayDefinition.Example));
    }
}
