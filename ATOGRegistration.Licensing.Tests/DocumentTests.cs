using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ATOGRegistration.Licensing.Data;
using ATOGRegistration.Licensing.Interfaces;
using ATOGRegistration.Licensing.Models.Dtos;
using ATOGRegistration.Licensing.Models.Enums;
using ATOGRegistration.Licensing.Services;
using System.Text.Json.Nodes;

namespace ATOGRegistration.Licensing.Tests
{
    /// <summary>Templates designed without code: values, conditions, rows, filters, errors.</summary>
    public class DocumentTemplateEngineTests
    {
        private const string Snapshot = """
            {
              "applicationNumber": "EC/2026/0042", "applicationType": "EC", "applicantName": "Karma <Bhutia> & Sons", "submittedOn": "2026-11-20T09:30:00",
              "data": {
                "certificateType": "NEC", "remarks": "", "photo": [ { "name": "me.png", "content": "/uploads/forms/me.png" } ],
                "plots": [ { "plotNo": "101", "area": 1.5 }, { "plotNo": "102", "area": 2.25 } ]
              },
              "reports": { "9b1c-form": { "rate": 1200, "total": 123456.5 } },
              "reportTitles": { "9b1c-form": "Valuation Report" },
              "approvals": [ { "step": "hs", "action": "Forward", "by": "Head Surveyor", "on": "2026-11-21T10:00:00" },
                             { "step": "ro", "action": "Approve", "by": "Revenue Officer", "on": "2026-11-22T11:00:00" } ],
              "fees": [ { "purpose": "application", "amount": 100 }, { "purpose": "valuation", "amount": 250.5 } ]
            }
            """;

        private static readonly DocumentHeader Licence = new("EC/2026-27/00001", "Encumbrance Certificate", new DateTime(2026, 11, 22, 11, 0, 0),
            new DateTime(2026, 11, 22), new DateTime(2027, 3, 31), "Active", true);

        private static RenderedTemplate Render(string body) =>
            DocumentTemplateEngine.Parse(body).Render(DocumentModel.Build(Snapshot, Licence, null));

        [Fact]
        public void Values_are_printed_encoded()
        {
            Assert.Equal("Karma &lt;Bhutia&gt; &amp; Sons / EC/2026-27/00001 / 31 Mar 2027",
                Render("{{ application.applicant_name }} / {{ licence.number }} / {{ document.valid_to | day }}").Html);
            Assert.Equal("Line one<br />Line &lt;two&gt;", DocumentTemplateEngine.Parse("{{ text | newline_to_br }}")
                .Render(new JsonObject { ["text"] = "Line one\nLine <two>" }).Html);
        }

        [Fact]
        public void Conditions_choose_the_wording()
        {
            const string body = "{% if data.certificateType == \"nec\" %}Non-Encumbrance{% elsif data.certificateType == \"EC\" %}Encumbrance{% else %}?{% endif %}"
                + "|{% unless data.remarks %}no remarks{% endunless %}"
                + "|{% if fees_total > 300 and data.plots.size == 2 %}big{% endif %}"
                + "|{% if data.plots contains \"x\" or application.type contains \"E\" %}contains{% endif %}";
            Assert.Equal("Non-Encumbrance|no remarks|big|contains", Render(body).Html);
        }

        [Fact]
        public void Rows_totals_and_amounts_in_words()
        {
            const string body = "{% for plot in data.plots %}{{ forloop.index }}:{{ plot.plotNo }}={{ plot.area }}{% unless forloop.last %}, {% endunless %}{% endfor %}"
                + "|{% assign area = data.plots | sum: \"area\" %}{{ area }}"
                + "|{{ reports.valuation_report.total | money }}|{{ reports.valuation_report.total | rupees_in_words }}"
                + "|{{ reports[\"9b1c-form\"].rate | times: 2 }}|{{ last_approval.by }}|{{ data.missing | default: \"—\" }}"
                + "|{% for x in data.none %}x{% else %}empty{% endfor %}";
            Assert.Equal("1:101=1.5, 2:102=2.25|3.75|₹1,23,456.50|Rupees One Lakh Twenty Three Thousand Four Hundred Fifty Six and Fifty Paise Only|2400|Revenue Officer|—|empty",
                Render(body).Html);
        }

        [Fact]
        public void Dates_print_as_days_and_financial_years()
        {
            Assert.Equal("20 Nov 2026|2026-27|20/11/2026|27 Nov 2026",
                Render("{{ application.submitted_on | day }}|{{ licence.issued_on | fy }}|{{ application.submitted_on | date: \"dd/MM/yyyy\" }}|{{ application.submitted_on | add_days: 7 | day }}").Html);
        }

        [Fact]
        public void Images_and_the_qr_code_are_left_for_the_host()
        {
            var rendered = Render("<img src=\"{{ data.photo | image }}\"><img src=\"{{ data.nothing | image }}\"><img src=\"{{ qr_image }}\">");
            Assert.Equal(new[] { "/uploads/forms/me.png" }, rendered.ImagePaths);
            Assert.Equal($"<img src=\"{RenderedTemplate.ImagePlaceholder(0)}\"><img src=\"{RenderedTemplate.ImagePlaceholder(-1)}\"><img src=\"{DocumentModel.QrPlaceholder}\">", rendered.Html);
        }

        [Fact]
        public void The_final_approvers_signature_and_stamp_are_printed_where_the_template_puts_them()
        {
            const string body = "{% if final_approval.signature %}<img src=\"{{ final_approval.signature }}\">{% endif %}{% if final_approval.stamp %}stamp{% endif %}|{{ final_approval.by }}";
            const string snapshot = """
                { "approvals": [ { "by": "Clerk", "byId": "u2", "on": "2026-11-23T09:00:00" } ],
                  "finalApproval": { "by": "Revenue Officer", "byId": "u1", "on": "2026-11-22T11:00:00" } }
                """;
            var model = DocumentModel.Build(snapshot, Licence, null);
            Assert.Equal("|Revenue Officer", DocumentTemplateEngine.Parse(body).Render(model).Html);
            DocumentModel.SetSignature(model, "data:image/png;base64,iVB+/w==", null);
            Assert.Equal("<img src=\"data:image/png;base64,iVB+/w==\">|Revenue Officer", DocumentTemplateEngine.Parse(body).Render(model).Html);

            Assert.Equal(("u1", new DateTime(2026, 11, 22, 11, 0, 0)), DocumentModel.FinalApprover(snapshot));
            Assert.Null(DocumentModel.FinalApprover(Snapshot)); // recorded before final approvers were kept
        }

        [Theory]
        [InlineData("{% if data.x %}open", "Line 1: '{% if %}' is not closed with '{% endif %}'.")]
        [InlineData("\n{{ data.x | shout }}", "Line 2: Unknown filter 'shout'")]
        [InlineData("{% if data.x = 1 %}{% endif %}", "Line 1: Compare with '==', not '='.")]
        [InlineData("{{ data.x ", "Line 1: '{{' is not closed with '}}'.")]
        [InlineData("{% endfor %}", "Line 1: '{% endfor %}' has no opening tag.")]
        [InlineData("{% include 'x' %}", "Line 1: Unknown tag '{% include %}'")]
        public void Mistakes_are_reported_with_the_line(string body, string message) =>
            Assert.StartsWith(message, DocumentTemplateEngine.Validate(body));

        [Theory]
        [InlineData(0, "Zero")]
        [InlineData(15, "Fifteen")]
        [InlineData(1005, "One Thousand Five")]
        [InlineData(10000000, "One Crore")]
        [InlineData(254036789, "Twenty Five Crore Forty Lakh Thirty Six Thousand Seven Hundred Eighty Nine")]
        public void Numbers_in_words_are_Indian(long number, string words) =>
            Assert.Equal(words, NumberWords.Indian(number));

        [Fact]
        public void Rules_read_answers_reports_and_the_application()
        {
            var model = DocumentModel.Build(Snapshot, null, null);
            Assert.True(DocumentModel.Holds(new DocumentRule { Field = "certificateType", Values = { "EC", "nec" } }, model));
            Assert.True(DocumentModel.Holds(new DocumentRule { Field = "data.certificateType", Values = { "EC" }, Not = true }, model));
            Assert.True(DocumentModel.Holds(new DocumentRule { Field = "reports.valuation_report.rate", Values = { "1200" } }, model));
            Assert.True(DocumentModel.Holds(new DocumentRule { Field = "application.type", Values = { "ec" } }, model));
            Assert.False(DocumentModel.Holds(new DocumentRule { Field = "remarks" }, model)); // answered at all
            Assert.True(DocumentModel.Holds(null, model));
        }

        [Fact]
        public void Label_prints_the_choice_text_kept_beside_the_answer()
        {
            const string snapshot = """
                {
                  "data": { "district": "10", "gender": "M", "remarks": "x", "plots": [ { "landType": "A" }, { "landType": "B" } ] },
                  "labels": { "district": "Namchi", "gender": "Male", "plots": [ { "landType": "Agricultural" }, { "landType": "Barren" } ] },
                  "reports": { "f1": { "use": "R" } }, "reportTitles": { "f1": "Site Report" }, "reportLabels": { "f1": { "use": "Residential" } }
                }
                """;
            var model = DocumentModel.Build(snapshot, Licence, null);
            string Html(string body) => DocumentTemplateEngine.Parse(body).Render(model).Html;

            Assert.Equal("Namchi / 10 / Male", Html("{{ data.district | label }} / {{ data.district }} / {{ data.gender | label | default: \"-\" }}"));
            Assert.Equal("Agricultural,Barren", Html("{% for p in data.plots %}{{ p.landType | label }}{% unless forloop.last %},{% endunless %}{% endfor %}"));
            Assert.Equal("Residential", Html("{{ reports.site_report.use | label }}"));
            // No text kept (a text question, an older snapshot): the answer itself; conditions still read values
            Assert.Equal("x|yes", Html("{{ data.remarks | label }}|{% if data.gender == \"M\" and data.gender | label == \"male\" %}yes{% endif %}"));
            Assert.Equal("NEC", Render("{{ data.certificateType | label }}").Html);
        }
    }

    /// <summary>Documents besides the licence, designed templates, and variants of the licence by an answer.</summary>
    public sealed class DocumentIssuingServiceTests : IDisposable
    {
        private readonly SqliteConnection _connection = new("DataSource=:memory:");
        private readonly ServiceProvider _provider;

        public DocumentIssuingServiceTests()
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

        private async Task<T> WithAsync<T>(Func<IDocumentIssuingService, ILicensingService, Task<T>> action)
        {
            using var scope = _provider.CreateScope();
            return await action(scope.ServiceProvider.GetRequiredService<IDocumentIssuingService>(), scope.ServiceProvider.GetRequiredService<ILicensingService>());
        }

        private static string Data(string json) => "{ \"applicantName\": \"Karma\", \"data\": " + json + " }";

        private Task TemplateAsync(string code) => WithAsync(async (d, _) =>
        {
            var saved = await d.SaveTemplateAsync(new DocumentTemplateDto { Code = code, Name = code, Body = "<h1>{{ document.name }}</h1>" }, "admin");
            Assert.True(saved.Success, saved.Message);
            return saved;
        });

        private Task<LicensingResult<LicenceDto>> IssueLicenceAsync(string subjectId, string snapshot) =>
            WithAsync((_, l) => l.IssueAsync(new IssueLicenceRequest { ServiceCode = "MINE", SubjectId = subjectId, HolderUserId = "citizen1", IssuedOn = DateTime.Today, SnapshotJson = snapshot }, "officer1"));

        private Task<LicensingResult<IReadOnlyList<IssuedDocumentDto>>> IssueAsync(string subjectId, string snapshot, LicenceIssueOn moment, string? actionKey = null) =>
            WithAsync((d, _) => d.IssueDueAsync(new IssueDocumentsRequest
            {
                ServiceCode = "MINE", SubjectId = subjectId, SubjectNumber = "APP-" + subjectId, HolderUserId = "citizen1",
                Moments = { moment }, ActionKey = actionKey, IssuedOn = DateTime.Today, SnapshotJson = snapshot
            }, "officer1"));

        [Fact]
        public async Task Templates_are_checked_before_they_are_saved()
        {
            await TemplateAsync("ec");
            var problems = await WithAsync(async (d, _) => new[]
            {
                (await d.SaveTemplateAsync(new DocumentTemplateDto { Code = "x", Name = "X", Body = "<p onclick=\"steal()\">hi</p>" }, "admin")).Message,
                (await d.SaveTemplateAsync(new DocumentTemplateDto { Code = "x", Name = "X", Body = "<script>alert(1)</script>" }, "admin")).Message,
                (await d.SaveTemplateAsync(new DocumentTemplateDto { Code = "x", Name = "X", Body = "{% for r in data.rows %}" }, "admin")).Message,
                (await d.SaveTemplateAsync(new DocumentTemplateDto { Code = "Bad Code", Name = "X", Body = "x" }, "admin")).Message,
                (await d.SaveTemplateAsync(new DocumentTemplateDto { Code = "ec", Name = "Again", Body = "x" }, "admin")).Message
            });
            Assert.Contains("scripts, frames or event handlers", problems[0]);
            Assert.Contains("scripts, frames or event handlers", problems[1]);
            Assert.Contains("is not closed", problems[2]);
            Assert.Contains("lower case letters", problems[3]);
            Assert.Contains("exists already", problems[4]);
        }

        [Fact]
        public async Task Details_edited_after_approval_reach_what_is_still_in_force()
        {
            await WithAsync((_, l) => l.SaveSettingsAsync(new LicenceSettingsDto { ServiceCode = "MINE", Name = "Expedition permit", NumberPattern = "EP/{seq:3}" }, "admin"));
            var permit = (await IssueLicenceAsync("a1", Data("{ \"liaisonOfficer\": \"Pema\" }"))).Data!;
            var other = (await IssueLicenceAsync("a2", Data("{ \"liaisonOfficer\": \"Sonam\" }"))).Data!;
            await WithAsync((_, l) => l.RevokeAsync(other.Id, "Cancelled", "officer1"));

            var edited = Data("{ \"liaisonOfficer\": \"Dorjee\" }");
            Assert.Equal(1, await WithAsync((_, l) => l.RefreshSnapshotAsync("a1", edited)));
            Assert.Equal(0, await WithAsync((_, l) => l.RefreshSnapshotAsync("a2", edited))); // revoked: kept as it was
            Assert.Contains("Dorjee", await WithAsync((_, l) => l.GetSnapshotAsync(permit.Id)));
            Assert.Equal(permit.LicenceNumber, (await WithAsync((_, l) => l.GetAsync(permit.Id)))!.LicenceNumber);
        }

        [Fact]
        public async Task The_licence_takes_its_title_and_template_from_an_answer()
        {
            await TemplateAsync("ec");
            await TemplateAsync("nec");
            var saved = await WithAsync((_, l) => l.SaveSettingsAsync(new LicenceSettingsDto
            {
                ServiceCode = "MINE", Name = "Encumbrance Certificate", NumberPattern = "EC/{seq:3}", TemplateCode = "ec",
                Variants = { new DocumentVariant { Field = "certificateType", Values = { "NEC" }, Name = "Non-Encumbrance Certificate", TemplateCode = "nec" } }
            }, "admin"));
            Assert.True(saved.Success, saved.Message);

            var nec = (await IssueLicenceAsync("a1", Data("{ \"certificateType\": \"NEC\" }"))).Data!;
            var ec = (await IssueLicenceAsync("a2", Data("{ \"certificateType\": \"EC\" }"))).Data!;
            Assert.Equal(("Non-Encumbrance Certificate", "nec"), (nec.Name, nec.TemplateCode));
            Assert.Equal(("Encumbrance Certificate", "ec"), (ec.Name, ec.TemplateCode));

            // A variant needs a template that exists
            var bad = await WithAsync((_, l) => l.SaveSettingsAsync(new LicenceSettingsDto
            {
                ServiceCode = "MINE", Name = "EC", NumberPattern = "EC/{seq:3}", Id = saved.Data!.Id,
                Variants = { new DocumentVariant { Field = "certificateType", Values = { "NEC" }, TemplateCode = "missing" } }
            }, "admin"));
            Assert.Contains("no template with the code missing", bad.Message);
        }

        [Fact]
        public async Task An_application_issues_several_documents_each_at_its_moment()
        {
            await WithAsync((_, l) => l.SaveSettingsAsync(new LicenceSettingsDto
            {
                ServiceCode = "MINE", Name = "Mining licence", NumberPattern = "ML/{seq:3}",
                ValidityKind = LicenceValidityKind.Duration, DurationValue = 1, DurationUnit = LicenceDurationUnit.Years
            }, "admin"));
            var types = new[]
            {
                new DocumentTypeDto { ServiceCode = "MINE", Key = "id-card", Name = "Identity card", IssueOn = LicenceIssueOn.WithLicence,
                    Numbering = DocumentNumbering.LicenceNumber, ValidityKind = LicenceValidityKind.SameAsLicence },
                new DocumentTypeDto { ServiceCode = "MINE", Key = "transit", Name = "Transit permit", IssueOn = LicenceIssueOn.Action, IssueActionKey = "issuePermit",
                    Condition = new DocumentRule { Field = "needsPermit", Values = { "Yes" } },
                    Numbering = DocumentNumbering.Own, NumberPattern = "TP/{seq:3}", ValidityKind = LicenceValidityKind.Duration, DurationValue = 7, DurationUnit = LicenceDurationUnit.Days },
                new DocumentTypeDto { ServiceCode = "MINE", Key = "sheet", Name = "Approval sheet", IssueOn = LicenceIssueOn.FinalApproval,
                    Numbering = DocumentNumbering.None, ValidityKind = LicenceValidityKind.None, ApplicantCanDownload = false }
            };
            foreach (var type in types)
            {
                var saved = await WithAsync((d, _) => d.SaveDocumentTypeAsync(type, "admin"));
                Assert.True(saved.Success, saved.Message);
            }

            var yes = Data("{ \"needsPermit\": \"Yes\" }");
            var licence = (await IssueLicenceAsync("a1", yes)).Data!;
            var withLicence = (await IssueAsync("a1", yes, LicenceIssueOn.WithLicence)).Data!;
            var card = Assert.Single(withLicence);
            Assert.Equal(("Identity card", licence.LicenceNumber, licence.ValidTo, licence.Id), (card.Title, card.Number, card.ValidTo, card.LicenceId));

            // Another button issues nothing; the permit's button issues it once, with its own number and 7 days
            Assert.Empty((await IssueAsync("a1", yes, LicenceIssueOn.Action, "approve")).Data!);
            var permit = Assert.Single((await IssueAsync("a1", yes, LicenceIssueOn.Action, "issuePermit")).Data!);
            Assert.Equal(("TP/001", DateTime.Today.AddDays(6)), (permit.Number, permit.ValidTo));
            Assert.Empty((await IssueAsync("a1", yes, LicenceIssueOn.Action, "issuePermit")).Data!);

            // Not needed: no permit
            Assert.Empty((await IssueAsync("a2", Data("{ \"needsPermit\": \"No\" }"), LicenceIssueOn.Action, "issuePermit")).Data!);

            var sheet = Assert.Single((await IssueAsync("a1", yes, LicenceIssueOn.FinalApproval)).Data!);
            Assert.False(sheet.ApplicantCanDownload); // saved unticked, not the column's default
            Assert.Null(sheet.Number);
            Assert.False(sheet.ApplicantCanDownload);

            var all = await WithAsync((d, _) => d.ListForSubjectsAsync(new[] { "a1" }));
            Assert.Equal(3, all.Count);

            // Verified by its own number; a document with the licence's number is verified as the licence
            Assert.Equal("Transit permit", (await WithAsync((d, _) => d.GetByNumberAsync("TP/001")))!.Title);
            Assert.Null(await WithAsync((d, _) => d.GetByNumberAsync(licence.LicenceNumber)));

            // A document can be revoked on its own; revoking the licence voids every document of the application
            Assert.True((await WithAsync((d, _) => d.RevokeAsync(sheet.Id, "Issued in error", "admin"))).Success);
            Assert.True((await WithAsync((d, _) => d.GetDocumentAsync(permit.Id)))!.IsValid);
            await WithAsync((_, l) => l.RevokeAsync(licence.Id, "Lease cancelled", "admin"));
            Assert.False((await WithAsync((d, _) => d.GetDocumentAsync(card.Id)))!.IsValid);
            Assert.False((await WithAsync((d, _) => d.GetDocumentAsync(permit.Id)))!.IsValid);
        }

        [Fact]
        public async Task A_document_using_the_licence_goes_with_the_licence()
        {
            var problem = await WithAsync((d, _) => d.SaveDocumentTypeAsync(new DocumentTypeDto
            {
                ServiceCode = "MINE", Key = "card", Name = "Card", IssueOn = LicenceIssueOn.FinalApproval,
                Numbering = DocumentNumbering.LicenceNumber, ValidityKind = LicenceValidityKind.None
            }, "admin"));
            Assert.Contains("issued with the licence", problem.Message);
        }
    }
}
