using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using ATOGRegistration.Csc;
using ATOGRegistration.Csc.Data;
using ATOGRegistration.Csc.Interfaces;
using ATOGRegistration.Csc.Models;
using ATOGRegistration.Csc.Services;
using System.Security.Cryptography;
using Xunit;

namespace ATOGRegistration.Infrastructure.Tests
{
    public class CscWalletTests : IDisposable
    {
        // CSC and the merchant, each with a 1024-bit key pair (CSC's block size)
        private readonly RSA _cscKey = RSA.Create(1024);
        private readonly RSA _merchantKey = RSA.Create(1024);
        private readonly CscDbContext _db = new(new DbContextOptionsBuilder<CscDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        private readonly FakeSubjects _subjects = new();

        private static readonly CscVle Vle = new() { UserId = "vle-1", CscId = "574907410012", Name = "Ram VLE" };

        public void Dispose()
        {
            _db.Dispose();
            _cscKey.Dispose();
            _merchantKey.Dispose();
        }

        private CscOptions Options() => new()
        {
            Enabled = true,
            MerchantId = "36238",
            ProductId = "3623867222",
            ProductName = "Sikkim GO",
            CscPublicKey = _cscKey.ExportSubjectPublicKeyInfoPem(),
            MerchantPrivateKey = _merchantKey.ExportPkcs8PrivateKeyPem(),
            ReturnUrl = "https://service.test/Csc/Callback",
            Fees = new CscFeeOptions
            {
                FirstSubmission = 50,
                NewVle = 20,
                Services = new(StringComparer.OrdinalIgnoreCase) { ["TRADE"] = new CscServiceFee { NewVle = 30 } }
            }
        };

        private CscWalletService Service() =>
            new(_db, _subjects, new NoHttp(), Microsoft.Extensions.Options.Options.Create(Options()), NullLogger<CscWalletService>.Instance);

        /// <summary>CSC's side: reads what we send with its private key, signs its answers with it.</summary>
        private CscBridgeCrypto Csc() => new(_merchantKey.ExportSubjectPublicKeyInfoPem(), _cscKey.ExportPkcs8PrivateKeyPem());

        private string Answer(utblCscPayment payment, string status = "100", string? amount = null) =>
            Csc().Encrypt(CscBridgeCrypto.Message(new Dictionary<string, string?>
            {
                ["merchant_id"] = "36238",
                ["merchant_txn"] = payment.MerchantTxn,
                ["csc_txn"] = "CSC123",
                ["csc_id"] = payment.CscId,
                ["txn_amount"] = amount ?? payment.Amount.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture),
                ["txn_status"] = status,
                ["status_message"] = status == "100" ? "Success" : "Insufficient balance"
            }));

        [Fact]
        public async Task Fee_is_first_submission_then_new_vle_per_service_and_nothing_for_citizens()
        {
            _subjects.Add("app-1", "TRADE", submittedBefore: false);
            _subjects.Add("app-2", "TRADE", submittedBefore: true);
            _subjects.Add("app-3", "OTHER", submittedBefore: true);
            var service = Service();

            var first = await service.GetFeeAsync("app-1", Vle);
            Assert.True(first.Required);
            Assert.Equal(50, first.Amount);
            Assert.Equal(CscFeeKind.FirstSubmission, first.Kind);

            Assert.Equal(30, (await service.GetFeeAsync("app-2", Vle)).Amount);
            Assert.Equal(20, (await service.GetFeeAsync("app-3", Vle)).Amount);
            Assert.False((await service.GetFeeAsync("app-1", new CscVle { UserId = "citizen" })).Required);
        }

        [Fact]
        public async Task Wallet_request_carries_the_vle_and_amount_and_a_paid_callback_settles_it_once()
        {
            _subjects.Add("app-1", "TRADE", submittedBefore: false);
            var service = Service();

            var checkout = await service.StartAsync("app-1", Vle, "/Forms/Submit/app-1", null);
            Assert.StartsWith("https://payuat.csccloud.in/v1/payment/", checkout.Url);
            var posted = checkout.Fields["message"];
            Assert.StartsWith("36238|", posted);

            var sent = CscBridgeCrypto.Fields(Csc().Decrypt(posted["36238|".Length..])!);
            Assert.Equal("574907410012", sent["csc_id"]);
            Assert.Equal("50.00", sent["txn_amount"]);
            Assert.Equal(checkout.MerchantTxn, sent["merchant_txn"]);
            Assert.Equal("https://service.test/Csc/Callback", sent["return_url"]);

            var payment = await _db.utblCscPayments.SingleAsync();
            var result = await service.HandleCallbackAsync(Answer(payment));

            Assert.Equal(CscPaymentStatus.Paid, result!.Status);
            Assert.Equal("/Forms/Submit/app-1", result.ContinueUrl);
            Assert.True(await service.HasPaidAsync("app-1", "vle-1"));
            Assert.False((await service.GetFeeAsync("app-1", Vle)).Required);
            await Assert.ThrowsAsync<CscException>(() => service.StartAsync("app-1", Vle, null, null));

            // A later failure message never undoes the payment
            await service.HandleCallbackAsync(Answer(payment, status: "101"));
            Assert.Equal(CscPaymentStatus.Paid, (await _db.utblCscPayments.AsNoTracking().SingleAsync()).Status);
            Assert.Equal(2, await _db.utblCscPaymentLogs.CountAsync());
        }

        [Fact]
        public async Task Wrong_amount_and_forged_answers_are_logged_not_applied()
        {
            _subjects.Add("app-1", "TRADE", submittedBefore: false);
            var service = Service();
            await service.StartAsync("app-1", Vle, null, null);
            var payment = await _db.utblCscPayments.SingleAsync();

            var wrongAmount = await service.HandleCallbackAsync(Answer(payment, amount: "1.00"));
            Assert.Equal(CscPaymentStatus.Pending, wrongAmount!.Status);
            Assert.Contains("txn_amount", (await _db.utblCscPaymentLogs.SingleAsync()).Problem);

            // Signed by the merchant's own key instead of CSC's
            var forged = new CscBridgeCrypto(_merchantKey.ExportSubjectPublicKeyInfoPem(), _merchantKey.ExportPkcs8PrivateKeyPem())
                .Encrypt($"merchant_txn={payment.MerchantTxn}|txn_status=100|txn_amount=50.00|");
            Assert.Null(await service.HandleCallbackAsync(forged));
            Assert.False(await service.HasPaidAsync("app-1", "vle-1"));
        }

        [Fact]
        public async Task Failed_callback_fails_the_attempt_and_a_new_one_can_start()
        {
            _subjects.Add("app-1", "TRADE", submittedBefore: true);
            var service = Service();
            await service.StartAsync("app-1", Vle, null, null);
            var payment = await _db.utblCscPayments.SingleAsync();

            var result = await service.HandleCallbackAsync(Answer(payment, status: "101"));

            Assert.Equal(CscPaymentStatus.Failed, result!.Status);
            Assert.Equal("Insufficient balance", result.StatusMessage);
            Assert.True((await service.GetFeeAsync("app-1", Vle)).Required);
            Assert.Equal(30, (await service.StartAsync("app-1", Vle, null, null)).Amount);
        }

        [Fact]
        public async Task Bridge_enquiry_settles_a_payment_whose_callback_never_came()
        {
            _subjects.Add("app-1", "TRADE", submittedBefore: false);
            await Service().StartAsync("app-1", Vle, null, null);
            var payment = await _db.utblCscPayments.AsNoTracking().SingleAsync();

            // CSC Bridge: reads our encrypted enquiry, answers in XML with its own encrypted, signed fields
            string? asked = null;
            var bridge = new FakeBridge(async request =>
            {
                var xml = System.Xml.Linq.XDocument.Parse(await request.Content!.ReadAsStringAsync());
                asked = Csc().Decrypt(xml.Descendants("request_data").Single().Value);
                var data = Answer(payment);
                return $"<xml><response_status>Success</response_status><response_data>{data}</response_data></xml>";
            });
            var service = new CscWalletService(_db, _subjects, bridge, Microsoft.Extensions.Options.Options.Create(Options()), NullLogger<CscWalletService>.Instance);

            var result = await service.RefreshAsync(payment.Id);

            Assert.Equal($"merchant_id=36238|merchant_txn={payment.MerchantTxn}|", asked);
            Assert.EndsWith("/transaction/enquiry/format/xml", bridge.LastUrl);
            Assert.Equal(CscPaymentStatus.Paid, result!.Status);
            Assert.Equal(CscLogSource.Enquiry, (await _db.utblCscPaymentLogs.SingleAsync()).Source);
        }

        [Fact]
        public void Uri_hash_matches_bridge_pg()
        {
            // 26-12-17 10:30:45 → 261217103045 × 883 + 117
            Assert.Equal((261217103045L * 883 + 117).ToString(), CscWalletService.UriHash(new DateTime(2026, 12, 17, 10, 30, 45)));
        }

        private sealed class FakeSubjects : ICscSubjectSource
        {
            private readonly Dictionary<string, CscSubject> _items = new();

            public void Add(string id, string serviceCode, bool submittedBefore) =>
                _items[id] = new CscSubject { SubjectId = id, SubjectNumber = "NO-" + id, ServiceCode = serviceCode, SubmittedBefore = submittedBefore };

            public Task<CscSubject?> FindAsync(string subjectId, CancellationToken cancellationToken = default) =>
                Task.FromResult(_items.GetValueOrDefault(subjectId));
        }

        private sealed class FakeBridge : HttpMessageHandler, IHttpClientFactory
        {
            private readonly Func<HttpRequestMessage, Task<string>> _answer;

            public FakeBridge(Func<HttpRequestMessage, Task<string>> answer) => _answer = answer;

            public string? LastUrl { get; private set; }

            public HttpClient CreateClient(string name) => new(this, disposeHandler: false);

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                LastUrl = request.RequestUri!.ToString();
                return new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new StringContent(await _answer(request)) };
            }
        }

        private sealed class NoHttp : IHttpClientFactory
        {
            public HttpClient CreateClient(string name) => throw new InvalidOperationException("No HTTP in these tests.");
        }
    }
}
