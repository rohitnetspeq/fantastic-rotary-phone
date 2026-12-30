using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ATOGRegistration.Payment.Data;
using ATOGRegistration.Payment.Interfaces;
using ATOGRegistration.Payment.Models.Dtos;
using ATOGRegistration.Payment.Models.Enums;

namespace ATOGRegistration.Payment.Tests
{
    /// <summary>
    /// Fee lines set as "can be waived" (e.g. a late fee) are waived for one record with an order reference: the fee is
    /// worked out without them (lines after them see ₹0), a challan for the old amount is cancelled, and a waiver can be
    /// taken back.
    /// </summary>
    public class FeeWaiverTests : IDisposable
    {
        private readonly PaymentTestHost _host = new();

        public void Dispose() => _host.Dispose();

        private async Task<(int Fee, int Late, int Tax)> SetUpAsync()
        {
            await _host.SetUpServiceAsync(
                new SaveFeeRuleRequest { ServiceCode = "SERVICE_A", Label = "Licence fee", Amount = 1000, SortOrder = 1 },
                new SaveFeeRuleRequest { ServiceCode = "SERVICE_A", Label = "Late fee", Amount = 200, SortOrder = 2, CanBeWaived = true },
                new SaveFeeRuleRequest { ServiceCode = "SERVICE_A", Label = "Cess", Kind = FeeRuleKind.Percent, Amount = 10, SortOrder = 3 });
            _host.Subjects.Add("a1");
            using var scope = _host.Scope();
            var db = _host.Get<PaymentDbContext>(scope);
            Assert.True((await _host.Get<IPaymentAdminService>(scope).SaveCollectPointAsync(null, new SaveCollectPointRequest
            {
                ServiceCode = "SERVICE_A", StageKey = "submit", AllowOffline = true
            }, "admin")).Success);
            var ids = await db.utblPayFeeRules.OrderBy(r => r.SortOrder).Select(r => r.Id).ToListAsync();
            return (ids[0], ids[1], ids[2]);
        }

        private Task<PaymentResult<FeeQuoteDto>> WaiveAsync(params int[] ruleIds) => WaiveAsync(false, "Order 12/2026", ruleIds);

        private Task<PaymentResult<FeeQuoteDto>> WaiveAsync(bool revoke, string? reason, params int[] ruleIds) =>
            _host.WithAsync(sp => sp.GetRequiredService<IPaymentService>().WaiveAsync(new WaiveFeeRequest
            {
                SubjectId = "a1", Purpose = "payment", RuleIds = ruleIds.ToList(), Reason = reason, Revoke = revoke
            }, "officer1"));

        private Task<FeeQuoteDto> QuoteAsync() =>
            _host.WithAsync(async sp => (await sp.GetRequiredService<IPaymentService>().GetQuoteAsync("a1", "payment", "u1", stageKey: "submit")).Data!);

        [Fact]
        public async Task A_waived_line_is_left_out_and_lines_after_it_see_nothing()
        {
            var (fee, late, _) = await SetUpAsync();
            var before = await QuoteAsync();
            Assert.Equal(1320m, before.Total); // 1000 + 200 + 10 %
            Assert.Equal((true, late), (before.Lines[1].CanBeWaived, before.Lines[1].RuleId!.Value));

            Assert.False((await WaiveAsync(fee)).Success); // not a line that can be waived
            Assert.False((await WaiveAsync(false, null, late)).Success); // order reference required

            var waived = await WaiveAsync(late);
            Assert.True(waived.Success, waived.Message);
            Assert.Equal(1100m, waived.Data!.Total); // the cess is worked out on 1000 only
            var line = waived.Data.Lines.Single(l => l.RuleId == late);
            Assert.Equal((0m, 200m, "Order 12/2026"), (line.Amount, line.WaivedAmount, line.WaiverReason));
            Assert.False((await WaiveAsync(late)).Success); // already waived

            var history = await _host.WithAsync(sp => sp.GetRequiredService<IPaymentService>().GetWaiversAsync("a1"));
            Assert.Equal(("Late fee", "officer1"), (Assert.Single(history).Label, history[0].WaivedById));

            // Taken back: charged again
            var back = await WaiveAsync(true, null, late);
            Assert.True(back.Success, back.Message);
            Assert.Equal(1320m, back.Data!.Total);
        }

        [Fact]
        public async Task A_waiver_cancels_a_challan_for_the_old_amount()
        {
            var (_, late, _) = await SetUpAsync();
            var challan = (await _host.WithAsync(sp => sp.GetRequiredService<IPaymentService>().GenerateChallanAsync(
                new GenerateChallanRequest { SubjectId = "a1", StageKey = "submit" }, "u1"))).Data!;
            Assert.Equal(1320m, challan.Amount);

            Assert.True((await WaiveAsync(late)).Success);
            var old = (await _host.WithAsync(sp => sp.GetRequiredService<IPaymentService>().GetChallanAsync(challan.Id, "u1", false))).Data!;
            Assert.Equal((true, "The fee changed: charges were waived"), (old.IsCancelled, old.CancelReason));

            var fresh = (await _host.WithAsync(sp => sp.GetRequiredService<IPaymentService>().GenerateChallanAsync(
                new GenerateChallanRequest { SubjectId = "a1", StageKey = "submit" }, "u1"))).Data!;
            Assert.Equal(1100m, fresh.Amount);
        }

        [Fact]
        public async Task Nothing_is_waived_once_paid_or_while_a_receipt_is_checked()
        {
            var (_, late, _) = await SetUpAsync();
            var challan = (await _host.WithAsync(sp => sp.GetRequiredService<IPaymentService>().GenerateChallanAsync(
                new GenerateChallanRequest { SubjectId = "a1", StageKey = "submit" }, "u1"))).Data!;
            var receipt = await _host.WithAsync(sp => sp.GetRequiredService<IPaymentService>().SubmitOfflineAsync(new SubmitOfflinePaymentRequest
            {
                SubjectId = "a1", StageKey = "submit", ChallanId = challan.Id, ReceiptNumber = "BR-1", PaidOn = DateTime.Today,
                ReceiptPath = "/uploads/documents/br.pdf"
            }, "u1"));
            Assert.True(receipt.Success, receipt.Message);

            var waiting = await WaiveAsync(late);
            Assert.False(waiting.Success);
            Assert.Contains("awaiting verification", waiting.Message);

            Assert.True((await _host.WithAsync(sp => sp.GetRequiredService<IPaymentService>().VerifyOfflineAsync(
                new VerifyOfflinePaymentRequest { TransactionId = receipt.Data!.Id, Approve = true }, "officer1"))).Success);
            Assert.Contains("already been paid", (await WaiveAsync(late)).Message);
        }

        [Fact]
        public async Task Collections_show_each_line_collected_and_waived()
        {
            var (_, late, _) = await SetUpAsync();
            Assert.True((await WaiveAsync(late)).Success);
            var checkout = (await _host.WithAsync(sp => sp.GetRequiredService<IPaymentService>().InitiateAsync(
                new InitiatePaymentRequest { SubjectId = "a1", StageKey = "submit", ReturnUrl = "https://app.test/payments/return/{id}" }, "u1"))).Data!;
            Assert.Equal(PayStatus.Success, (await _host.WithAsync(sp => sp.GetRequiredService<IPaymentService>().HandleReturnAsync(checkout.TransactionId,
                new GatewayMessage { Fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["ok"] = "1", ["status"] = "success" } }))).Data!.Status);

            var report = await _host.WithAsync(sp => sp.GetRequiredService<IPaymentAdminService>().GetCollectionsAsync(new CollectionsQuery()));
            Assert.Equal((1, 1100m, 200m), (report.Payments, report.Collected, report.Waived));
            var lateRow = report.Rows.Single(r => r.Line == "Late fee");
            Assert.Equal((0m, 200m, 1), (lateRow.Collected, lateRow.Waived, lateRow.Payments));
            Assert.Equal(1000m, report.Rows.Single(r => r.Line == "Licence fee").Online);

            var lastYear = await _host.WithAsync(sp => sp.GetRequiredService<IPaymentAdminService>().GetCollectionsAsync(
                new CollectionsQuery { From = DateTime.Today.AddYears(-1), To = DateTime.Today.AddYears(-1).AddDays(5) }));
            Assert.Empty(lastYear.Rows);
        }

        [Fact]
        public async Task Only_checking_saves_nothing()
        {
            var (_, late, _) = await SetUpAsync();
            var check = await _host.WithAsync(sp => sp.GetRequiredService<IPaymentService>().WaiveAsync(new WaiveFeeRequest
            {
                SubjectId = "a1", RuleIds = new() { late }, Reason = "Order 1", ValidateOnly = true
            }, "officer1"));
            Assert.True(check.Success, check.Message);
            Assert.Equal(1320m, (await QuoteAsync()).Total);
        }
    }
}
