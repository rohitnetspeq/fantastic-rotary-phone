using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ATOGRegistration.Licensing.Data;
using ATOGRegistration.Licensing.Interfaces;
using ATOGRegistration.Licensing.Models.Dtos;
using ATOGRegistration.Licensing.Models.Entities;
using ATOGRegistration.Licensing.Models.Enums;
using ATOGRegistration.Licensing.Services;
using System.Text.Json;

namespace ATOGRegistration.Licensing.Tests
{
    /// <summary>Numbers of renewed, earlier and imported licences (new, kept or rewritten), and values carried between versions.</summary>
    public sealed class NumberingTests : IDisposable
    {
        private readonly SqliteConnection _connection = new("DataSource=:memory:");
        private readonly ServiceProvider _provider;
        private static readonly DateTime May2026 = new(2026, 5, 1);

        public NumberingTests()
        {
            _connection.Open();
            var services = new ServiceCollection();
            services.AddLogging();
            services.AddLicensing(options => options.UseSqlite(_connection));
            _provider = services.BuildServiceProvider();
            using var scope = _provider.CreateScope();
            scope.ServiceProvider.GetRequiredService<LicensingDbContext>().Database.EnsureCreated();
        }

        public void Dispose()
        {
            _provider.Dispose();
            _connection.Dispose();
        }

        private async Task<T> WithAsync<T>(Func<ILicensingService, Task<T>> action)
        {
            using var scope = _provider.CreateScope();
            return await action(scope.ServiceProvider.GetRequiredService<ILicensingService>());
        }

        private Task<LicensingResult<LicenceSettingsDto>> RulesAsync(Action<LicenceSettingsDto>? change = null)
        {
            var rules = new LicenceSettingsDto
            {
                ServiceCode = "TRADE", Name = "Trade licence", NumberPattern = "TL/{fy}/{seq:5}", ExistingNumberField = "oldLicenceNumber",
                ValidityKind = LicenceValidityKind.FixedDate, FixedEndMonth = 3, FixedEndDay = 31, RenewalOpensDaysBefore = 60, GraceDays = 30,
                ReformatPattern = "TL/{fy}/{oldseq}",
                CarriedValues = { new CarriedValue { Key = "renewalAmount", From = "reports.assessment.amount", Label = "Renewal amount" } }
            };
            change?.Invoke(rules);
            return WithAsync(s => s.SaveSettingsAsync(rules, "admin"));
        }

        private Task<LicensingResult<LicenceDto>> IssueAsync(string subjectId, string? earlier = null, string data = "{}", string reports = "{}", DateTime? on = null) =>
            WithAsync(s => s.IssueAsync(new IssueLicenceRequest
            {
                ServiceCode = "TRADE", SubjectId = subjectId, HolderUserId = "citizen1", IssuedOn = on ?? May2026, EarlierNumber = earlier,
                SnapshotJson = "{ \"data\": " + data + ", \"reports\": " + reports + " }"
            }, "officer1"));

        /// <summary>A licence of the old records, inserted the way a manual import does (IsImported, no holder user yet).</summary>
        private void Imported(string number, decimal? amount = null, LicenceStatus status = LicenceStatus.Active)
        {
            using var scope = _provider.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<LicensingDbContext>();
            db.utblLicLicences.Add(new utblLicLicence
            {
                ServiceCode = "TRADE", SubjectId = "import:TRADE:" + number, LicenceNumber = number, HolderUserId = string.Empty, HolderName = "Karma Wangchuk",
                IssuedOn = new DateTime(2019, 4, 10), ValidFrom = new DateTime(2025, 4, 1), ValidTo = new DateTime(2026, 3, 31), Status = status, IsImported = true,
                SnapshotJson = """{ "applicantName": "Karma Wangchuk", "data": { "tradeName": "Karma Stores" } }""",
                ValuesJson = amount == null ? null : JsonSerializer.Serialize(new Dictionary<string, decimal> { ["renewalAmount"] = amount.Value })
            });
            db.SaveChanges();
        }

        [Fact]
        public void Renewal_opens_and_grace_ends_by_the_calendar()
        {
            var settings = new ATOGRegistration.Licensing.Models.Entities.utblLicSettings { RenewalOpensDaysBefore = 30, GraceDays = 10 };
            var expiry = new DateTime(2027, 3, 31);
            Assert.Equal((new DateTime(2027, 3, 1), new DateTime(2027, 4, 10)), (LicenceRules.OpensOn(settings, expiry), LicenceRules.GraceEndsOn(settings, expiry)));

            // The 1st of the month, 2 months before; the grace period to the end of the next month
            settings.RenewalOpensMonthsBefore = 2;
            settings.GraceMonths = 1;
            Assert.Equal((new DateTime(2027, 1, 1), new DateTime(2027, 4, 30)), (LicenceRules.OpensOn(settings, expiry), LicenceRules.GraceEndsOn(settings, expiry)));
            settings.RenewalOpensOnDay = 15;
            settings.GraceEndsOnDay = 15;
            Assert.Equal((new DateTime(2027, 1, 15), new DateTime(2027, 4, 15)), (LicenceRules.OpensOn(settings, expiry), LicenceRules.GraceEndsOn(settings, expiry)));
            // Day 31 in a short month: its last day
            settings.RenewalOpensOnDay = 31;
            Assert.Equal(new DateTime(2027, 2, 28), LicenceRules.OpensOn(new ATOGRegistration.Licensing.Models.Entities.utblLicSettings { RenewalOpensMonthsBefore = 1, RenewalOpensOnDay = 31 }, expiry));
        }

        [Fact]
        public void An_earlier_number_is_rewritten_keeping_its_serial()
        {
            Assert.Equal("TL/2026-27/00123", LicenceRules.Reformat("TL/{fy}/{oldseq}", "TL/2019/00123", null, "TRADE", May2026));
            Assert.Equal("TL/2026/0123", LicenceRules.Reformat("TL/{year}/{oldseq:4}", "TL-123-OLD", null, "TRADE", May2026));
            Assert.Equal("NEW/45/2019", LicenceRules.Reformat("NEW/{oldseq}/2019", "45/2019", @"^(?<seq>\d+)/", "TRADE", May2026));
            Assert.Equal("X-TL/1", LicenceRules.Reformat("X-{old}", "TL/1", null, "TRADE", May2026));
            Assert.Null(LicenceRules.Reformat("TL/{fy}/{oldseq}", "NO-DIGITS", null, "TRADE", May2026));
            Assert.False(LicenceRules.IsValidReformatPattern("TL/{fy}/{seq}"));   // needs the earlier number
            Assert.False(LicenceRules.IsValidReformatPattern("TL/{bad}/{old}"));
            Assert.NotNull(LicenceRules.SerialPatternProblem("(unclosed"));
        }

        [Fact]
        public async Task A_number_not_in_the_records_is_kept_rewritten_or_replaced()
        {
            Assert.True((await RulesAsync()).Success);
            var kept = (await IssueAsync("a1", "TL/2019/00123")).Data!;
            Assert.Equal(("TL/2019/00123", 1, (string?)null), (kept.LicenceNumber, kept.Version, kept.EarlierNumber));

            await RulesAsync(r => r.EarlierNumbering = LicenceNumbering.Reformat);
            var rewritten = (await IssueAsync("a2", "TL/2018/00777")).Data!;
            Assert.Equal(("TL/2026-27/00777", "TL/2018/00777"), (rewritten.LicenceNumber, rewritten.EarlierNumber));

            await RulesAsync(r => r.EarlierNumbering = LicenceNumbering.New);
            var renumbered = (await IssueAsync("a3", "OLD-55")).Data!;
            Assert.Equal(("TL/2026-27/00001", "OLD-55"), (renumbered.LicenceNumber, renumbered.EarlierNumber));
            // Found again by the number it had
            Assert.Equal(renumbered.Id, (await WithAsync(s => s.GetByNumberAsync("OLD-55")))!.Id);

            // Without an earlier number: from the pattern; with one that must be in the records: refused
            Assert.Equal("TL/2026-27/00002", (await IssueAsync("a4")).Data!.LicenceNumber);
            await RulesAsync(r => r.EarlierMustMatchRecords = true);
            Assert.Contains("not in the records", (await IssueAsync("a5", "TL/2010/00001")).Message);
        }

        [Fact]
        public async Task An_imported_licence_is_continued_by_the_application_that_enters_its_number()
        {
            // The old records expired before this system: still renewable late
            await RulesAsync(r => { r.MigratedNumbering = LicenceNumbering.Reformat; r.RenewableAfterGrace = true; r.RenewalOpensDaysBefore = 366; });
            Imported("TL/2019/00123", 5000);
            Imported("TL/2019/00125", status: LicenceStatus.Revoked);

            var old = (await WithAsync(s => s.FindEarlierAsync("TRADE", "TL/2019/00123")))!;
            Assert.Equal((true, "Karma Wangchuk", 5000m), (old.IsImported, old.HolderName, old.Values!["renewalAmount"]!.GetValue<decimal>()));

            // Renewed late in May: valid to the next 31 March, rewritten number, the amount carried over
            var continued = (await IssueAsync("r1", "TL/2019/00123")).Data!;
            Assert.Equal(("TL/2026-27/00123", "TL/2019/00123", new DateTime(2027, 3, 31)), (continued.LicenceNumber, continued.EarlierNumber, continued.ValidTo));
            Assert.Equal(old.Id, continued.PreviousLicenceId);
            Assert.Equal(5000m, continued.Values!["renewalAmount"]!.GetValue<decimal>());
            Assert.Equal(LicenceStatus.Renewed, (await WithAsync(s => s.GetAsync(old.Id)))!.Status);

            // A cancelled one cannot be continued; the next renewal revises the amount (from the officer's report)
            Assert.Contains("was cancelled", (await IssueAsync("r2", "TL/2019/00125")).Message);
            await RulesAsync(r => { r.MigratedNumbering = LicenceNumbering.Reformat; r.RenewalNumbering = LicenceNumbering.Keep; r.RenewableAfterGrace = true; r.RenewalOpensDaysBefore = 366; });
            Assert.True((await WithAsync(s => s.StartRenewalAsync(continued.Id, "r3", "citizen1", default))).Success);
            var renewed = (await IssueAsync("r3", reports: """{ "assessment": { "amount": 5500 } }""", on: new DateTime(2027, 3, 1))).Data!;
            Assert.Equal(("TL/2026-27/00123", 2, 5500m), (renewed.LicenceNumber, renewed.Version, renewed.Values!["renewalAmount"]!.GetValue<decimal>()));

            var history = await WithAsync(s => s.GetHistoryAsync(renewed.Id));
            Assert.Equal(new[] { "Imported", "Renewed", "Renewed" }, history.Select(h => h.Kind));
            Assert.Equal(new[] { 5000m, 5000m, 5500m }, history.Select(h => h.Values!["renewalAmount"]!.GetValue<decimal>()));
            Assert.Equal(new[] { "TL/2019/00123", "TL/2026-27/00123", "TL/2026-27/00123" }, history.Select(h => h.LicenceNumber));
        }

        [Fact]
        public async Task A_renewal_takes_a_new_kept_or_rewritten_number()
        {
            // One-day licences renewable late, so each can be renewed today
            void Short(LicenceSettingsDto r)
            {
                r.NumberPattern = "TL/{year}/{seq:3}";
                r.ValidityKind = LicenceValidityKind.Duration;
                r.DurationValue = 1;
                r.DurationUnit = LicenceDurationUnit.Days;
                r.RenewableAfterGrace = true;
                r.ReformatPattern = "TL/{year}/{oldseq}";
            }
            await RulesAsync(Short);
            var first = (await IssueAsync("a1", on: new DateTime(2025, 6, 1))).Data!;
            Assert.Equal("TL/2025/001", first.LicenceNumber);

            async Task<LicenceDto> RenewAsync(LicenceDto licence, string subjectId, LicenceNumbering numbering, DateTime on)
            {
                await RulesAsync(r => { Short(r); r.RenewalNumbering = numbering; });
                var started = await WithAsync(s => s.StartRenewalAsync(licence.Id, subjectId, "citizen1", default));
                Assert.True(started.Success, started.Message);
                return (await IssueAsync(subjectId, on: on)).Data!;
            }

            var rewritten = await RenewAsync(first, "r1", LicenceNumbering.Reformat, new DateTime(2026, 3, 1));
            Assert.Equal(("TL/2026/001", "TL/2025/001", 1), (rewritten.LicenceNumber, rewritten.EarlierNumber, rewritten.Version));
            var kept = await RenewAsync(rewritten, "r2", LicenceNumbering.Keep, new DateTime(2027, 3, 1));
            Assert.Equal(("TL/2026/001", 2), (kept.LicenceNumber, kept.Version));
            var renumbered = await RenewAsync(kept, "r3", LicenceNumbering.New, new DateTime(2028, 3, 1));
            Assert.Equal(("TL/2028/001", "TL/2026/001"), (renumbered.LicenceNumber, renumbered.EarlierNumber));
        }

        [Fact]
        public async Task Rewriting_needs_a_pattern_and_values_need_names()
        {
            Assert.Contains("{old} or {oldseq}", (await RulesAsync(r => { r.RenewalNumbering = LicenceNumbering.Reformat; r.ReformatPattern = null; })).Message);
            Assert.Contains("name of letters", (await RulesAsync(r => r.CarriedValues.Add(new CarriedValue { Key = "1bad" }))).Message);
            Assert.Contains("earlier licence number before", (await RulesAsync(r => { r.ExistingNumberField = null; r.EarlierMustMatchRecords = true; })).Message);
        }
    }
}
