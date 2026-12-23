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
using System.Text.Json.Nodes;

namespace ATOGRegistration.Licensing.Tests
{
    /// <summary>Validity taken from the application: dates or a duration answered, a period per category, a longest validity.</summary>
    public class AnswerValidityTests
    {
        private static readonly DateTime Issued = new(2026, 12, 1, 10, 0, 0);

        private static (DateTime From, DateTime? To) Validity(utblLicSettings rule, string data) =>
            LicenceRules.Validity(rule, DocumentModel.Build("{ \"data\": " + data + " }", null, null), Issued);

        private static utblLicSettings FromAnswers() => new()
        {
            ValidityKind = LicenceValidityKind.FromAnswers, ValidFromField = "eventStart", ValidToField = "eventEnd",
            DurationField = "days", DurationUnit = LicenceDurationUnit.Days
        };

        [Fact]
        public void Dates_or_a_duration_answered()
        {
            Assert.Equal((new DateTime(2026, 12, 20), (DateTime?)new DateTime(2026, 12, 22)),
                Validity(FromAnswers(), """{ "eventStart": "2026-12-20", "eventEnd": "2026-12-22" }"""));
            Assert.Equal((new DateTime(2026, 12, 20), (DateTime?)new DateTime(2026, 12, 29)),
                Validity(FromAnswers(), """{ "eventStart": "2026-12-20", "days": 10 }"""));
            // No start answered: the day it is issued; nothing answered and no period: no end
            Assert.Equal((Issued.Date, (DateTime?)new DateTime(2026, 12, 3)), Validity(FromAnswers(), """{ "days": "3" }"""));
            Assert.Null(Validity(FromAnswers(), "{}").To);
            var withPeriod = FromAnswers();
            withPeriod.DurationValue = 7;
            Assert.Equal(new DateTime(2026, 12, 7), Validity(withPeriod, "{}").To);
        }

        [Fact]
        public void A_period_per_category_and_a_longest_validity()
        {
            var rule = new utblLicSettings
            {
                ValidityKind = LicenceValidityKind.Duration, DurationValue = 10, DurationUnit = LicenceDurationUnit.Days, MaxValidDays = 12,
                ValidityRulesJson = JsonSerializer.Serialize(new[]
                {
                    new ValidityRule { Field = "category", Values = { "Drone" }, DurationValue = 15, DurationUnit = LicenceDurationUnit.Days },
                    new ValidityRule { Field = "category", Values = { "Event", "Fair" }, DurationValue = 7, DurationUnit = LicenceDurationUnit.Days }
                }, new JsonSerializerOptions(JsonSerializerDefaults.Web))
            };
            Assert.Equal(new DateTime(2026, 12, 7), Validity(rule, """{ "category": "fair" }""").To);
            Assert.Equal(new DateTime(2026, 12, 12), Validity(rule, """{ "category": "Drone" }""").To);   // 15 days, at most 12
            Assert.Equal(new DateTime(2026, 12, 10), Validity(rule, """{ "category": "Film" }""").To);    // the default period
        }

        [Fact]
        public void An_extension_moves_the_expiry_within_the_longest_allowed()
        {
            var settings = new utblLicSettings { ExtensionToField = "extendTo", ExtensionDaysField = "extraDays", ExtensionMaxDays = 10, ExtensionMaxField = "maxDays" };
            var current = new DateTime(2026, 12, 31);
            DateTime Extended(string data) => LicenceRules.ExtendedTo(settings, current, DocumentModel.Build("{ \"data\": " + data + " }", null, null));

            Assert.Equal(new DateTime(2027, 1, 5), Extended("""{ "extendTo": "2027-01-05" }"""));
            Assert.Equal(new DateTime(2027, 1, 10), Extended("""{ "extendTo": "2027-03-01" }"""));               // at most 10 days
            Assert.Equal(new DateTime(2027, 1, 4), Extended("""{ "extendTo": "2027-03-01", "maxDays": 4 }"""));  // the answer's limit is smaller
            Assert.Equal(new DateTime(2027, 1, 3), Extended("""{ "extraDays": 3 }"""));
            Assert.Equal(current, Extended("""{ "extendTo": "2026-12-01" }"""));                                  // not later: unchanged
        }

        [Fact]
        public void Extension_rules_allow_only_matching_licences_with_their_own_limits()
        {
            var settings = new utblLicSettings
            {
                ExtensionsAllowed = true, ExtensionToField = "extendTo", ExtensionMaxDays = 10, ExtensionMaxCount = 1,
                ExtensionRulesJson = LicenceRules.WriteExtensionRules(new[]
                {
                    new ExtensionRule { Field = "type", Values = { "Temporary" }, MaxDays = 30, MaxCount = 2 },
                    new ExtensionRule { Field = "type", Values = { "Seasonal", "Event" } }
                })
            };
            JsonObject Model(string data) => DocumentModel.Build("{ \"data\": " + data + " }", null, null);

            Assert.Equal(new LicenceRules.ExtensionLimits(true, 30, null, 2), LicenceRules.Extension(settings, Model("""{ "type": "temporary" }""")));
            Assert.Equal(new LicenceRules.ExtensionLimits(true, 10, null, 1), LicenceRules.Extension(settings, Model("""{ "type": "Event" }""")));   // blank: the service's
            Assert.False(LicenceRules.Extension(settings, Model("""{ "type": "Permanent" }""")).Allowed);                                          // no rule holds
            Assert.False(LicenceRules.Extension(settings, null).Allowed);

            var current = new DateTime(2026, 12, 31);
            Assert.Equal(new DateTime(2027, 1, 30), LicenceRules.ExtendedTo(settings, current, Model("""{ "type": "Temporary", "extendTo": "2027-03-01" }""")));
            Assert.Equal(new DateTime(2027, 1, 10), LicenceRules.ExtendedTo(settings, current, Model("""{ "type": "Seasonal", "extendTo": "2027-03-01" }""")));

            settings.ExtensionRulesJson = null;
            Assert.True(LicenceRules.Extension(settings, Model("{}")).Allowed);   // no rules: every licence
        }
    }

    /// <summary>Request extension: one at a time, a new version with the same number and a later expiry, a limited number of times.</summary>
    public sealed class ExtensionTests : IDisposable
    {
        private readonly SqliteConnection _connection = new("DataSource=:memory:");
        private readonly ServiceProvider _provider;

        public ExtensionTests()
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

        private Task<LicensingResult<LicenceDto>> IssueAsync(string subjectId, string data) =>
            WithAsync(s => s.IssueAsync(new IssueLicenceRequest
            {
                ServiceCode = "DRONE", SubjectId = subjectId, HolderUserId = "citizen1", IssuedOn = DateTime.Today, SnapshotJson = "{ \"data\": " + data + " }"
            }, "officer1"));

        [Fact]
        public async Task A_permission_valid_for_the_days_asked_is_extended_once()
        {
            var saved = await WithAsync(s => s.SaveSettingsAsync(new LicenceSettingsDto
            {
                ServiceCode = "DRONE", Name = "Drone permission", NumberPattern = "DP/{seq:3}",
                ValidityKind = LicenceValidityKind.FromAnswers, DurationField = "days", DurationUnit = LicenceDurationUnit.Days, MaxValidDays = 30,
                ExtensionsAllowed = true, ExtensionToField = "extendTo", ExtensionMaxDays = 10, ExtensionMaxCount = 1, ExtensionFields = "extendTo"
            }, "admin"));
            Assert.True(saved.Success, saved.Message);

            var permission = (await IssueAsync("a1", """{ "days": 5 }""")).Data!;
            Assert.Equal(DateTime.Today.AddDays(4), permission.ValidTo);

            Assert.True((await WithAsync(s => s.StartAmendmentAsync(permission.Id, "e1", "citizen1", LicenceAmendmentKind.Extension))).Success);
            Assert.Contains("already in progress", (await WithAsync(s => s.StartAmendmentAsync(permission.Id, "e9", "citizen1", LicenceAmendmentKind.Extension))).Message);

            var extended = (await IssueAsync("e1", "{ \"extendTo\": \"" + DateTime.Today.AddDays(60).ToString("yyyy-MM-dd") + "\" }")).Data!;
            Assert.Equal((permission.LicenceNumber, 2, DateTime.Today.AddDays(14), 1),
                (extended.LicenceNumber, extended.Version, extended.ValidTo, extended.ExtensionCount)); // 10 days at most
            Assert.Equal(LicenceStatus.Superseded, (await WithAsync(s => s.GetAsync(permission.Id)))!.Status);

            Assert.Contains("the most allowed", (await WithAsync(s => s.StartAmendmentAsync(extended.Id, "e2", "citizen1", LicenceAmendmentKind.Extension))).Message);
        }

        [Fact]
        public async Task With_extension_rules_only_matching_licences_can_ask()
        {
            var saved = await WithAsync(s => s.SaveSettingsAsync(new LicenceSettingsDto
            {
                ServiceCode = "DRONE", Name = "Drone permission", NumberPattern = "DP/{seq:3}",
                ValidityKind = LicenceValidityKind.Duration, DurationValue = 10, DurationUnit = LicenceDurationUnit.Days,
                ExtensionsAllowed = true, ExtensionToField = "extendTo", ExtensionMaxDays = 5,
                ExtensionRules = { new ExtensionRule { Field = "type", Values = { "Temporary" }, MaxDays = 20, MaxCount = 1 } }
            }, "admin"));
            Assert.True(saved.Success, saved.Message);
            Assert.Single((await WithAsync(s => s.GetSettingsAsync("DRONE")))!.ExtensionRules);

            var permanent = (await IssueAsync("a1", """{ "type": "Permanent" }""")).Data!;
            Assert.False(permanent.ExtensionAllowed);
            Assert.Contains("cannot be extended online", (await WithAsync(s => s.StartAmendmentAsync(permanent.Id, "e1", "citizen1", LicenceAmendmentKind.Extension))).Message);

            var temporary = (await IssueAsync("a2", """{ "type": "Temporary" }""")).Data!;
            Assert.Equal((true, 20, 1), (temporary.ExtensionAllowed, temporary.ExtensionMaxDays, temporary.ExtensionMaxCount));
            Assert.True((await WithAsync(s => s.StartAmendmentAsync(temporary.Id, "e2", "citizen1", LicenceAmendmentKind.Extension))).Success);
            var extended = (await IssueAsync("e2", "{ \"type\": \"Temporary\", \"extendTo\": \"" + DateTime.Today.AddDays(90).ToString("yyyy-MM-dd") + "\" }")).Data!;
            Assert.Equal(temporary.ValidTo!.Value.AddDays(20), extended.ValidTo);   // the rule's 20 days, not the service's 5
        }

        [Fact]
        public async Task Extensions_need_the_service_to_allow_them_and_an_expiry()
        {
            await WithAsync(s => s.SaveSettingsAsync(new LicenceSettingsDto { ServiceCode = "DRONE", Name = "Registration", NumberPattern = "R/{seq}" }, "admin"));
            var licence = (await IssueAsync("a1", "{}")).Data!;
            Assert.Contains("cannot be extended online", (await WithAsync(s => s.StartAmendmentAsync(licence.Id, "e1", "citizen1", LicenceAmendmentKind.Extension))).Message);

            var refused = await WithAsync(s => s.SaveSettingsAsync(new LicenceSettingsDto
            {
                ServiceCode = "DRONE", Name = "Registration", NumberPattern = "R/{seq}", ExtensionsAllowed = true, ExtensionToField = "extendTo"
            }, "admin"));
            Assert.Contains("does not expire cannot be extended", refused.Message);
        }
    }
}
