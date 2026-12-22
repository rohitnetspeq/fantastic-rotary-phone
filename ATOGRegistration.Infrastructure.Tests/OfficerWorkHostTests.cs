using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using ATOGRegistration.Domain.Entities;
using ATOGRegistration.Infrastructure.Data;
using ATOGRegistration.Infrastructure.Services;
using ATOGRegistration.Infrastructure.Services.Workflow;
using ATOGRegistration.Licensing.Interfaces;
using ATOGRegistration.Licensing.Models.Dtos;
using ATOGRegistration.Workflow.Interfaces.Adapters;
using ATOGRegistration.Workflow.Models.Dtos.Graph;
using System.Reflection;
using System.Text.Json;

namespace ATOGRegistration.Infrastructure.Tests
{
    /// <summary>The host's side of officer work: suggested answers of officer forms, and edits after the end kept to their questions.</summary>
    public class OfficerWorkHostTests
    {
        /// <summary>A licensing service that answers the few calls suggestions make.</summary>
        public class LicensingStub : DispatchProxy
        {
            public LicenceDto? Renewed { get; set; }
            public string? Snapshot { get; set; }

            protected override object? Invoke(MethodInfo? method, object?[]? args) => method!.Name switch
            {
                nameof(ILicensingService.GetRenewedByAsync) => Task.FromResult(Renewed),
                nameof(ILicensingService.GetAmendedByAsync) => Task.FromResult<LicenceDto?>(null),
                nameof(ILicensingService.GetSettingsAsync) => Task.FromResult<LicenceSettingsDto?>(new LicenceSettingsDto { GraceDays = 30 }),
                nameof(ILicensingService.GetSnapshotAsync) => Task.FromResult(Snapshot),
                _ => throw new NotSupportedException(method.Name)
            };
        }

        private static (WorkflowFieldSuggestions Service, LicensingStub Licensing) Create(ApplicationDbContext db)
        {
            var licensing = DispatchProxy.Create<ILicensingService, LicensingStub>();
            var stub = (LicensingStub)(object)licensing;
            return (new WorkflowFieldSuggestions(db, licensing, NullLogger<WorkflowFieldSuggestions>.Instance), stub);
        }

        private static ApplicationDbContext Db()
        {
            var db = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
            db.utblFormBuilderFormSubmissions.Add(new utblFormBuilderFormSubmission
            {
                ApplicationId = "r1", FormDefinitionId = "trade", DataJson = """{ "area": 12, "category": "Shop" }""", SubmittedById = "u1"
            });
            db.utblFormBuilderFormDefinitions.Add(new utblFormBuilderFormDefinition { Id = "f-insp", Name = "Site Inspection", SchemaJson = "{}", CreatedById = "u1" });
            db.SaveChanges();
            return db;
        }

        [Fact]
        public async Task Suggestions_read_the_answers_the_reports_and_the_renewed_licence()
        {
            using var db = Db();
            var (service, licensing) = Create(db);
            licensing.Renewed = new LicenceDto
            {
                Id = Guid.NewGuid(), ServiceCode = "TRADE", LicenceNumber = "TL/7", ValidTo = DateTime.Today.AddDays(-40), Version = 2,
                Renewal = new RenewalStatusDto { DaysLate = 40 }
            };
            licensing.Snapshot = """{ "data": { "area": 10 } }""";

            using var report = JsonDocument.Parse("""{ "rooms": 4 }""");
            var values = await service.SuggestAsync(new WorkflowSuggestionContext
            {
                SubjectId = "r1",
                FormId = "assessment",
                Reports = new Dictionary<string, JsonElement> { ["f-insp"] = report.RootElement.Clone() },
                Suggestions = new List<FieldSuggestion>
                {
                    new() { Field = "fee", Formula = "data.area * 100" },
                    new() { Field = "rooms", Formula = "reports.site_inspection.rooms * 2" },
                    new() { Field = "late", Formula = "renewal.afterGrace ? 2000 + (renewal.daysLate - renewal.graceDays) * 10 : 2000" },
                    new() { Field = "grown", Formula = "data.area - licence.data.area" },
                    new() { Field = "number", Formula = "licence.number" },
                    new() { Field = "broken", Formula = "data.area *" }
                }
            });

            Assert.Equal(1200, values["fee"]!.GetValue<long>());
            Assert.Equal(8, values["rooms"]!.GetValue<long>()); // the report form by its name
            Assert.Equal(2100, values["late"]!.GetValue<long>()); // 10 days after the 30-day grace period
            Assert.Equal(2, values["grown"]!.GetValue<long>());
            Assert.Equal("TL/7", values["number"]!.GetValue<string>());
            Assert.False(values.ContainsKey("broken"));
        }

        [Fact]
        public void An_edit_keeps_every_answer_outside_its_questions()
        {
            var saved = """{ "name": "Karma", "liaisonOfficer": "Pema", "members": 4 }""";
            var posted = new Dictionary<string, object>
            {
                ["name"] = "Changed", ["liaisonOfficer"] = "Dorjee", ["extra"] = "added"
            };
            FormSubmissionService.KeepAnswers(posted, saved, new HashSet<string> { "liaisonOfficer" });

            Assert.Equal("Dorjee", posted["liaisonOfficer"]);
            Assert.Equal("Karma", posted["name"].ToString());
            Assert.Equal("4", posted["members"].ToString()); // removed on the page: put back
            Assert.False(posted.ContainsKey("extra"));
        }
    }
}
