using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ATOGRegistration.Payment.Data;
using ATOGRegistration.Payment.Interfaces;
using ATOGRegistration.Payment.Models.Dtos;
using ATOGRegistration.Payment.Models.Enums;

namespace ATOGRegistration.Payment.Tests
{
    /// <summary>
    /// Officers (or a service's own code) assess a record's fee: from the fee lines or nothing, changing, adding and
    /// exempting charges as allowed; the newest assessment fixes the fee until it is paid.
    /// </summary>
    public class FeeAssessmentTests : IDisposable
    {
        private readonly PaymentTestHost _host = new();

        public void Dispose() => _host.Dispose();

        private static readonly FeeAssessmentPermissions Inspector = new() { CanChangeAmounts = true, CanAddItems = true };

        private async Task SetUpAsync(params SaveFeeRuleRequest[] lines)
        {
            await _host.SetUpServiceAsync(lines);
            _host.Subjects.Add("a1");
        }

        private Task<PaymentResult<FeeAssessmentDto>> GetAsync() =>
            _host.WithAsync(sp => sp.GetRequiredService<IPaymentService>().GetAssessmentAsync("a1", "payment", "officer1"));

        private Task<PaymentResult<FeeAssessmentDto>> SaveAsync(List<FeeAssessmentItemDto> items, FeeAssessmentPermissions? allowed, string step = "Inspection", bool recalculate = false) =>
            _host.WithAsync(sp => sp.GetRequiredService<IPaymentService>().SaveAssessmentAsync(new SaveFeeAssessmentRequest
            {
                SubjectId = "a1", Purpose = "payment", Items = items, Allowed = allowed, StepName = step, Recalculate = recalculate, Remarks = "Site inspected"
            }, "officer1"));

        private Task<FeeQuoteDto> QuoteAsync() =>
            _host.WithAsync(async sp => (await sp.GetRequiredService<IPaymentService>().GetQuoteAsync("a1", "payment", "u1")).Data!);

        [Fact]
        public async Task The_officer_starts_from_the_fee_lines_changes_and_adds_charges_and_the_assessment_is_charged()
        {
            await SetUpAsync();
            var start = (await GetAsync()).Data!;
            Assert.False(start.IsAssessed);
            var line = Assert.Single(start.Items);
            Assert.Equal(("Application fee", 100m), (line.Label, line.Amount));
            Assert.StartsWith("rule:", line.Key);

            line.Amount = 250;
            var saved = await SaveAsync(new List<FeeAssessmentItemDto>
            {
                line,
                new() { Label = "Penalty", Amount = 75.555m, Note = "3 months late" }
            }, Inspector);
            Assert.True(saved.Success, saved.Message);
            Assert.True(saved.Data!.IsAssessed);
            Assert.Equal(325.56m, saved.Data.Total);
            Assert.Equal("Inspection", Assert.Single(saved.Data.History).StepName);
            Assert.All(saved.Data.Items, i => Assert.False(string.IsNullOrEmpty(i.Key)));

            var quote = await QuoteAsync();
            Assert.True(quote.IsAssessed);
            Assert.Equal((325.56m, true), (quote.Total, quote.CanPay));
            Assert.Equal(new[] { "Application fee", "Penalty" }, quote.Lines.Select(l => l.Label));
            Assert.True(await _host.WithAsync(sp => sp.GetRequiredService<IPaymentService>().IsAssessedAsync("a1", "payment", "Inspection")));
            Assert.False(await _host.WithAsync(sp => sp.GetRequiredService<IPaymentService>().IsAssessedAsync("a1", "payment", "BO review")));
            Assert.Equal(new[] { "payment" }, await _host.WithAsync(sp => sp.GetRequiredService<IPaymentService>().GetAssessedPurposesAsync("a1")));
            Assert.Empty(await _host.WithAsync(sp => sp.GetRequiredService<IPaymentService>().GetAssessedPurposesAsync("other")));
        }

        [Fact]
        public async Task A_step_changes_only_what_it_allows()
        {
            await SetUpAsync();
            var line = (await GetAsync()).Data!.Items.Single();

            var added = await SaveAsync(new List<FeeAssessmentItemDto> { line, new() { Label = "Other", Amount = 10 } }, new FeeAssessmentPermissions { CanChangeAmounts = true });
            Assert.False(added.Success);
            Assert.Contains("add", added.Message);

            var removed = await SaveAsync(new List<FeeAssessmentItemDto>(), Inspector);
            Assert.False(removed.Success);
            Assert.Contains("remove", removed.Message);

            var exempted = await SaveAsync(new List<FeeAssessmentItemDto> { new() { Key = line.Key, Label = line.Label, Amount = line.Amount, Exempt = true, ExemptReason = "Order 12/2026" } }, Inspector);
            Assert.False(exempted.Success);
            Assert.Contains("exempt", exempted.Message);

            var changed = await SaveAsync(new List<FeeAssessmentItemDto> { new() { Key = line.Key, Label = line.Label, Amount = 1 } }, new FeeAssessmentPermissions { CanAddItems = true });
            Assert.False(changed.Success);
            Assert.False((await QuoteAsync()).IsAssessed);
        }

        [Fact]
        public async Task A_later_step_exempts_charges_and_may_take_the_fee_back_to_its_fee_lines()
        {
            await SetUpAsync();
            var line = (await GetAsync()).Data!.Items.Single();
            Assert.True((await SaveAsync(new List<FeeAssessmentItemDto> { line, new() { Label = "Backlog fee", Amount = 500 } }, Inspector)).Success);

            var assessed = (await GetAsync()).Data!.Items;
            var backlog = assessed.Single(i => i.Label == "Backlog fee");
            backlog.Exempt = true;
            backlog.ExemptReason = "Exempted by order 7/2026";
            var bo = new FeeAssessmentPermissions { CanExempt = true, CanRecalculate = true };
            var saved = (await SaveAsync(assessed, bo, "BO review")).Data!;
            Assert.Equal(100m, saved.Total);
            var quote = await QuoteAsync();
            var exempt = quote.Lines.Single(l => l.Label == "Backlog fee");
            Assert.Equal((0m, 500m, "Exempted by order 7/2026"), (exempt.Amount, exempt.WaivedAmount, exempt.WaiverReason));

            var back = await SaveAsync(new List<FeeAssessmentItemDto>(), bo, "BO review", recalculate: true);
            Assert.True(back.Success, back.Message);
            Assert.False(back.Data!.IsAssessed);
            Assert.Equal(100m, back.Data.Total);
            Assert.True(back.Data.History[0].Recalculated);
            Assert.False((await QuoteAsync()).IsAssessed);
        }

        [Fact]
        public async Task A_fee_without_fee_lines_is_whatever_is_assessed()
        {
            await SetUpAsync();
            using (var scope = _host.Scope())
            {
                var db = _host.Get<PaymentDbContext>(scope);
                db.utblPayFeeRules.RemoveRange(db.utblPayFeeRules);
                await db.SaveChangesAsync();
            }
            var before = await QuoteAsync();
            Assert.False(before.CanPay);
            Assert.Contains("assessed", before.Reason);
            Assert.Empty((await GetAsync()).Data!.Items);

            Assert.True((await SaveAsync(new List<FeeAssessmentItemDto> { new() { Label = "Trade licence fee", Amount = 1200 } }, null)).Success);
            var quote = await QuoteAsync();
            Assert.Equal((1200m, true), (quote.Total, quote.CanPay));
        }

        [Fact]
        public async Task A_paid_fee_or_a_receipt_waiting_cannot_be_assessed_and_waivers_give_way_to_the_assessment()
        {
            await SetUpAsync(new SaveFeeRuleRequest { ServiceCode = "SERVICE_A", Label = "Application fee", Amount = 100, CanBeWaived = true });
            var line = (await GetAsync()).Data!.Items.Single();
            Assert.True((await SaveAsync(new List<FeeAssessmentItemDto> { line }, null)).Success);

            var waive = await _host.WithAsync(sp => sp.GetRequiredService<IPaymentService>().WaiveAsync(new WaiveFeeRequest
            {
                SubjectId = "a1", RuleIds = new List<int> { line.RuleId!.Value }, Reason = "Order 1"
            }, "officer1"));
            Assert.False(waive.Success);
            Assert.Contains("assessment", waive.Message);

            using (var scope = _host.Scope())
            {
                var db = _host.Get<PaymentDbContext>(scope);
                db.utblPayTransactions.Add(new Models.Entities.utblPayTransaction
                {
                    OrderId = "P1", ServiceCode = "SERVICE_A", SubjectId = "a1", Purpose = "payment", PayerUserId = "u1", Amount = 100,
                    Status = PayStatus.Success, Gateway = PayGateway.Easebuzz, CreatedOn = DateTime.UtcNow
                });
                await db.SaveChangesAsync();
            }
            var locked = await SaveAsync(new List<FeeAssessmentItemDto> { line }, null);
            Assert.False(locked.Success);
            Assert.Contains("paid", locked.Message);
            Assert.NotNull((await GetAsync()).Data!.LockedReason);
        }
    }
}
