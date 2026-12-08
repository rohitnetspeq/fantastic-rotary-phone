using ATOGRegistration.Infrastructure.Services.Workflow;
using ATOGRegistration.Workflow.Interfaces.Adapters;
using ATOGRegistration.Workflow.Models.Dtos.Notifications;
using System.Text.Json.Nodes;

namespace ATOGRegistration.Infrastructure.Tests
{
    /// <summary>Configured outside systems: checks (e.g. land records) and SMS texts of notifications.</summary>
    public class IntegrationAdapterTests
    {
        private static readonly ExternalCheckOptions LandRecords = new()
        {
            Name = "Land records",
            Url = "https://land.example.gov.in/api/parcha?khatian={data.khatianNo}&plot={data.plot.no}&key={apiKey}",
            ApiKey = "k 1",
            Headers = { ["X-App"] = "{subject.number}" },
            RecordPath = "data.records",
            Fields = { ["owner"] = "ownerName", ["area"] = "plot.area" },
            SuccessField = "status",
            SuccessValue = "SUCCESS",
            NotFoundMessage = "No such khatian."
        };

        [Fact]
        public void A_check_asks_with_the_answers_and_keeps_the_values_it_names()
        {
            var data = JsonNode.Parse("""{ "khatianNo": "12/A", "plot": { "no": 7 } }""")!.AsObject();
            using var request = ConfiguredExternalChecks.Build(LandRecords, data, new WorkflowExternalCheckContext { SubjectId = "s1", SubjectNumber = "APP-9" });
            Assert.Equal("https://land.example.gov.in/api/parcha?khatian=12%2FA&plot=7&key=k%201", request.RequestUri!.AbsoluteUri);
            Assert.Equal("APP-9", request.Headers.GetValues("X-App").Single());

            var found = ConfiguredExternalChecks.Read(LandRecords, """{ "status": "SUCCESS", "data": { "records": [ { "ownerName": "Pema", "plot": { "area": 1.25 } } ] } }""");
            Assert.True(found.Ok);
            Assert.Equal(("Pema", 1.25m), (found.Values["owner"]!.GetValue<string>(), found.Values["area"]!.GetValue<decimal>()));

            Assert.Equal("No such khatian.", ConfiguredExternalChecks.Read(LandRecords, """{ "status": "NOT_FOUND" }""").Message);
            Assert.False(ConfiguredExternalChecks.Read(LandRecords, """{ "status": "SUCCESS", "data": { "records": [] } }""").Ok);
            Assert.False(ConfiguredExternalChecks.Read(LandRecords, "not json").Ok);
        }

        [Fact]
        public void A_notification_sms_fills_the_registered_text()
        {
            var text = WorkflowNotifier.SmsText("Dear {name}, application {number} is at {step}. -SDMIS", new WorkflowNotification
            {
                SubjectNumber = "TL/2026/0001", StepName = "District verification of the trade licence application"
            }, "Pema");
            Assert.Equal("Dear Pema, application TL/2026/0001 is at District verification of the t. -SDMIS", text);
        }
    }
}
