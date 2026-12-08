using Microsoft.Extensions.DependencyInjection;
using ATOGRegistration.Payment.Interfaces;
using ATOGRegistration.Payment.Models.Dtos;
using ATOGRegistration.Payment.Models.Entities;
using ATOGRegistration.Payment.Models.Enums;
using ATOGRegistration.Payment.Services;
using ATOGRegistration.Payment.Services.Gateways;

namespace ATOGRegistration.Payment.Tests
{
    /// <summary>
    /// A gateway account's own URLs (API, payment page, status), else the gateway's standard ones for its mode; the
    /// payer's return address on the account's site address; the full webhook URL.
    /// </summary>
    public class GatewayUrlTests : IDisposable
    {
        private readonly PaymentTestHost _host = new(o => o.PublicApiUrl = "https://api.sdmis.test/");

        public void Dispose() => _host.Dispose();

        private Task<PaymentResult<MerchantDto>> SaveAsync(SaveMerchantRequest request, int? id = null) =>
            _host.WithAsync(sp => sp.GetRequiredService<IPaymentAdminService>().SaveMerchantAsync(id, request, "admin"));

        private static SaveMerchantRequest Account(PayGateway gateway = PayGateway.Easebuzz) => new()
        {
            ServiceCode = "SERVICE_A", DisplayName = "Department", Gateway = gateway, MerchantKey = "KEY", Secret = "SALT",
            ClientId = gateway == PayGateway.BillDesk ? "CLIENT" : null
        };

        [Fact]
        public void Without_its_own_urls_an_account_uses_the_standard_ones_of_its_gateway_and_mode()
        {
            var urls = new GatewayUrls();
            var test = new utblPayMerchant { Gateway = PayGateway.Easebuzz, Environment = PayEnvironment.Test };
            Assert.Equal("https://testpay.easebuzz.in/payment/initiateLink", GatewayUrls.Join(urls.Api(test), "payment/initiateLink"));
            Assert.Equal("https://testpay.easebuzz.in/pay/ACCESS", GatewayUrls.Join(urls.PaymentPage(test), "ACCESS"));
            Assert.Equal("https://testdashboard.easebuzz.in/transaction/v2/retrieve", GatewayUrls.Join(urls.StatusApi(test), "transaction/v2/retrieve"));

            var live = new utblPayMerchant { Gateway = PayGateway.BillDesk, Environment = PayEnvironment.Live };
            Assert.Equal("https://api.billdesk.com/payments/ve1_2/orders/create", GatewayUrls.Join(urls.Api(live), "/payments/ve1_2/orders/create"));

            var own = new utblPayMerchant { Gateway = PayGateway.Razorpay, ApiUrl = "https://proxy.test/razorpay/v1", PaymentPageUrl = "https://cdn.test/checkout.js" };
            Assert.Equal("https://proxy.test/razorpay/v1/orders", GatewayUrls.Join(urls.Api(own), "orders"));
            Assert.Equal("https://cdn.test/checkout.js", urls.PaymentPage(own));
            Assert.Equal(6, urls.AllStandard().Count);
        }

        [Fact]
        public void Appsettings_replace_the_built_in_urls_it_names_and_an_account_still_wins()
        {
            var options = new PaymentOptions();
            options.Gateways["easebuzz"] = new GatewayModeUrls { Test = new GatewayEndpointUrls { ApiUrl = "https://sandbox.easebuzz.test" } };
            var urls = new GatewayUrls(Microsoft.Extensions.Options.Options.Create(options));

            var test = new utblPayMerchant { Gateway = PayGateway.Easebuzz, Environment = PayEnvironment.Test };
            Assert.Equal("https://sandbox.easebuzz.test", urls.Api(test));
            Assert.Equal("https://testdashboard.easebuzz.in", urls.StatusApi(test));    // not named: built in
            Assert.Equal("https://pay.easebuzz.in", urls.Api(new utblPayMerchant { Gateway = PayGateway.Easebuzz, Environment = PayEnvironment.Live }));
            Assert.Equal("https://sandbox.easebuzz.test", urls.Standard(PayGateway.Easebuzz, PayEnvironment.Test).ApiUrl);

            test.ApiUrl = "https://own.test";
            Assert.Equal("https://own.test", urls.Api(test));
        }

        [Fact]
        public async Task An_account_keeps_its_urls_and_rejects_ones_that_are_not_https_addresses()
        {
            var request = Account();
            request.ApiUrl = " https://pay.example.in/ ";
            request.StatusApiUrl = "https://dash.example.in";
            request.WebhookBaseUrl = "https://hooks.example.in/api";
            var saved = await SaveAsync(request);
            Assert.True(saved.Success, saved.Message);
            Assert.Equal(("https://pay.example.in", "https://dash.example.in"), (saved.Data!.ApiUrl, saved.Data.StatusApiUrl));

            // The full webhook URL: the account's own API address, else Payment:PublicApiUrl
            Assert.Equal("https://hooks.example.in/api/api/payments/webhook/easebuzz/SERVICE_A", saved.Data.WebhookUrl);
            request.WebhookBaseUrl = null;
            Assert.Equal("https://api.sdmis.test/api/payments/webhook/easebuzz/SERVICE_A", (await SaveAsync(request, saved.Data.Id)).Data!.WebhookUrl);

            foreach (var bad in new[] { "pay.example.in", "http://pay.example.in", "https://pay.example.in/x?y=1", "ftp://pay.example.in" })
            {
                request.ApiUrl = bad;
                Assert.False((await SaveAsync(request, saved.Data.Id)).Success, bad);
            }
            request.ApiUrl = "http://localhost:5000";
            Assert.True((await SaveAsync(request, saved.Data.Id)).Success);

            request.ReturnBaseUrl = "https://sdmis.example.in/Payments";
            Assert.Contains("without a path", (await SaveAsync(request, saved.Data.Id)).Message);

            // A BillDesk account has no payment page URL of its own (BillDesk sends it)
            var billDesk = Account(PayGateway.BillDesk);
            billDesk.ApiUrl = null;
            billDesk.PaymentPageUrl = "https://page.example.in";
            Assert.Null((await SaveAsync(billDesk, saved.Data.Id)).Data!.PaymentPageUrl);
        }

        [Fact]
        public async Task The_payer_returns_to_the_accounts_site_address_when_it_has_one()
        {
            Assert.Equal("https://sdmis.gov.in/Payments/Return/{id}?x=1",
                PaymentService.WithReturnBase("http://10.0.0.5:8080/Payments/Return/{id}?x=1", "https://sdmis.gov.in/"));
            Assert.Equal("http://10.0.0.5:8080/Payments/Return/{id}", PaymentService.WithReturnBase("http://10.0.0.5:8080/Payments/Return/{id}", null));

            await _host.SetUpServiceAsync();
            var id = (await _host.WithAsync(sp => sp.GetRequiredService<IPaymentAdminService>().ListMerchantsAsync())).Single().Id;
            var request = Account();
            request.Secret = null;
            request.ReturnBaseUrl = "https://sdmis.gov.in";
            Assert.True((await SaveAsync(request, id)).Success);

            _host.Subjects.Add("a1");
            var checkout = await _host.WithAsync(sp => sp.GetRequiredService<IPaymentService>().InitiateAsync(
                new InitiatePaymentRequest { SubjectId = "a1", ReturnUrl = "https://internal.test/Payments/Return/{id}" }, "u1"));
            Assert.True(checkout.Success, checkout.Message);
            Assert.Equal($"https://sdmis.gov.in/Payments/Return/{checkout.Data!.TransactionId}", _host.Gateway.LastReturnUrl);
        }
    }
}
