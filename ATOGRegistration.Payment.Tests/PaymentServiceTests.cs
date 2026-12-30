using ATOGRegistration.Payment.Interfaces;
using ATOGRegistration.Payment.Models.Dtos;
using ATOGRegistration.Payment.Models.Enums;
using ATOGRegistration.Payment.Services;
using Microsoft.Extensions.DependencyInjection;

namespace ATOGRegistration.Payment.Tests
{
    public class PaymentServiceTests : IDisposable
    {
        private const string ReturnUrl = "https://sdmis.test/Payments/Return/{id}";

        private readonly PaymentTestHost _host = new();

        public void Dispose() => _host.Dispose();

        private Task<PaymentResult<CheckoutDto>> InitiateAsync(string subjectId = "a1", string user = "u1") =>
            _host.WithAsync(sp => sp.GetRequiredService<IPaymentService>().InitiateAsync(
                new InitiatePaymentRequest { SubjectId = subjectId, ReturnUrl = ReturnUrl }, user));

        private Task<PaymentResult<TransactionDto>> ReturnAsync(Guid id, params (string Key, string Value)[] fields) =>
            _host.WithAsync(sp => sp.GetRequiredService<IPaymentService>().HandleReturnAsync(id,
                new GatewayMessage { Fields = fields.ToDictionary(f => f.Key, f => f.Value, StringComparer.OrdinalIgnoreCase) }));

        [Fact]
        public async Task Quote_adds_up_the_fee_and_says_whether_it_can_be_paid()
        {
            await _host.SetUpServiceAsync(
                new SaveFeeRuleRequest { ServiceCode = "SERVICE_A", Label = "Application fee", Amount = 100 },
                new SaveFeeRuleRequest { ServiceCode = "SERVICE_A", Label = "Area charge", Kind = FeeRuleKind.PerUnit, Amount = 2.5m, FieldPath = "data.area", SortOrder = 1 });
            _host.Subjects.Add("a1", dataJson: """{ "area": "1,200" }""");

            var quote = (await _host.WithAsync(sp => sp.GetRequiredService<IPaymentService>().GetQuoteAsync("a1", "payment", "u1"))).Data!;

            Assert.True(quote.CanPay, quote.Reason);
            Assert.Equal(3100m, quote.Total);
            Assert.Equal("1,200 × ₹2.50", quote.Lines[1].Detail);

            _host.Subjects.Refusal = "Nothing is due at this stage.";
            var refused = (await _host.WithAsync(sp => sp.GetRequiredService<IPaymentService>().GetQuoteAsync("a1", "payment", "u1"))).Data!;
            Assert.Equal((false, "Nothing is due at this stage."), (refused.CanPay, refused.Reason));
        }

        [Fact]
        public async Task Payable_purposes_are_those_of_the_service_itself()
        {
            // SERVICE_A has a merchant and a "payment" fee; SERVICE_B only a "payment" fee, no merchant
            await _host.SetUpServiceAsync(new SaveFeeRuleRequest { ServiceCode = "SERVICE_A", Label = "Application fee", Amount = 100 });
            await _host.WithAsync(sp => sp.GetRequiredService<IPaymentAdminService>().SaveFeeRuleAsync(null,
                new SaveFeeRuleRequest { ServiceCode = "SERVICE_B", Purpose = "licence-fee", Label = "Licence fee", Amount = 50 }, "admin"));

            var a = await _host.WithAsync(sp => sp.GetRequiredService<IPaymentService>().GetPayablePurposesAsync("SERVICE_A"));
            var b = await _host.WithAsync(sp => sp.GetRequiredService<IPaymentService>().GetPayablePurposesAsync("SERVICE_B"));
            var c = await _host.WithAsync(sp => sp.GetRequiredService<IPaymentService>().GetPayablePurposesAsync("SERVICE_C"));

            Assert.Equal(new[] { "payment" }, a);
            Assert.Empty(b);
            Assert.Empty(c);
        }

        [Fact]
        public async Task One_account_collects_for_the_application_types_ticked_on_it()
        {
            await _host.SetUpServiceAsync();
            var admin = (Func<IServiceProvider, IPaymentAdminService>)(sp => sp.GetRequiredService<IPaymentAdminService>());
            var payments = (Func<IServiceProvider, IPaymentService>)(sp => sp.GetRequiredService<IPaymentService>());
            await _host.WithAsync(sp => admin(sp).SaveFeeRuleAsync(null, new SaveFeeRuleRequest { ServiceCode = "SERVICE_B", Label = "Fee", Amount = 50 }, "admin"));

            // SERVICE_A's account (code SERVICE_A) now also collects for SERVICE_B
            var accountId = (await _host.WithAsync(sp => admin(sp).ListMerchantsAsync())).Single().Id;
            var saved = await _host.WithAsync(sp => admin(sp).SaveMerchantAsync(accountId, new SaveMerchantRequest
            {
                ServiceCode = "RENAMED", ServiceCodes = new List<string> { "service_a", "SERVICE_B" },
                DisplayName = "Department", Gateway = PayGateway.Easebuzz, MerchantKey = "KEY"
            }, "admin"));
            Assert.True(saved.Success, saved.Message);
            Assert.Equal("SERVICE_A", saved.Data!.ServiceCode); // fixed: it is in the webhook URL
            Assert.Equal(new[] { "SERVICE_A", "SERVICE_B" }, saved.Data.ServiceCodes);
            Assert.Equal(new[] { "payment" }, await _host.WithAsync(sp => payments(sp).GetPayablePurposesAsync("SERVICE_B")));

            // An application type pays into one account only
            var second = await _host.WithAsync(sp => admin(sp).SaveMerchantAsync(null, new SaveMerchantRequest
            {
                ServiceCode = "OTHER", ServiceCodes = new List<string> { "SERVICE_B" },
                DisplayName = "Other", Gateway = PayGateway.Razorpay, MerchantKey = "K2", Secret = "S2"
            }, "admin"));
            Assert.False(second.Success);
            Assert.Contains("SERVICE_B already pays into the account \"Department\"", second.Message);
        }

        [Fact]
        public async Task A_verified_success_completes_the_payment_and_tells_the_host_once()
        {
            await _host.SetUpServiceAsync();
            _host.Subjects.Add("a1");

            var checkout = (await InitiateAsync()).Data!;
            Assert.Equal(CheckoutModes.Redirect, checkout.Mode);
            Assert.Equal($"https://sdmis.test/Payments/Return/{checkout.TransactionId}", _host.Gateway.LastReturnUrl);
            Assert.Equal(PayStatus.Pending, (await _host.TransactionAsync(checkout.TransactionId)).Status);

            var paid = await ReturnAsync(checkout.TransactionId, ("ok", "1"), ("status", "success"));
            Assert.Equal(PayStatus.Success, paid.Data!.Status);

            // The browser posts again (refresh): nothing changes, the host is not told twice
            await ReturnAsync(checkout.TransactionId, ("ok", "1"), ("status", "failure"));
            var stored = await _host.TransactionAsync(checkout.TransactionId);
            Assert.Equal(PayStatus.Success, stored.Status);
            var call = Assert.Single(_host.Succeeded.Calls);
            Assert.Equal(("a1", "payment", 100m), (call.SubjectId, call.Purpose, call.Amount));
            Assert.NotNull(stored.NotifiedOn);

            // Paid: no new attempt
            var again = await InitiateAsync();
            Assert.False(again.Success);
            Assert.Contains("already been paid", again.Message);
        }

        [Fact]
        public async Task A_payment_started_from_an_auto_submit_stage_tells_the_host_to_submit()
        {
            await _host.SetUpServiceAsync(new SaveFeeRuleRequest { ServiceCode = "SERVICE_A", Purpose = "affidavit-fee", Label = "Affidavit fee", Amount = 50 });
            _host.Subjects.Add("a1");
            using (var scope = _host.Scope())
            {
                var admin = _host.Get<IPaymentAdminService>(scope);
                Assert.True((await admin.SaveCollectPointAsync(null, new SaveCollectPointRequest
                {
                    ServiceCode = "SERVICE_A", StageKey = "saleDeed", Purpose = "affidavit-fee", Mode = PayCollectMode.AutoSubmit
                }, "admin")).Success);

                // One fee per stage
                var duplicate = await admin.SaveCollectPointAsync(null, new SaveCollectPointRequest { ServiceCode = "SERVICE_A", StageKey = "saleDeed", Purpose = "payment" }, "admin");
                Assert.False(duplicate.Success);
            }

            var point = await _host.WithAsync(sp => sp.GetRequiredService<IPaymentService>().GetCollectPointAsync("SERVICE_A", "saleDeed"));
            Assert.True(point is { Payable: true, Mode: PayCollectMode.AutoSubmit });
            Assert.Null(await _host.WithAsync(sp => sp.GetRequiredService<IPaymentService>().GetCollectPointAsync("SERVICE_A", "submit")));

            var quote = (await _host.WithAsync(sp => sp.GetRequiredService<IPaymentService>().GetQuoteAsync("a1", "affidavit-fee", "u1", stageKey: "saleDeed"))).Data!;
            Assert.Equal(("saleDeed", true, 50m), (quote.StageKey, quote.AutoSubmit, quote.Total));

            var checkout = (await _host.WithAsync(sp => sp.GetRequiredService<IPaymentService>().InitiateAsync(
                new InitiatePaymentRequest { SubjectId = "a1", Purpose = "affidavit-fee", StageKey = "saleDeed", ReturnUrl = ReturnUrl }, "u1"))).Data!;
            await ReturnAsync(checkout.TransactionId, ("ok", "1"), ("status", "success"));

            var call = Assert.Single(_host.Succeeded.Calls);
            Assert.Equal(("saleDeed", true), (call.StageKey, call.AutoSubmit));
        }

        [Fact]
        public async Task A_stage_that_collects_another_fee_does_not_submit()
        {
            await _host.SetUpServiceAsync();
            _host.Subjects.Add("a1");
            using (var scope = _host.Scope())
            {
                Assert.True((await _host.Get<IPaymentAdminService>(scope).SaveCollectPointAsync(null, new SaveCollectPointRequest
                {
                    ServiceCode = "SERVICE_A", StageKey = "submit", Purpose = "sv-fee", Mode = PayCollectMode.AutoSubmit
                }, "admin")).Success);
            }

            // Paying "payment" while naming the stage of "sv-fee": recorded without a stage
            var checkout = (await _host.WithAsync(sp => sp.GetRequiredService<IPaymentService>().InitiateAsync(
                new InitiatePaymentRequest { SubjectId = "a1", StageKey = "submit", ReturnUrl = ReturnUrl }, "u1"))).Data!;
            var stored = await _host.TransactionAsync(checkout.TransactionId);
            Assert.Equal(((string?)null, false), (stored.StageKey, stored.AutoSubmit));

            // No fee lines for sv-fee: the stage collects nothing
            var point = await _host.WithAsync(sp => sp.GetRequiredService<IPaymentService>().GetCollectPointAsync("SERVICE_A", "submit"));
            Assert.False(point!.Payable);
        }

        [Fact]
        public async Task An_unverified_return_is_checked_with_the_gateway()
        {
            await _host.SetUpServiceAsync();
            _host.Subjects.Add("a1");
            var checkout = (await InitiateAsync()).Data!;

            _host.Gateway.StatusAnswer = new GatewayOutcome { Verified = true, Status = PayStatus.Failed, Message = "Declined by bank" };
            var result = await ReturnAsync(checkout.TransactionId, ("status", "success")); // forged: no valid hash

            Assert.Equal(1, _host.Gateway.StatusQueries);
            Assert.Equal((PayStatus.Failed, "Declined by bank"), (result.Data!.Status, result.Data.StatusMessage));
            Assert.Empty(_host.Succeeded.Calls);
        }

        [Fact]
        public async Task A_success_for_another_amount_is_held_for_checking()
        {
            await _host.SetUpServiceAsync();
            _host.Subjects.Add("a1");
            var checkout = (await InitiateAsync()).Data!;

            var result = await ReturnAsync(checkout.TransactionId, ("ok", "1"), ("status", "success"), ("amount", "1.00"));

            Assert.Equal(PayStatus.Pending, result.Data!.Status);
            Assert.Contains("Amount mismatch", result.Data.StatusMessage);
            Assert.Empty(_host.Succeeded.Calls);
        }

        [Fact]
        public async Task A_host_that_fails_is_told_again_by_the_background_check()
        {
            await _host.SetUpServiceAsync();
            _host.Subjects.Add("a1");
            var checkout = (await InitiateAsync()).Data!;
            _host.Succeeded.FailTimes = 1;

            await ReturnAsync(checkout.TransactionId, ("ok", "1"), ("status", "success"));
            var failed = await _host.TransactionAsync(checkout.TransactionId);
            Assert.Equal((PayStatus.Success, "The workflow is busy."), (failed.Status, failed.NotifyError));

            using (var scope = _host.Scope())
                await ActivatorUtilities.CreateInstance<PaymentReconciliationWorker>(scope.ServiceProvider).RunOnceAsync(CancellationToken.None);

            Assert.Single(_host.Succeeded.Calls);
            Assert.NotNull((await _host.TransactionAsync(checkout.TransactionId)).NotifiedOn);
        }

        [Fact]
        public async Task Starting_again_first_checks_the_earlier_attempt()
        {
            await _host.SetUpServiceAsync();
            _host.Subjects.Add("a1");
            var first = (await InitiateAsync()).Data!;

            // The payer paid in another tab; the bank confirmed only to the gateway
            _host.Gateway.StatusAnswer = new GatewayOutcome { Verified = true, Status = PayStatus.Success };
            var second = await InitiateAsync();

            Assert.False(second.Success);
            Assert.Equal(PayStatus.Success, (await _host.TransactionAsync(first.TransactionId)).Status);
            Assert.Single(_host.Succeeded.Calls);
        }

        [Fact]
        public async Task Webhooks_must_be_signed()
        {
            await _host.SetUpServiceAsync();
            _host.Subjects.Add("a1");
            var checkout = (await InitiateAsync()).Data!;
            var message = new GatewayMessage { Fields = { ["txnid"] = checkout.OrderId, ["amount"] = "100" } };

            var forged = await _host.WithAsync(sp => sp.GetRequiredService<IPaymentService>().HandleWebhookAsync(PayGateway.Easebuzz, "SERVICE_A", message));
            Assert.Equal(PaymentErrorCode.Forbidden, forged.ErrorCode);

            message.Headers["sig"] = "good";
            var signed = await _host.WithAsync(sp => sp.GetRequiredService<IPaymentService>().HandleWebhookAsync(PayGateway.Easebuzz, "SERVICE_A", message));
            Assert.True(signed.Success, signed.Message);
            Assert.Equal(PayStatus.Success, (await _host.TransactionAsync(checkout.TransactionId)).Status);
        }

        [Fact]
        public async Task Return_addresses_are_limited_to_the_allowed_origins()
        {
            using var host = new PaymentTestHost(o => o.AllowedReturnOrigins.Add("https://sdmis.sikkim.gov.in"));
            await host.SetUpServiceAsync();
            host.Subjects.Add("a1");

            var result = await host.WithAsync(sp => sp.GetRequiredService<IPaymentService>().InitiateAsync(
                new InitiatePaymentRequest { SubjectId = "a1", ReturnUrl = ReturnUrl }, "u1"));

            Assert.Equal(PaymentErrorCode.Validation, result.ErrorCode);
        }

        [Fact]
        public async Task Others_cannot_see_a_payers_transaction()
        {
            await _host.SetUpServiceAsync();
            _host.Subjects.Add("a1");
            var checkout = (await InitiateAsync(user: "u1")).Data!;

            var other = await _host.WithAsync(sp => sp.GetRequiredService<IPaymentService>().GetTransactionAsync(checkout.TransactionId, "u2", isAdmin: false));
            var admin = await _host.WithAsync(sp => sp.GetRequiredService<IPaymentService>().GetTransactionAsync(checkout.TransactionId, "u2", isAdmin: true));

            Assert.Equal(PaymentErrorCode.Forbidden, other.ErrorCode);
            Assert.True(admin.Success);
        }

        [Fact]
        public async Task A_page_can_name_its_own_service_and_return_page()
        {
            await _host.SetUpServiceAsync();
            _host.Subjects.Add("a1");
            using (var scope = _host.Scope())
            {
                var admin = _host.Get<IPaymentAdminService>(scope);
                Assert.True((await admin.SaveMerchantAsync(null, new SaveMerchantRequest
                {
                    ServiceCode = "RENEWAL", DisplayName = "Renewals", Gateway = PayGateway.Easebuzz, MerchantKey = "KEY", Secret = "SALT"
                }, "admin")).Success);
                Assert.True((await admin.SaveFeeRuleAsync(null, new SaveFeeRuleRequest { ServiceCode = "RENEWAL", Purpose = "renewal", Label = "Renewal fee", Amount = 40 }, "admin")).Success);
            }

            var quote = (await _host.WithAsync(sp => sp.GetRequiredService<IPaymentService>().GetQuoteAsync("a1", "renewal", "u1", "RENEWAL"))).Data!;
            Assert.Equal(("RENEWAL", 40m, true), (quote.ServiceCode, quote.Total, quote.CanPay));

            var checkout = (await _host.WithAsync(sp => sp.GetRequiredService<IPaymentService>().InitiateAsync(new InitiatePaymentRequest
            {
                SubjectId = "a1", Purpose = "renewal", ServiceCode = "RENEWAL", ContinueUrl = "/Licences/View/7", ReturnUrl = ReturnUrl
            }, "u1"))).Data!;

            var stored = await _host.TransactionAsync(checkout.TransactionId);
            Assert.Equal(("RENEWAL", "renewal", "/Licences/View/7"), (stored.ServiceCode, stored.Purpose, stored.ContinueUrl));
        }

        [Fact]
        public void Order_ids_fit_every_gateway()
        {
            var ids = Enumerable.Range(0, 200).Select(_ => PaymentService.NewOrderId()).ToList();
            Assert.Equal(ids.Count, ids.Distinct().Count());
            Assert.All(ids, id => Assert.Matches("^P[0-9]{12}[A-Z2-9]{7}$", id));
        }
    }
}
