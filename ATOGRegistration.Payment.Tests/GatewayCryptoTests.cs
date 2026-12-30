using ATOGRegistration.Payment.Interfaces;
using ATOGRegistration.Payment.Models.Dtos;
using ATOGRegistration.Payment.Models.Entities;
using ATOGRegistration.Payment.Models.Enums;
using ATOGRegistration.Payment.Services;
using ATOGRegistration.Payment.Services.Gateways;
using System.Security.Cryptography;
using System.Text;

namespace ATOGRegistration.Payment.Tests
{
    public class GatewayCryptoTests
    {
        private static string Sha512(string value) => Convert.ToHexString(SHA512.HashData(Encoding.UTF8.GetBytes(value))).ToLowerInvariant();

        private static GatewayAccount Account(PayGateway gateway, string secret, string? webhookSecret = null, string? encryptionKey = null) => new()
        {
            Merchant = new utblPayMerchant { Gateway = gateway, MerchantKey = "MKEY", ClientId = "client1", ServiceCode = "S" },
            Secret = secret,
            WebhookSecret = webhookSecret,
            EncryptionKey = encryptionKey
        };

        // ------------------------------------------------------------------ Easebuzz

        [Fact]
        public void Easebuzz_request_hash_follows_the_kit_sequence_with_empty_udfs()
        {
            var fields = new Dictionary<string, string>
            {
                ["key"] = "MKEY", ["txnid"] = "P1", ["amount"] = "100.00", ["productinfo"] = "Fee",
                ["firstname"] = "Asha", ["email"] = "a@x.in", ["udf1"] = "APP-1", ["udf2"] = "payment"
            };

            Assert.Equal(Sha512("MKEY|P1|100.00|Fee|Asha|a@x.in|APP-1|payment|||||||||SALT"), EasebuzzGateway.RequestHash(fields, "SALT"));
        }

        [Fact]
        public async Task Easebuzz_response_is_verified_with_the_reverse_hash()
        {
            var fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["key"] = "MKEY", ["txnid"] = "P1", ["amount"] = "100.00", ["productinfo"] = "Fee", ["firstname"] = "Asha",
                ["email"] = "a@x.in", ["udf1"] = "APP-1", ["udf2"] = "payment", ["status"] = "success", ["easepayid"] = "E123"
            };
            fields["hash"] = Sha512("SALT|success|||||||||payment|APP-1|a@x.in|Asha|Fee|100.00|P1|MKEY");
            var gateway = new EasebuzzGateway(null!, new GatewayUrls());
            var transaction = new utblPayTransaction { OrderId = "P1", Amount = 100 };

            var good = await gateway.ReadReturnAsync(Account(PayGateway.Easebuzz, "SALT"), transaction, new GatewayMessage { Fields = fields }, default);
            Assert.True(good.Verified);
            Assert.Equal((PayStatus.Success, "P1", 100m, "E123"), (good.Status, good.OrderId, good.Amount, good.GatewayPaymentId));

            fields["amount"] = "1.00";
            var tampered = await gateway.ReadReturnAsync(Account(PayGateway.Easebuzz, "SALT"), transaction, new GatewayMessage { Fields = fields }, default);
            Assert.False(tampered.Verified);
        }

        // ------------------------------------------------------------------ Razorpay

        [Fact]
        public async Task Razorpay_webhooks_are_verified_with_the_webhook_secret()
        {
            const string body = """{"event":"payment.captured","payload":{"payment":{"entity":{"id":"pay_1","order_id":"order_1","amount":12500,"status":"captured","method":"upi","notes":{"order":"P1"}}}}}""";
            var signature = Convert.ToHexString(HMACSHA256.HashData(Encoding.UTF8.GetBytes("whsec"), Encoding.UTF8.GetBytes(body))).ToLowerInvariant();
            var gateway = new RazorpayGateway(null!, new GatewayUrls());
            var message = new GatewayMessage { Body = body, Headers = { ["X-Razorpay-Signature"] = signature } };

            var good = await gateway.ReadWebhookAsync(Account(PayGateway.Razorpay, "secret", "whsec"), message, default);
            Assert.True(good.Verified);
            Assert.Equal((PayStatus.Success, "P1", "order_1", 125m), (good.Status, good.OrderId, good.GatewayOrderId, good.Amount));

            var wrongSecret = await gateway.ReadWebhookAsync(Account(PayGateway.Razorpay, "secret", "other"), message, default);
            Assert.False(wrongSecret.Verified);
        }

        [Fact]
        public async Task Razorpay_return_with_a_bad_signature_is_not_trusted()
        {
            var gateway = new RazorpayGateway(null!, new GatewayUrls());
            var transaction = new utblPayTransaction { OrderId = "P1", GatewayOrderId = "order_1" };
            var message = new GatewayMessage
            {
                Fields = { ["razorpay_payment_id"] = "pay_1", ["razorpay_order_id"] = "order_1", ["razorpay_signature"] = "deadbeef" }
            };

            var outcome = await gateway.ReadReturnAsync(Account(PayGateway.Razorpay, "secret"), transaction, message, default);

            Assert.False(outcome.Verified);
            Assert.Null(outcome.Status);
        }

        // ------------------------------------------------------------------ BillDesk

        [Fact]
        public void BillDesk_signed_messages_round_trip_and_detect_tampering()
        {
            var token = BillDeskJose.Protect("""{"orderid":"P1"}""", "client1", "signing-key", "kid1", null, null);

            Assert.Equal("""{"orderid":"P1"}""", BillDeskJose.Unprotect(token, "signing-key", null));
            Assert.Null(BillDeskJose.Unprotect(token, "wrong-key", null));

            var parts = token.Split('.');
            var forged = parts[0] + "." + Convert.ToBase64String(Encoding.UTF8.GetBytes("""{"orderid":"P2"}""")).TrimEnd('=') + "." + parts[2];
            Assert.Null(BillDeskJose.Unprotect(forged, "signing-key", null));
        }

        [Fact]
        public void BillDesk_encrypted_messages_round_trip()
        {
            const string key = "0123456789abcdef";
            var token = BillDeskJose.Protect("""{"auth_status":"0300"}""", "client1", "signing-key", null, key, "ekid");

            // The signed payload is the JWE (5 parts), not the JSON
            Assert.Equal(5, BillDeskJose.Verify(token, "signing-key")!.Split('.').Length);
            Assert.Equal("""{"auth_status":"0300"}""", BillDeskJose.Unprotect(token, "signing-key", key));
            Assert.ThrowsAny<CryptographicException>(() => BillDeskJose.Unprotect(token, "signing-key", "fedcba9876543210"));
        }

        [Fact]
        public async Task BillDesk_return_reads_the_signed_transaction_response()
        {
            var response = BillDeskJose.Sign("""{"orderid":"P1","auth_status":"0300","amount":"300.00","transactionid":"U123","bank_ref_no":"B9"}""", "client1", "signing-key", null);
            var gateway = new BillDeskGateway(null!, new GatewayUrls());
            var transaction = new utblPayTransaction { OrderId = "P1", Amount = 300 };

            var outcome = await gateway.ReadReturnAsync(Account(PayGateway.BillDesk, "signing-key"), transaction,
                new GatewayMessage { Fields = { ["transaction_response"] = response, ["orderid"] = "P1" } }, default);

            Assert.True(outcome.Verified);
            Assert.Equal((PayStatus.Success, "P1", 300m, "U123", "B9"), (outcome.Status, outcome.OrderId, outcome.Amount, outcome.GatewayPaymentId, outcome.BankReference));

            var closed = await gateway.ReadReturnAsync(Account(PayGateway.BillDesk, "signing-key"), transaction,
                new GatewayMessage { Fields = { ["terminal_state"] = "111" } }, default);
            Assert.False(closed.Verified);
        }

        // ------------------------------------------------------------------ fees

        [Fact]
        public void District_lines_replace_the_general_lines_and_bounds_apply()
        {
            var rules = new List<FeeRuleDto>
            {
                new() { Id = 1, Purpose = "payment", Label = "General fee", Kind = FeeRuleKind.Fixed, Amount = 100, IsActive = true },
                new() { Id = 2, Purpose = "payment", DistrictID = 20, Label = "District fee", Kind = FeeRuleKind.Fixed, Amount = 50, IsActive = true },
                new() { Id = 3, Purpose = "payment", DistrictID = 20, Label = "Area", Kind = FeeRuleKind.PerUnit, Amount = 10, FieldPath = "data.plot.area", MaxAmount = 500, IsActive = true },
                new() { Id = 4, Purpose = "licence", Label = "Licence fee", Kind = FeeRuleKind.FromField, FieldPath = "fee", MinAmount = 250, IsActive = true }
            };

            var general = FeeCalculator.Calculate(FeeCalculator.LinesFor(rules, "payment", 10), (string?)null);
            Assert.Equal(new[] { 100m }, general.Lines.Select(l => l.Amount));

            var district = FeeCalculator.Calculate(FeeCalculator.LinesFor(rules, "payment", 20), """{ "plot": { "area": 75 } }""");
            Assert.Equal(new[] { 50m, 500m }, district.Lines.Select(l => l.Amount));

            var licence = FeeCalculator.Calculate(FeeCalculator.LinesFor(rules, "licence", 20), """{ "fee": "120.555" }""");
            Assert.Equal(new[] { 250m }, licence.Lines.Select(l => l.Amount));

            var missing = FeeCalculator.Calculate(FeeCalculator.LinesFor(rules, "payment", 20), "{}");
            Assert.Contains("data.plot.area", missing.Error);
        }
    }
}
