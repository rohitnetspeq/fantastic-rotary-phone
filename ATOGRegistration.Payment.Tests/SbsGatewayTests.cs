using ATOGRegistration.Payment.Interfaces;
using ATOGRegistration.Payment.Models.Dtos;
using ATOGRegistration.Payment.Models.Entities;
using ATOGRegistration.Payment.Models.Enums;
using ATOGRegistration.Payment.Services.Gateways;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace ATOGRegistration.Payment.Tests
{
    /// <summary>State Bank of Sikkim (SBSePAY): pipe strings with a salted SHA-256 checksum, a JSON status API, no webhooks.</summary>
    public class SbsGatewayTests
    {
        private const string Salt = "d70b9e60f3a2d96d8983e7c9b9876a4f68e071eed38f7e4054c65e2765be7596";

        private sealed class FakeHttp : HttpMessageHandler, IHttpClientFactory
        {
            public List<(HttpRequestMessage Request, string Body)> Requests { get; } = new();
            public Func<string, string> Answer { get; set; } = _ => "{}";

            public HttpClient CreateClient(string name) => new(this, disposeHandler: false);

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                var body = request.Content == null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken);
                Requests.Add((request, body));
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(Answer(body)) };
            }
        }

        private static readonly utblPayTransaction Transaction = new() { OrderId = "P2612220001ABC", Amount = 1500m, PayerName = "Ganesh | Subba=" };

        private static GatewayAccount Account() => new()
        {
            Merchant = new utblPayMerchant
            {
                Gateway = PayGateway.Sbs, Environment = PayEnvironment.Test, MerchantKey = "sbs_uat_2020", ClientId = "0030", ItemCode = "800.01",
                ServiceCode = "DC", DisplayName = "Department"
            },
            Secret = Salt
        };

        private static string Sha256(string text) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text))).ToLowerInvariant();

        [Fact]
        public async Task The_checkout_posts_encdata_in_the_documented_order_with_the_salted_checksum()
        {
            var gateway = new SbsGateway(new FakeHttp(), new GatewayUrls());
            var checkout = await gateway.CreateCheckoutAsync(Account(), Transaction,
                new CheckoutContext { ReturnUrl = "https://sdmis.test/Payments/Return/1", Title = "Registration Fee" }, default);

            const string plain = "merchant_code=sbs_uat_2020|merchant_ref_no=P2612220001ABC|amount=1500.00|return_url=https://sdmis.test/Payments/Return/1"
                + "|payee_name=Ganesh  Subba|major_head_code=0030|sub_major_head=800.01|prod_desc=Registration Fee";
            Assert.Equal(CheckoutModes.Post, checkout.Mode);
            Assert.Equal("https://www.sbsebr.com/sbsuat/UATInitiateTransaction/PaymentRequestGOS", checkout.Url);
            Assert.Equal(plain + "|checkSum=" + Sha256(plain + "|salt=" + Salt), checkout.Fields["encdata"]);
            Assert.DoesNotContain(Salt, checkout.Fields["encdata"]);
        }

        [Fact]
        public async Task The_return_is_trusted_only_with_its_checksum()
        {
            var gateway = new SbsGateway(new FakeHttp(), new GatewayUrls());
            const string signed = "sbs_ref_no=IKAAABZTV6|merchant_ref_no=P2612220001ABC|amount=1500.00|status=Success|status_desc=CompletedSuccessfully";
            var message = new GatewayMessage { Fields = { ["encdata"] = signed + "|checkSum=" + Sha256(signed + "|salt=" + Salt).ToUpperInvariant() } };

            var outcome = await gateway.ReadReturnAsync(Account(), Transaction, message, default);
            Assert.True(outcome.Verified);
            Assert.Equal(PayStatus.Success, outcome.Status);
            Assert.Equal("P2612220001ABC", outcome.OrderId);
            Assert.Equal(1500m, outcome.Amount);
            Assert.Equal("IKAAABZTV6", outcome.GatewayPaymentId);

            var tampered = new GatewayMessage { Fields = { ["encdata"] = signed.Replace("1500.00", "1.00") + "|checkSum=" + Sha256(signed + "|salt=" + Salt) } };
            Assert.False((await gateway.ReadReturnAsync(Account(), Transaction, tampered, default)).Verified);
        }

        [Fact]
        public async Task The_status_query_posts_json_and_checks_the_answers_hash()
        {
            var http = new FakeHttp();
            var gateway = new SbsGateway(http, new GatewayUrls());
            string Answer(string status, string description, bool good) => JsonSerializer.Serialize(new Dictionary<string, string>
            {
                ["merchant_code"] = "sbs_uat_2020", ["merchant_ref_no"] = "P2612220001ABC", ["amount"] = "1500.00", ["sbs_ref_no"] = "IKAAABZTV6",
                ["status"] = status, ["status_description"] = description,
                ["hash"] = good ? Sha256($"sbs_uat_2020|P2612220001ABC|1500.00|IKAAABZTV6|{status}|{description}|{Salt}") : new string('0', 64)
            });

            http.Answer = _ => Answer("Success", "Amount received", good: true);
            var paid = await gateway.QueryStatusAsync(Account(), Transaction, default);
            Assert.Equal("https://www.sbsebr.com/sbsuatscheduler/api/GetStatus", http.Requests[0].Request.RequestUri!.ToString());
            using (var sent = JsonDocument.Parse(http.Requests[0].Body))
            {
                Assert.Equal("1500.00", sent.RootElement.GetProperty("amount").GetString());
                Assert.Equal(Sha256($"sbs_uat_2020|P2612220001ABC|1500.00|{Salt}"), sent.RootElement.GetProperty("hash").GetString());
            }
            Assert.Equal(PayStatus.Success, paid.Status);
            Assert.Equal("IKAAABZTV6", paid.GatewayPaymentId);

            http.Answer = _ => Answer("Success", "Amount received", good: false);
            Assert.Null((await gateway.QueryStatusAsync(Account(), Transaction, default)).Status);

            http.Answer = _ => Answer("Hash Mismatch", "Hash does not match", good: true);
            Assert.Null((await gateway.QueryStatusAsync(Account(), Transaction, default)).Status);
        }

        [Fact]
        public async Task Live_accounts_need_the_urls_sbs_gave()
        {
            var account = Account();
            account.Merchant.Environment = PayEnvironment.Live;
            var gateway = new SbsGateway(new FakeHttp(), new GatewayUrls());
            await Assert.ThrowsAsync<PaymentException>(() => gateway.CreateCheckoutAsync(account, Transaction, new CheckoutContext { ReturnUrl = "https://x.test/r" }, default));

            account.Merchant.PaymentPageUrl = "https://www.sbsebr.com/live/PaymentRequestGOS";
            var checkout = await gateway.CreateCheckoutAsync(account, Transaction, new CheckoutContext { ReturnUrl = "https://x.test/r" }, default);
            Assert.Equal("https://www.sbsebr.com/live/PaymentRequestGOS", checkout.Url);
        }
    }
}
