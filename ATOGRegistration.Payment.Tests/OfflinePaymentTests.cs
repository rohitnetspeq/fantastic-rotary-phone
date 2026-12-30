using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ATOGRegistration.Payment.Data;
using ATOGRegistration.Payment.Interfaces;
using ATOGRegistration.Payment.Models.Dtos;
using ATOGRegistration.Payment.Models.Enums;

namespace ATOGRegistration.Payment.Tests
{
    /// <summary>
    /// Fees paid offline: the payer generates a challan, pays it at the bank and uploads the bank receipt (BR); an
    /// officer accepts it, or rejects it (the payer is told why and uploads a valid one).
    /// </summary>
    public class OfflinePaymentTests : IDisposable
    {
        private readonly PaymentTestHost _host = new();

        public void Dispose() => _host.Dispose();

        private async Task SetUpAsync(bool allowOffline = true, string stageKey = "submit", bool allowOnline = true)
        {
            await _host.SetUpServiceAsync();
            _host.Subjects.Add("a1");
            using var scope = _host.Scope();
            Assert.True((await _host.Get<IPaymentAdminService>(scope).SaveCollectPointAsync(null, new SaveCollectPointRequest
            {
                ServiceCode = "SERVICE_A", StageKey = stageKey, Purpose = "payment", AllowOffline = allowOffline, AllowOnline = allowOnline,
                ChallanDetails = "State Bank of India, Gangtok\nA/c 1234567890, IFSC SBIN0000001\nHead of account 0070-00-800", ChallanValidDays = 10
            }, "admin")).Success);
        }

        private Task<PaymentResult<ChallanDto>> ChallanAsync(string? stageKey = "submit") =>
            _host.WithAsync(sp => sp.GetRequiredService<IPaymentService>().GenerateChallanAsync(new GenerateChallanRequest
            {
                SubjectId = "a1", Purpose = "payment", StageKey = stageKey
            }, "u1"));

        /// <summary>Uploads a receipt against the payer's challan (generated, or the one still open).</summary>
        private async Task<PaymentResult<TransactionDto>> UploadAsync(string number = "BR-1001", decimal? amount = null, DateTime? paidOn = null, string? stageKey = "submit")
        {
            var challan = await ChallanAsync(stageKey);
            return await _host.WithAsync(sp => sp.GetRequiredService<IPaymentService>().SubmitOfflineAsync(new SubmitOfflinePaymentRequest
            {
                SubjectId = "a1", StageKey = stageKey, ChallanId = challan.Data?.Id, ReceiptNumber = number, PaidOn = paidOn ?? DateTime.Today,
                Bank = "SBI Gangtok", Amount = amount, ReceiptPath = "/uploads/documents/receipt.pdf", ReceiptName = "receipt.pdf"
            }, "u1"));
        }

        private Task<PaymentResult<TransactionDto>> VerifyAsync(Guid id, bool approve, string? remarks = null) =>
            _host.WithAsync(sp => sp.GetRequiredService<IPaymentService>().VerifyOfflineAsync(
                new VerifyOfflinePaymentRequest { TransactionId = id, Approve = approve, Remarks = remarks }, "officer1"));

        private Task<FeeQuoteDto> QuoteAsync() =>
            _host.WithAsync(async sp => (await sp.GetRequiredService<IPaymentService>().GetQuoteAsync("a1", "payment", "u1", stageKey: "submit")).Data!);

        [Fact]
        public async Task An_accepted_receipt_pays_the_fee_and_tells_the_host()
        {
            await SetUpAsync();
            Assert.True((await QuoteAsync()) is { OfflineAllowed: true, CanPayOffline: true, CanPay: true });

            var uploaded = await UploadAsync();
            Assert.True(uploaded.Success, uploaded.Message);
            Assert.Equal((PayStatus.AwaitingVerification, true, "BR-1001", 100m), (uploaded.Data!.Status, uploaded.Data.IsOffline, uploaded.Data.BankReference, uploaded.Data.Amount));

            // Awaiting verification: not paid; no second receipt and no online payment meanwhile
            var waiting = await QuoteAsync();
            Assert.Null(waiting.Paid);
            Assert.NotNull(waiting.AwaitingVerification);
            Assert.False(waiting.CanPayOffline);
            Assert.False(waiting.CanPay);
            Assert.False((await UploadAsync("BR-1002")).Success);
            Assert.Empty(_host.Succeeded.Calls);

            var accepted = await VerifyAsync(uploaded.Data.Id, approve: true);
            Assert.True(accepted.Success, accepted.Message);
            Assert.Equal((PayStatus.Success, "officer1"), (accepted.Data!.Status, accepted.Data.VerifiedById));
            Assert.NotNull((await QuoteAsync()).Paid);
            var call = Assert.Single(_host.Succeeded.Calls);
            Assert.Equal(("a1", 100m), (call.SubjectId, call.Amount));

            // Verified once only
            Assert.False((await VerifyAsync(uploaded.Data.Id, approve: false, "Duplicate")).Success);
        }

        [Fact]
        public async Task A_rejected_receipt_says_why_and_another_can_be_uploaded()
        {
            await SetUpAsync();
            var first = (await UploadAsync()).Data!;

            Assert.False((await VerifyAsync(first.Id, approve: false)).Success); // remarks required
            var rejected = await VerifyAsync(first.Id, approve: false, "The receipt is not readable.");
            Assert.Equal(PayStatus.Rejected, rejected.Data!.Status);

            // The payer is told why, with the challan and receipt numbers
            var told = Assert.Single(_host.Rejected.Calls);
            Assert.Equal(("a1", "u1", "BR-1001", "The receipt is not readable."), (told.SubjectId, told.PayerUserId, told.ReceiptNumber, told.Remarks));
            Assert.NotNull(told.ChallanNumber);

            var quote = await QuoteAsync();
            Assert.Equal(first.ChallanId, quote.Challan!.Id); // the same challan: re-upload its receipt
            Assert.Equal("The receipt is not readable.", quote.LastRejected!.StatusMessage);
            Assert.True(quote.CanPayOffline);
            Assert.Empty(_host.Succeeded.Calls);

            var second = await UploadAsync("BR-2002");
            Assert.True(second.Success, second.Message);
            Assert.Equal(first.ChallanId, second.Data!.ChallanId);
            Assert.Null((await QuoteAsync()).LastRejected);
        }

        [Fact]
        public async Task A_challan_fixes_the_amount_and_is_reused_while_it_can_be_paid()
        {
            await SetUpAsync();
            var challan = (await ChallanAsync()).Data!;
            Assert.StartsWith("CH", challan.ChallanNumber);
            Assert.Equal((100m, DateTime.Today.AddDays(10), "Application fee"), (challan.Amount, challan.ValidUntil, Assert.Single(challan.Lines).Label));
            Assert.Contains("IFSC SBIN0000001", challan.Details);
            Assert.Equal(challan.Id, (await ChallanAsync()).Data!.Id);
            Assert.Equal(challan.Id, (await QuoteAsync()).Challan!.Id);

            // Only its payer (or an admin) sees it
            Assert.False((await _host.WithAsync(sp => sp.GetRequiredService<IPaymentService>().GetChallanAsync(challan.Id, "someone", false))).Success);
            Assert.True((await _host.WithAsync(sp => sp.GetRequiredService<IPaymentService>().GetChallanAsync(challan.Id, "someone", true))).Success);

            // A receipt dated outside the challan's days is refused
            var late = await UploadAsync(paidOn: DateTime.Today.AddDays(11));
            Assert.False(late.Success);
            Assert.Contains(challan.ChallanNumber, late.Message);

            // The fee changed: that challan no longer pays it, a new one is made
            using (var scope = _host.Scope())
            {
                var db = _host.Get<PaymentDbContext>(scope);
                (await db.utblPayFeeRules.SingleAsync()).Amount = 150;
                await db.SaveChangesAsync();
            }
            var fresh = (await ChallanAsync()).Data!;
            Assert.NotEqual(challan.Id, fresh.Id);
            Assert.Equal(150m, fresh.Amount);

            // The old challan is cancelled: not to be paid, and no receipt goes against it
            var old = (await _host.WithAsync(sp => sp.GetRequiredService<IPaymentService>().GetChallanAsync(challan.Id, "u1", false))).Data!;
            Assert.True(old.IsCancelled);
            Assert.Equal("Replaced by a newer challan", old.CancelReason);
            var againstOld = await _host.WithAsync(sp => sp.GetRequiredService<IPaymentService>().SubmitOfflineAsync(new SubmitOfflinePaymentRequest
            {
                SubjectId = "a1", StageKey = "submit", ChallanId = challan.Id, ReceiptNumber = "BR-9", PaidOn = DateTime.Today,
                ReceiptPath = "/uploads/documents/receipt.pdf"
            }, "u1"));
            Assert.False(againstOld.Success);
            Assert.Contains("cancelled", againstOld.Message);
        }

        [Fact]
        public async Task Paying_online_cancels_the_open_challan()
        {
            await SetUpAsync();
            var challan = (await ChallanAsync()).Data!;

            var checkout = (await _host.WithAsync(sp => sp.GetRequiredService<IPaymentService>().InitiateAsync(
                new InitiatePaymentRequest { SubjectId = "a1", StageKey = "submit", ReturnUrl = "https://app.test/payments/return/{id}" }, "u1"))).Data!;
            var paid = await _host.WithAsync(sp => sp.GetRequiredService<IPaymentService>().HandleReturnAsync(checkout.TransactionId,
                new GatewayMessage { Fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["ok"] = "1", ["status"] = "success" } }));
            Assert.Equal(PayStatus.Success, paid.Data!.Status);

            var after = (await _host.WithAsync(sp => sp.GetRequiredService<IPaymentService>().GetChallanAsync(challan.Id, "u1", false))).Data!;
            Assert.Equal((true, "The fee was paid online"), (after.IsCancelled, after.CancelReason));
            Assert.Null((await QuoteAsync()).Challan);
        }

        [Fact]
        public async Task A_challan_under_verification_is_not_cancelled_by_a_new_one()
        {
            await SetUpAsync();
            var uploaded = (await UploadAsync()).Data!;
            using (var scope = _host.Scope())
            {
                var db = _host.Get<PaymentDbContext>(scope);
                (await db.utblPayFeeRules.SingleAsync()).Amount = 150;
                await db.SaveChangesAsync();
            }

            // Awaiting verification, no new challan can be generated; the uploaded one stays as it is
            Assert.False((await ChallanAsync()).Success);
            var challan = (await _host.WithAsync(sp => sp.GetRequiredService<IPaymentService>().GetChallanAsync(uploaded.ChallanId!.Value, "u1", false))).Data!;
            Assert.False(challan.IsCancelled);

            // The receipt is listed for the desk until it is verified
            var awaiting = await _host.WithAsync(sp => sp.GetRequiredService<IPaymentService>().GetAwaitingVerificationAsync());
            Assert.Equal(uploaded.Id, Assert.Single(awaiting).Id);
            Assert.True((await VerifyAsync(uploaded.Id, approve: true)).Success);
            Assert.Empty(await _host.WithAsync(sp => sp.GetRequiredService<IPaymentService>().GetAwaitingVerificationAsync()));
        }

        [Theory]
        [InlineData("2026-11-26", 15, null, "2026-12-11")]
        [InlineData("2026-03-20", 15, "03-31", "2026-03-31")] // never past 31 March
        [InlineData("2026-03-31", 15, "03-31", "2026-03-31")] // generated on the last day: that day only
        [InlineData("2026-04-01", 15, "03-31", "2026-04-16")] // next year's 31 March is far off
        [InlineData("2027-02-20", 15, "02-29", "2027-02-28")] // 29 February in a common year
        public void A_challan_is_valid_for_its_days_but_never_past_the_yearly_last_day(string today, int days, string? endsOn, string expected) =>
            Assert.Equal(DateTime.Parse(expected), ATOGRegistration.Payment.Services.PaymentService.ChallanValidUntil(DateTime.Parse(today), days, endsOn));

        [Fact]
        public async Task The_yearly_last_day_is_checked_and_stored_as_month_day()
        {
            await _host.SetUpServiceAsync();
            using var scope = _host.Scope();
            var admin = _host.Get<IPaymentAdminService>(scope);
            Assert.False((await admin.SaveCollectPointAsync(null, new SaveCollectPointRequest { ServiceCode = "SERVICE_A", StageKey = "submit", AllowOffline = true, ChallanEndsOn = "31-03" }, "admin")).Success);
            var saved = await admin.SaveCollectPointAsync(null, new SaveCollectPointRequest { ServiceCode = "SERVICE_A", StageKey = "submit", AllowOffline = true, ChallanEndsOn = "3-31" }, "admin");
            Assert.True(saved.Success, saved.Message);
            Assert.Equal("03-31", saved.Data!.ChallanEndsOn);
        }

        [Fact]
        public async Task A_receipt_needs_a_challan()
        {
            await SetUpAsync();
            var upload = await _host.WithAsync(sp => sp.GetRequiredService<IPaymentService>().SubmitOfflineAsync(new SubmitOfflinePaymentRequest
            {
                SubjectId = "a1", StageKey = "submit", ReceiptNumber = "BR-1", PaidOn = DateTime.Today, ReceiptPath = "/uploads/r.pdf"
            }, "u1"));
            Assert.False(upload.Success);
            Assert.Contains("Generate the challan", upload.Message);
        }

        [Fact]
        public async Task A_page_that_names_no_stage_uses_the_stage_collecting_the_fee_offline()
        {
            await SetUpAsync(stageKey: "renewal");
            var quote = await _host.WithAsync(async sp => (await sp.GetRequiredService<IPaymentService>().GetQuoteAsync("a1", "payment", "u1")).Data!);
            Assert.True(quote is { OfflineAllowed: true, CanPayOffline: true });
            var uploaded = await UploadAsync(stageKey: null);
            Assert.True(uploaded.Success, uploaded.Message);
            Assert.Equal("renewal", uploaded.Data!.StageKey);
        }

        [Fact]
        public async Task With_several_stages_collecting_the_fee_the_step_the_workflow_is_at_decides()
        {
            // The same fee collected at submission and again at a later Wait for Event step, both taking challans
            await SetUpAsync(stageKey: "submit");
            using (var scope = _host.Scope())
            {
                Assert.True((await _host.Get<IPaymentAdminService>(scope).SaveCollectPointAsync(null, new SaveCollectPointRequest
                {
                    ServiceCode = "SERVICE_A", StageKey = "renewal_payment", Purpose = "payment", AllowOffline = true, AllowOnline = true,
                    ChallanDetails = "Treasury, Gangtok", ChallanValidDays = 15
                }, "admin")).Success);
            }
            Task<FeeQuoteDto> PageQuote() =>
                _host.WithAsync(async sp => (await sp.GetRequiredService<IPaymentService>().GetQuoteAsync("a1", "payment", "u1")).Data!);

            // Not knowing where the workflow is, two stages are equally likely: no challan is offered
            Assert.False((await PageQuote()).OfflineAllowed);

            // At the renewal payment step: that stage's settings apply
            _host.Subjects.Subjects["a1"].OpenStageKeys = new List<string> { "renewal_payment" };
            Assert.True((await PageQuote()) is { OfflineAllowed: true, CanPayOffline: true });
            var challan = await ChallanAsync(stageKey: null);
            Assert.True(challan.Success, challan.Message);
            Assert.Equal(DateTime.Today.AddDays(15), challan.Data!.ValidUntil.Date);
            var uploaded = await UploadAsync(stageKey: null);
            Assert.True(uploaded.Success, uploaded.Message);
            Assert.Equal("renewal_payment", uploaded.Data!.StageKey);
        }

        [Fact]
        public async Task A_receipt_must_be_for_the_full_fee_and_the_stage_must_accept_it()
        {
            await SetUpAsync();
            var partial = await UploadAsync(amount: 60m);
            Assert.False(partial.Success);
            Assert.Contains("full amount", partial.Message);

            using (var scope = _host.Scope())
            {
                var db = _host.Get<PaymentDbContext>(scope);
                (await db.utblPayCollectPoints.SingleAsync()).AllowOffline = false;
                await db.SaveChangesAsync();
            }
            Assert.False((await QuoteAsync()).OfflineAllowed);
            Assert.Contains("only be paid online", (await UploadAsync()).Message);
        }

        [Fact]
        public async Task A_stage_without_a_gateway_account_is_collected_offline()
        {
            await SetUpAsync();
            using (var scope = _host.Scope())
            {
                var db = _host.Get<PaymentDbContext>(scope);
                (await db.utblPayMerchants.SingleAsync()).IsActive = false;
                await db.SaveChangesAsync();
            }

            var point = await _host.WithAsync(sp => sp.GetRequiredService<IPaymentService>().GetCollectPointAsync("SERVICE_A", "submit"));
            Assert.True(point is { Payable: true, Online: false, AllowOffline: true });
            var quote = await QuoteAsync();
            Assert.Equal((false, true), (quote.CanPay, quote.CanPayOffline));
            Assert.True((await UploadAsync()).Success);
        }

        [Fact]
        public async Task An_offline_only_stage_is_paid_at_the_bank_even_with_a_gateway_account()
        {
            await SetUpAsync(stageKey: "pay", allowOnline: false);

            var point = await _host.WithAsync(sp => sp.GetRequiredService<IPaymentService>().GetCollectPointAsync("SERVICE_A", "pay"));
            Assert.True(point is { Payable: true, Online: false, AllowOnline: false, AllowOffline: true });
            var quote = await _host.WithAsync(async sp => (await sp.GetRequiredService<IPaymentService>().GetQuoteAsync("a1", "payment", "u1", stageKey: "pay")).Data!);
            Assert.Equal((false, true), (quote.CanPay, quote.CanPayOffline));
            Assert.Contains("paid at the bank", quote.Reason);

            // A page naming no stage (a Wait for Event step) is refused online too, and its fee still offers "Pay"
            var initiated = await _host.WithAsync(sp => sp.GetRequiredService<IPaymentService>().InitiateAsync(new InitiatePaymentRequest
            {
                SubjectId = "a1", Purpose = "payment", ReturnUrl = "https://example.test/return/{id}"
            }, "u1"));
            Assert.False(initiated.Success);
            Assert.Contains("payment", await _host.WithAsync(sp => sp.GetRequiredService<IPaymentService>().GetPayablePurposesAsync("SERVICE_A")));
            Assert.True((await UploadAsync(stageKey: "pay")).Success);
        }

        [Fact]
        public async Task A_fee_without_a_gateway_account_is_payable_when_a_stage_takes_it_offline()
        {
            await SetUpAsync();
            using (var scope = _host.Scope())
            {
                var db = _host.Get<PaymentDbContext>(scope);
                (await db.utblPayMerchants.SingleAsync()).IsActive = false;
                await db.SaveChangesAsync();
            }
            Assert.Contains("payment", await _host.WithAsync(sp => sp.GetRequiredService<IPaymentService>().GetPayablePurposesAsync("SERVICE_A")));
        }

        [Fact]
        public async Task A_stage_takes_online_or_offline_payment_or_both()
        {
            await _host.SetUpServiceAsync();
            using var scope = _host.Scope();
            var saved = await _host.Get<IPaymentAdminService>(scope).SaveCollectPointAsync(null, new SaveCollectPointRequest
            {
                ServiceCode = "SERVICE_A", StageKey = "submit", AllowOnline = false, AllowOffline = false
            }, "admin");
            Assert.False(saved.Success);
            Assert.Contains("both", saved.Message);
        }
    }
}
