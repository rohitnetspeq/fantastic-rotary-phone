using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Platform.Licensing.Data;
using Platform.Licensing.Interfaces;
using Platform.Licensing.Models.Dtos;
using Platform.Licensing.Models.Entities;
using Platform.Licensing.Models.Enums;
using Platform.Licensing.Services;

// LicensingService.Today is shared: the tests set it, so they run one at a time
[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace Platform.Licensing.Tests
{
    public class LicenceRulesTests
    {
        private static readonly utblLicSettings OneYear = new() { ValidityKind = LicenceValidityKind.Duration, DurationValue = 1, DurationUnit = LicenceDurationUnit.Years };
        private static readonly utblLicSettings MarchEnd = new() { ValidityKind = LicenceValidityKind.FixedDate, FixedEndMonth = 3, FixedEndDay = 31 };

        [Theory]
        [InlineData("2026-04-01", "2027-03-31")]
        [InlineData("2026-11-23", "2027-11-22")]
        public void A_duration_ends_the_day_before_the_anniversary(string start, string end) =>
            Assert.Equal(DateTime.Parse(end), LicenceRules.ValidTo(OneYear, DateTime.Parse(start)));

        [Theory]
        [InlineData("2026-06-01", null, "2027-03-31")]
        [InlineData("2026-03-20", null, "2026-03-31")]
        [InlineData("2026-03-20", 30, "2027-03-31")]  // issued in the last 30 days: valid to next year's 31 March
        [InlineData("2026-03-31", null, "2026-03-31")]
        [InlineData("2026-04-01", 30, "2027-03-31")]
        public void A_fixed_end_date_is_the_next_one(string issued, int? shortPeriod, string end)
        {
            var settings = new utblLicSettings { ValidityKind = LicenceValidityKind.FixedDate, FixedEndMonth = 3, FixedEndDay = 31, ShortPeriodDays = shortPeriod };
            Assert.Equal(DateTime.Parse(end), LicenceRules.ValidTo(settings, DateTime.Parse(issued)));
        }

        [Fact]
        public void No_validity_means_no_expiry() =>
            Assert.Null(LicenceRules.ValidTo(new utblLicSettings(), DateTime.Today));

        [Theory]
        [InlineData("TL/{fy}/{seq:5}", "2027-02-10", 7, "TL/2026-27/00007", "2026-27")]
        [InlineData("{service}/{year}/{seq}", "2026-04-02", 12, "TRADE/2026/12", "2026")]
        [InlineData("RC-{seq:4}", "2026-04-02", 3, "RC-0003", "all")]
        public void Numbers_follow_the_pattern(string pattern, string issued, int seq, string number, string period)
        {
            Assert.Equal(number, LicenceRules.Number(pattern, "TRADE", DateTime.Parse(issued), seq));
            Assert.Equal(period, LicenceRules.Period(pattern, DateTime.Parse(issued)));
        }

        [Theory]
        [InlineData("TL/{fy}/{seq:5}", true)]
        [InlineData("TL/{year}", false)]           // no running number
        [InlineData("TL/{month}/{seq}", false)]    // unknown token
        public void Patterns_are_checked(string pattern, bool valid) =>
            Assert.Equal(valid, LicenceRules.IsValidPattern(pattern));

        [Theory]
        [InlineData("2027-01-01", LicenceRenewalState.Active, false, 0)]
        [InlineData("2027-02-01", LicenceRenewalState.RenewalOpen, true, 0)]   // 60 days before 31 March
        [InlineData("2027-03-31", LicenceRenewalState.RenewalOpen, true, 0)]
        [InlineData("2027-04-10", LicenceRenewalState.InGrace, true, 10)]
        [InlineData("2027-05-15", LicenceRenewalState.Expired, false, 45)]
        public void Renewal_opens_before_expiry_and_has_a_grace_period(string today, LicenceRenewalState state, bool canRenew, int daysLate)
        {
            var settings = new utblLicSettings { ValidityKind = LicenceValidityKind.FixedDate, FixedEndMonth = 3, FixedEndDay = 31, RenewalOpensDaysBefore = 60, GraceDays = 30 };
            var licence = new utblLicLicence { LicenceNumber = "TL/1", ValidFrom = new DateTime(2026, 4, 1), ValidTo = new DateTime(2027, 3, 31) };

            var status = LicenceRules.Renewal(licence, settings, DateTime.Parse(today));
            Assert.Equal((state, canRenew, daysLate), (status.State, status.CanRenew, status.DaysLate));

            // Renewable after the grace period too, when the service allows it (late)
            settings.RenewableAfterGrace = true;
            if (state == LicenceRenewalState.Expired)
                Assert.True(LicenceRules.Renewal(licence, settings, DateTime.Parse(today)) is { CanRenew: true, IsLate: true });
        }

        [Fact]
        public void A_renewal_continues_from_the_old_expiry_or_starts_on_the_day_issued()
        {
            var previous = new utblLicLicence { ValidTo = new DateTime(2027, 3, 31) };
            Assert.Equal((new DateTime(2027, 4, 1), new DateTime(2028, 3, 31)),
                LicenceRules.RenewedValidity(MarchEnd, previous, new DateTime(2027, 3, 10)));

            var fromIssue = new utblLicSettings { ValidityKind = LicenceValidityKind.Duration, DurationValue = 1, DurationUnit = LicenceDurationUnit.Years, RenewalStart = LicenceRenewalStart.Issue };
            Assert.Equal((new DateTime(2027, 4, 20), (DateTime?)new DateTime(2028, 4, 19)),
                LicenceRules.RenewedValidity(fromIssue, previous, new DateTime(2027, 4, 20)));
        }
    }

    public sealed class LicensingServiceTests : IDisposable
    {
        private readonly SqliteConnection _connection = new("DataSource=:memory:");
        private readonly ServiceProvider _provider;

        public LicensingServiceTests()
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
            LicensingService.Today = () => DateTime.Today;
            _provider.Dispose();
            _connection.Dispose();
        }

        private async Task<T> WithAsync<T>(Func<ILicensingService, Task<T>> action)
        {
            using var scope = _provider.CreateScope();
            return await action(scope.ServiceProvider.GetRequiredService<ILicensingService>());
        }

        private Task SetUpAsync(string reminders = "30,7,1", string? externalRenewalEvidenceField = null) => WithAsync(async s =>
        {
            var saved = await s.SaveSettingsAsync(new LicenceSettingsDto
            {
                ServiceCode = "TRADE", Name = "Trade licence", NumberPattern = "TL/{fy}/{seq:4}",
                ValidityKind = LicenceValidityKind.FixedDate, FixedEndMonth = 3, FixedEndDay = 31, ShortPeriodDays = 30,
                RenewalOpensDaysBefore = 60, GraceDays = 30, ReminderDays = reminders, ExternalRenewalEvidenceField = externalRenewalEvidenceField
            }, "admin");
            Assert.True(saved.Success, saved.Message);
            return saved;
        });

        private Task<LicensingResult<LicenceDto>> IssueAsync(string subjectId, DateTime issuedOn, string holder = "citizen1") =>
            WithAsync(s => s.IssueAsync(new IssueLicenceRequest { ServiceCode = "TRADE", SubjectId = subjectId, HolderUserId = holder, IssuedOn = issuedOn }, "officer1"));

        [Fact]
        public async Task Issuing_numbers_the_licence_and_is_done_once_per_application()
        {
            await SetUpAsync();
            var first = await IssueAsync("app-1", new DateTime(2026, 6, 1));
            Assert.True(first.Success, first.Message);
            Assert.Equal(("TL/2026-27/0001", new DateTime(2027, 3, 31)), (first.Data!.LicenceNumber, first.Data.ValidTo!.Value));

            // Certificate page and workflow both ask: the same licence
            var again = await IssueAsync("app-1", new DateTime(2026, 6, 2));
            Assert.Equal(first.Data.Id, again.Data!.Id);

            Assert.Equal("TL/2026-27/0002", (await IssueAsync("app-2", new DateTime(2026, 7, 1))).Data!.LicenceNumber);
            Assert.Equal("TL/2027-28/0001", (await IssueAsync("app-3", new DateTime(2027, 4, 2))).Data!.LicenceNumber);

            // A number given by the host is kept; a used one is refused
            var own = await WithAsync(s => s.IssueAsync(new IssueLicenceRequest { ServiceCode = "TRADE", SubjectId = "app-4", HolderUserId = "u", LicenceNumber = "OLD/77" }, null));
            Assert.Equal("OLD/77", own.Data!.LicenceNumber);
            var taken = await WithAsync(s => s.IssueAsync(new IssueLicenceRequest { ServiceCode = "TRADE", SubjectId = "app-5", HolderUserId = "u", LicenceNumber = "OLD/77" }, null));
            Assert.Equal(LicensingErrorCode.Conflict, taken.ErrorCode);

            // A service without rules issues nothing
            var none = await WithAsync(s => s.IssueAsync(new IssueLicenceRequest { ServiceCode = "OTHER", SubjectId = "app-9", HolderUserId = "u" }, null));
            Assert.Equal(LicensingErrorCode.InvalidState, none.ErrorCode);
        }

        [Theory]
        [InlineData(null, false)]
        [InlineData("""{"data":{}}""", false)]
        [InlineData("""{"data":{"legacyCertificate":null}}""", false)]
        [InlineData("""{"data":{"legacyCertificate":[]}}""", false)]
        [InlineData("""{"data":{"legacyCertificate":"yes"}}""", false)]
        [InlineData("""{"data":{"legacyCertificate":[{}]}}""", false)]
        [InlineData("""{"data":{"legacyCertificate":[{"content":"  "}]}}""", false)]
        [InlineData("""{"data":{"legacyCertificate":[{"content":"https://example.com/fake.pdf"}]}}""", false)]
        [InlineData("""{"data":{"otherCertificate":[{"content":"/uploads/forms/old.pdf"}]}}""", false)]
        [InlineData("""{"data":{"legacyCertificate":[{"name":"old.pdf","content":"/uploads/forms/old.pdf"}]}}""", true)]
        [InlineData("""{"data":{"legacyCertificate":[{"name":"old.pdf","content":"/Files/Serve?path=%2Fuploads%2Fforms%2Fold.pdf"}]}}""", true)]
        [InlineData("""{"data":{"legacyCertificate":[{"name":"old.pdf","filePath":"/uploads/forms/old.pdf"}]}}""", true)]
        public async Task Only_the_configured_uploaded_file_marks_a_first_issuance_as_external_renewal(string? snapshot, bool expected)
        {
            await SetUpAsync(externalRenewalEvidenceField: "legacyCertificate");
            Assert.Equal("legacyCertificate", (await WithAsync(s => s.GetSettingsAsync("TRADE")))!.ExternalRenewalEvidenceField);

            var result = await WithAsync(s => s.IssueAsync(new IssueLicenceRequest
            {
                ServiceCode = "TRADE", SubjectId = "app-1", HolderUserId = "citizen1",
                IssuedOn = new DateTime(2026, 6, 1), SnapshotJson = snapshot
            }, "officer1"));

            Assert.True(result.Success, result.Message);
            var licence = result.Data!;
            Assert.Equal(expected, licence.IsExternalRenewal);
            Assert.Equal(LicenceStatus.Active, licence.Status);
            Assert.Null(licence.PreviousLicenceId);
            Assert.Equal(new DateTime(2027, 3, 31), licence.ValidTo);
            Assert.Equal(expected, (await WithAsync(s => s.GetAsync(licence.Id)))!.IsExternalRenewal);
            Assert.Equal(expected ? "Renewed (external)" : "Issued", Assert.Single(await WithAsync(s => s.GetHistoryAsync(licence.Id))).Kind);

            // Issuing again cannot accidentally reclassify the already issued licence.
            var retry = await IssueAsync("app-1", new DateTime(2026, 6, 2));
            Assert.Equal(licence.Id, retry.Data!.Id);
            Assert.Equal(expected, retry.Data.IsExternalRenewal);
        }

        [Fact]
        public async Task External_renewal_classification_is_opt_in_and_the_licence_can_be_renewed_normally()
        {
            const string snapshot = """{"data":{"legacyCertificate":[{"name":"old.pdf","content":"/uploads/forms/old.pdf"}]}}""";
            await SetUpAsync();
            Task<LicensingResult<LicenceDto>> IssueWithEvidence(string subjectId, DateTime issuedOn) => WithAsync(s => s.IssueAsync(new IssueLicenceRequest
            {
                ServiceCode = "TRADE", SubjectId = subjectId, HolderUserId = "citizen1", IssuedOn = issuedOn, SnapshotJson = snapshot
            }, "officer1"));

            var unconfigured = await IssueWithEvidence("app-1", new DateTime(2026, 6, 1));
            Assert.False(unconfigured.Data!.IsExternalRenewal);

            await SetUpAsync(externalRenewalEvidenceField: "legacyCertificate");
            var external = (await IssueWithEvidence("app-2", new DateTime(2026, 6, 1))).Data!;
            Assert.True(external.IsExternalRenewal);
            Assert.Equal(LicenceStatus.Active, external.Status);
            LicensingService.Today = () => new DateTime(2027, 3, 10);
            var current = (await WithAsync(s => s.GetAsync(external.Id)))!;
            Assert.Equal(LicenceRenewalState.RenewalOpen, current.Renewal.State);
            Assert.True(current.Renewal.CanRenew);
            Assert.True((await WithAsync(s => s.StartRenewalAsync(external.Id, "ren-1", "citizen1"))).Success);

            // A copied or freshly uploaded file in a real renewal must not make it an external one.
            var renewed = (await IssueWithEvidence("ren-1", new DateTime(2027, 3, 11))).Data!;
            Assert.False(renewed.IsExternalRenewal);
            Assert.Equal(external.Id, renewed.PreviousLicenceId);
            Assert.Equal(LicenceStatus.Active, renewed.Status);
            var old = (await WithAsync(s => s.GetAsync(external.Id)))!;
            Assert.Equal(LicenceStatus.Renewed, old.Status);
            Assert.Equal(renewed.Id, old.RenewedByLicenceId);
            Assert.True(old.IsExternalRenewal);
            var history = await WithAsync(s => s.GetHistoryAsync(renewed.Id));
            Assert.Equal(new[] { "Renewed (external)", "Renewed" }, history.Select(h => h.Kind).ToArray());
        }

        [Fact]
        public async Task A_renewal_continues_the_licence_and_replaces_it()
        {
            await SetUpAsync();
            var licence = (await IssueAsync("app-1", new DateTime(2026, 6, 1))).Data!;

            LicensingService.Today = () => new DateTime(2027, 1, 1);
            Assert.Equal(LicensingErrorCode.InvalidState, (await WithAsync(s => s.StartRenewalAsync(licence.Id, "ren-1", "citizen1"))).ErrorCode); // not open yet

            LicensingService.Today = () => new DateTime(2027, 4, 10);
            Assert.Equal(LicensingErrorCode.InvalidState, (await WithAsync(s => s.StartRenewalAsync(licence.Id, "ren-1", "someone-else"))).ErrorCode);
            var started = await WithAsync(s => s.StartRenewalAsync(licence.Id, "ren-1", "citizen1"));
            Assert.True(started.Success, started.Message);
            Assert.Equal((LicenceRenewalState.InGrace, true, 10), (started.Data!.State, started.Data.IsLate, started.Data.DaysLate));

            // One renewal at a time
            Assert.Equal(LicensingErrorCode.InvalidState, (await WithAsync(s => s.StartRenewalAsync(licence.Id, "ren-2", "citizen1"))).ErrorCode);
            Assert.Equal(licence.Id, (await WithAsync(s => s.GetRenewedByAsync("ren-1")))!.Id);

            var renewed = await IssueAsync("ren-1", new DateTime(2027, 4, 20));
            Assert.True(renewed.Success, renewed.Message);
            Assert.Equal((new DateTime(2027, 4, 1), new DateTime(2028, 3, 31), licence.Id), (renewed.Data!.ValidFrom, renewed.Data.ValidTo!.Value, renewed.Data.PreviousLicenceId!.Value));

            var old = (await WithAsync(s => s.GetAsync(licence.Id)))!;
            Assert.Equal((LicenceStatus.Renewed, renewed.Data.Id), (old.Status, old.RenewedByLicenceId!.Value));
            Assert.Equal(LicenceRenewalState.NotRenewable, old.Renewal.State);
            Assert.Equal(licence.Id, (await WithAsync(s => s.GetRenewedByAsync("ren-1")))!.Id);
        }

        [Fact]
        public async Task The_applications_list_finds_licences_by_application_and_by_renewal_application()
        {
            await SetUpAsync();
            var licence = (await IssueAsync("app-1", new DateTime(2026, 6, 1))).Data!;
            await IssueAsync("app-2", new DateTime(2026, 6, 1));
            LicensingService.Today = () => new DateTime(2027, 3, 1);
            Assert.True((await WithAsync(s => s.StartRenewalAsync(licence.Id, "ren-1", "citizen1"))).Success);

            var page = await WithAsync(s => s.ListAsync(new LicenceQuery { SubjectIds = new() { "ren-1", "other" } }));
            Assert.Equal(licence.Id, Assert.Single(page.Items).Id);
            page = await WithAsync(s => s.ListAsync(new LicenceQuery { SubjectIds = new() { "app-1", "app-2" } }));
            Assert.Equal(2, page.Total);
        }

        [Fact]
        public async Task A_renewal_applied_with_a_separate_renewal_form_is_recorded_under_the_licences_rules()
        {
            await SetUpAsync();
            var licence = (await IssueAsync("app-1", new DateTime(2026, 6, 1))).Data!;
            LicensingService.Today = () => new DateTime(2027, 3, 1);
            Assert.True((await WithAsync(s => s.StartRenewalAsync(licence.Id, "ren-1", "citizen1"))).Success);

            // The renewal form's application type has no licence rules of its own
            var renewed = await WithAsync(s => s.IssueAsync(new IssueLicenceRequest { ServiceCode = "TRADE-RENEWAL", SubjectId = "ren-1", HolderUserId = "citizen1" }, "officer1"));
            Assert.True(renewed.Success, renewed.Message);
            Assert.Equal(("TRADE", licence.Id, new DateTime(2028, 3, 31)), (renewed.Data!.ServiceCode, renewed.Data.PreviousLicenceId!.Value, renewed.Data.ValidTo!.Value));
        }

        [Theory]
        [InlineData(LicenceRenewalMode.SameForm, null, null, true)]
        [InlineData(LicenceRenewalMode.RenewalForm, null, null, false)]
        [InlineData(LicenceRenewalMode.RenewalForm, "not-a-guid", null, false)]
        [InlineData(LicenceRenewalMode.RenewalForm, "6f1c2a7e-3b0d-4c1e-9a52-0d7f2b8c4e11", null, true)]
        [InlineData(LicenceRenewalMode.PaymentOnly, null, " ", false)]
        [InlineData(LicenceRenewalMode.PaymentOnly, null, "renewal", true)]
        public async Task The_renewal_mode_needs_its_form_or_fee_purpose(LicenceRenewalMode mode, string? formId, string? purpose, bool saved)
        {
            var result = await WithAsync(s => s.SaveSettingsAsync(new LicenceSettingsDto
            {
                ServiceCode = "TRADE", Name = "Trade licence", NumberPattern = "TL/{seq}",
                ValidityKind = LicenceValidityKind.Duration, DurationValue = 1, DurationUnit = LicenceDurationUnit.Years,
                RenewalMode = mode, RenewalFormId = formId, RenewalFeePurpose = purpose
            }, "admin"));
            Assert.Equal(saved, result.Success);
            if (saved)
            {
                var back = (await WithAsync(s => s.GetSettingsAsync("TRADE")))!;
                Assert.Equal((mode, mode == LicenceRenewalMode.RenewalForm ? formId : null, mode == LicenceRenewalMode.PaymentOnly ? purpose : null),
                    (back.RenewalMode, back.RenewalFormId, back.RenewalFeePurpose));
            }
        }

        [Fact]
        public async Task A_withdrawn_renewal_lets_the_holder_start_again()
        {
            await SetUpAsync();
            var licence = (await IssueAsync("app-1", new DateTime(2026, 6, 1))).Data!;
            LicensingService.Today = () => new DateTime(2027, 3, 1);
            Assert.True((await WithAsync(s => s.StartRenewalAsync(licence.Id, "ren-1", "citizen1"))).Success);
            Assert.True((await WithAsync(s => s.CancelRenewalAsync("ren-1"))).Success);
            Assert.True((await WithAsync(s => s.StartRenewalAsync(licence.Id, "ren-2", "citizen1"))).Success);
        }

        [Fact]
        public async Task Reminders_go_out_once_per_reminder_day()
        {
            await SetUpAsync();
            var licence = (await IssueAsync("app-1", new DateTime(2026, 6, 1))).Data!; // expires 31 March 2027

            Assert.Empty(await WithAsync(s => s.GetDueRemindersAsync(new DateTime(2027, 2, 1))));

            var due = Assert.Single(await WithAsync(s => s.GetDueRemindersAsync(new DateTime(2027, 3, 5))));
            Assert.Equal((licence.Id, 30), (due.Licence.Id, due.DaysBefore));
            await WithAsync(async s => { await s.MarkRemindedAsync(licence.Id, 30); return true; });
            Assert.Empty(await WithAsync(s => s.GetDueRemindersAsync(new DateTime(2027, 3, 6))));

            // Missed days are caught up with the closest reminder only
            Assert.Equal(1, Assert.Single(await WithAsync(s => s.GetDueRemindersAsync(new DateTime(2027, 3, 30)))).DaysBefore);
        }

        [Fact]
        public async Task Settings_are_checked()
        {
            var bad = await WithAsync(s => s.SaveSettingsAsync(new LicenceSettingsDto { ServiceCode = "X", Name = "X", NumberPattern = "X/{year}" }, "admin"));
            Assert.Equal(LicensingErrorCode.Validation, bad.ErrorCode);
            var noEnd = await WithAsync(s => s.SaveSettingsAsync(new LicenceSettingsDto
            {
                ServiceCode = "X", Name = "X", ValidityKind = LicenceValidityKind.FixedDate, FixedEndMonth = 2, FixedEndDay = 30
            }, "admin"));
            Assert.Equal(LicensingErrorCode.Validation, noEnd.ErrorCode);
        }

        [Theory]
        [InlineData(LicenceIssueOn.FeePaid, null, null, false)]                                     // which fee?
        [InlineData(LicenceIssueOn.FeePaid, "Licence-Fee", null, true)]
        [InlineData(LicenceIssueOn.Completed, null, "~/Views/Certificates/_pvTradeLicence.cshtml", true)]
        [InlineData(LicenceIssueOn.FinalApproval, null, "~/Views/../appsettings.json", false)]        // not a view
        [InlineData(LicenceIssueOn.FinalApproval, null, "/etc/passwd", false)]
        public async Task The_issue_point_and_document_view_are_checked(LicenceIssueOn issueOn, string? feePurpose, string? view, bool saved)
        {
            var result = await WithAsync(s => s.SaveSettingsAsync(new LicenceSettingsDto
            {
                ServiceCode = "TRADE", Name = "Trade licence", IssueOn = issueOn, IssueFeePurpose = feePurpose, DocumentView = view,
                DocumentPageSize = "a4", DocumentLandscape = true, DocumentLabel = "Download trade licence"
            }, "admin"));
            Assert.Equal(saved, result.Success);
            if (saved)
            {
                Assert.Equal((feePurpose?.ToLowerInvariant(), view, "A4", true), (result.Data!.IssueFeePurpose, result.Data.DocumentView, result.Data.DocumentPageSize, result.Data.DocumentLandscape));
            }
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public async Task Whether_the_holder_may_download_it_is_kept(bool applicantCanDownload)
        {
            var created = await WithAsync(s => s.SaveSettingsAsync(new LicenceSettingsDto
            {
                ServiceCode = "TRADE", Name = "Trade licence", NumberPattern = "TL/{seq:4}", ApplicantCanDownload = applicantCanDownload
            }, "admin"));
            Assert.True(created.Success, created.Message);
            Assert.Equal(applicantCanDownload, (await WithAsync(s => s.GetSettingsAsync("TRADE")))!.ApplicantCanDownload);

            var changed = await WithAsync(s => s.SaveSettingsAsync(new LicenceSettingsDto
            {
                ServiceCode = "TRADE", Name = "Trade licence", NumberPattern = "TL/{seq:4}", ApplicantCanDownload = !applicantCanDownload
            }, "admin"));
            Assert.True(changed.Success, changed.Message);
            Assert.Equal(!applicantCanDownload, (await WithAsync(s => s.GetSettingsAsync("TRADE")))!.ApplicantCanDownload);
        }

        private Task<LicensingResult<LicenceSettingsDto>> AllowChangesAsync(bool whileDue = false, bool keepNumber = false) => WithAsync(s => s.SaveSettingsAsync(new LicenceSettingsDto
        {
            ServiceCode = "TRADE", Name = "Trade licence", NumberPattern = "TL/{fy}/{seq:4}",
            ValidityKind = LicenceValidityKind.FixedDate, FixedEndMonth = 3, FixedEndDay = 31, ShortPeriodDays = 30,
            RenewalOpensDaysBefore = 60, GraceDays = 30, RenewalNumbering = keepNumber ? LicenceNumbering.Keep : LicenceNumbering.New, RenewalEditableFields = "mobile, purposes",
            AmendmentsAllowed = true, AmendmentFields = "address ,purposes", AmendmentWhileRenewalDue = whileDue
        }, "admin"));

        [Fact]
        public async Task A_change_request_becomes_a_new_version_with_the_same_number_and_validity()
        {
            var settings = await AllowChangesAsync();
            Assert.True(settings.Success, settings.Message);
            Assert.Equal(("address,purposes", "mobile,purposes"), (settings.Data!.AmendmentFields, settings.Data.RenewalEditableFields));
            var licence = (await IssueAsync("app-1", new DateTime(2026, 6, 1))).Data!;
            LicensingService.Today = () => new DateTime(2026, 11, 27);

            Assert.Equal(LicensingErrorCode.InvalidState, (await WithAsync(s => s.StartAmendmentAsync(licence.Id, "chg-1", "someone-else"))).ErrorCode);
            var started = await WithAsync(s => s.StartAmendmentAsync(licence.Id, "chg-1", "citizen1"));
            Assert.True(started.Success, started.Message);
            Assert.Equal("chg-1", started.Data!.AmendmentSubjectId);
            Assert.Equal(LicensingErrorCode.InvalidState, (await WithAsync(s => s.StartAmendmentAsync(licence.Id, "chg-2", "citizen1"))).ErrorCode); // one at a time
            Assert.Equal(licence.Id, (await WithAsync(s => s.GetAmendedByAsync("chg-1")))!.Id);
            Assert.Null(await WithAsync(s => s.GetRenewedByAsync("chg-1")));

            var changed = await IssueAsync("chg-1", new DateTime(2026, 12, 1));
            Assert.True(changed.Success, changed.Message);
            Assert.Equal((licence.LicenceNumber, 2, licence.ValidFrom, licence.ValidTo), (changed.Data!.LicenceNumber, changed.Data.Version, changed.Data.ValidFrom, changed.Data.ValidTo));
            var old = (await WithAsync(s => s.GetAsync(licence.Id)))!;
            Assert.Equal((LicenceStatus.Superseded, changed.Data.Id, (string?)null), (old.Status, old.AmendedByLicenceId!.Value, old.AmendmentSubjectId));

            // A rejected change request frees the licence for another
            Assert.True((await WithAsync(s => s.StartAmendmentAsync(changed.Data.Id, "chg-3", "citizen1"))).Success);
            Assert.True((await WithAsync(s => s.CancelRenewalAsync("chg-3"))).Success);
            Assert.Null((await WithAsync(s => s.GetAsync(changed.Data.Id)))!.AmendmentSubjectId);
        }

        [Fact]
        public async Task A_change_waits_for_the_renewal_while_it_is_due_unless_allowed()
        {
            await AllowChangesAsync();
            var licence = (await IssueAsync("app-1", new DateTime(2026, 6, 1))).Data!;
            LicensingService.Today = () => new DateTime(2027, 3, 1);
            var refused = await WithAsync(s => s.StartAmendmentAsync(licence.Id, "chg-1", "citizen1"));
            Assert.Equal(LicensingErrorCode.InvalidState, refused.ErrorCode);
            Assert.Contains("renew", refused.Message);

            await AllowChangesAsync(whileDue: true);
            Assert.True((await WithAsync(s => s.StartAmendmentAsync(licence.Id, "chg-1", "citizen1"))).Success);
        }

        [Fact]
        public async Task A_renewal_can_keep_the_number_and_an_earlier_number_can_be_given()
        {
            await AllowChangesAsync(keepNumber: true);
            var licence = (await IssueAsync("app-1", new DateTime(2026, 6, 1))).Data!;
            LicensingService.Today = () => new DateTime(2027, 3, 20);
            Assert.True((await WithAsync(s => s.StartRenewalAsync(licence.Id, "ren-1", "citizen1"))).Success);
            var renewed = (await IssueAsync("ren-1", new DateTime(2027, 3, 25))).Data!;
            Assert.Equal((licence.LicenceNumber, 2, new DateTime(2028, 3, 31)), (renewed.LicenceNumber, renewed.Version, renewed.ValidTo!.Value));

            // A licence issued before this system keeps its number; a number in use is refused
            var earlier = await WithAsync(s => s.IssueAsync(new IssueLicenceRequest { ServiceCode = "TRADE", SubjectId = "old-1", HolderUserId = "citizen2", LicenceNumber = "UDD/TL/2019/0042" }, "officer1"));
            Assert.Equal(("UDD/TL/2019/0042", 1), (earlier.Data!.LicenceNumber, earlier.Data.Version));
            var taken = await WithAsync(s => s.IssueAsync(new IssueLicenceRequest { ServiceCode = "TRADE", SubjectId = "old-2", HolderUserId = "citizen3", LicenceNumber = "UDD/TL/2019/0042" }, "officer1"));
            Assert.Equal(LicensingErrorCode.Conflict, taken.ErrorCode);
        }

        [Fact]
        public async Task A_number_finds_its_latest_version()
        {
            await AllowChangesAsync();
            var licence = (await IssueAsync("app-1", new DateTime(2026, 6, 1))).Data!;
            LicensingService.Today = () => new DateTime(2026, 11, 27);
            Assert.True((await WithAsync(s => s.StartAmendmentAsync(licence.Id, "chg-1", "citizen1"))).Success);
            var changed = (await IssueAsync("chg-1", new DateTime(2026, 12, 1))).Data!;

            var found = await WithAsync(s => s.GetByNumberAsync(" " + licence.LicenceNumber + " "));
            Assert.Equal((changed.Id, 2), (found!.Id, found.Version));
            Assert.Null(await WithAsync(s => s.GetByNumberAsync("NO/SUCH/1")));
        }

        [Fact]
        public async Task The_printed_details_are_kept_with_the_licence()
        {
            await SetUpAsync();
            var issued = await WithAsync(s => s.IssueAsync(new IssueLicenceRequest
            {
                ServiceCode = "TRADE", SubjectId = "app-9", HolderUserId = "citizen1", SnapshotJson = "{\"data\":{\"tradeName\":\"Gangtok Stores\"}}"
            }, "officer1"));
            Assert.True(issued.Success, issued.Message);
            Assert.Contains("Gangtok Stores", await WithAsync(s => s.GetSnapshotAsync(issued.Data!.Id)));

            // Issuing again keeps the first snapshot
            await WithAsync(s => s.IssueAsync(new IssueLicenceRequest { ServiceCode = "TRADE", SubjectId = "app-9", HolderUserId = "citizen1", SnapshotJson = "{}" }, "officer1"));
            Assert.Contains("Gangtok Stores", await WithAsync(s => s.GetSnapshotAsync(issued.Data!.Id)));
        }
    }
}
