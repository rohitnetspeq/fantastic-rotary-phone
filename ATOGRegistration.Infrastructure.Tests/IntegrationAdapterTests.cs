using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using ATOGRegistration.Application.Interfaces;
using ATOGRegistration.Infrastructure.Services.Workflow;
using ATOGRegistration.Workflow.Models.Dtos.Adapters;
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

        private sealed class RecordingEmail : IEmailService
        {
            public List<(string To, string Subject, string Body)> Sent { get; } = new();
            public Task<bool> SendPasswordResetEmailAsync(string email, string username, string resetToken, string resetLink) => Task.FromResult(true);
            public Task<bool> SendWelcomeEmailAsync(string email, string username, string appLink) => Task.FromResult(true);
            public Task<bool> SendEmailAsync(string toEmail, string subject, string body)
            {
                Sent.Add((toEmail, subject, body));
                return Task.FromResult(true);
            }
        }

        [Fact]
        public async Task A_notify_steps_channels_decide_whether_it_is_emailed_and_the_email_names_the_person_and_links_the_application()
        {
            var email = new RecordingEmail();
            var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Workflow:Notifications:EmailEnabled"] = "true",
                ["Workflow:Notifications:WebBaseUrl"] = "https://sdmis.example.gov.in/"
            }).Build();
            var notifier = new WorkflowNotifier(email, configuration, NullLogger<WorkflowNotifier>.Instance);
            WorkflowNotification Notification(params string[] channels) => new()
            {
                EventId = 1, EventType = "workflow.notify", SubjectId = "s 1", Title = "Dear {name}", Message = "Open {link}",
                Channels = channels.ToList(),
                Recipients = { new WorkflowUser { UserId = "u1", DisplayName = "Pema", Email = "pema@example.com" } }
            };

            await notifier.SendAsync(Notification("sms"));
            Assert.Empty(email.Sent);

            await notifier.SendAsync(Notification());
            await notifier.SendAsync(Notification("email", "sms"));
            Assert.Equal(2, email.Sent.Count);
            Assert.Equal("Dear Pema", email.Sent[0].Subject);
            Assert.Contains("Open https://sdmis.example.gov.in/WorkflowTasks/Open?subjectId=s%201", email.Sent[0].Body);
        }

        [Theory]
        [InlineData("workflow.notify", null, true)]
        [InlineData("workflow.notify", "false", false)]
        [InlineData("workflow.taskCreated", null, false)]
        [InlineData("workflow.taskCreated", "true", true)]
        public async Task A_notify_step_is_emailed_without_a_switch_and_automatic_notifications_only_with_it(string eventType, string? setting, bool emailed)
        {
            var email = new RecordingEmail();
            var values = new Dictionary<string, string?>();
            if (setting != null)
                values["Workflow:Notifications:EmailEnabled"] = setting;
            var notifier = new WorkflowNotifier(email, new ConfigurationBuilder().AddInMemoryCollection(values).Build(), NullLogger<WorkflowNotifier>.Instance);

            await notifier.SendAsync(new WorkflowNotification
            {
                EventId = 3, EventType = eventType, Title = "T", Message = "M",
                Recipients = { new WorkflowUser { UserId = "c1", DisplayName = "Asha", Email = "asha@example.com" } }
            });

            Assert.Equal(emailed ? 1 : 0, email.Sent.Count);
        }

        [Fact]
        public async Task The_forms_applicant_contact_is_emailed_once_with_its_own_name()
        {
            var email = new RecordingEmail();
            var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Workflow:Notifications:EmailEnabled"] = "true"
            }).Build();
            var notifier = new WorkflowNotifier(email, configuration, NullLogger<WorkflowNotifier>.Instance);

            await notifier.SendAsync(new WorkflowNotification
            {
                EventId = 2, EventType = "workflow.notify", Title = "Dear {name}", Message = "x", Channels = { "email" },
                Recipients = { new WorkflowUser { UserId = "vle", DisplayName = "VLE Gangtok", Email = "vle@example.com" } },
                Contacts =
                {
                    new NotifyContact { Name = "Pema", Email = "pema@example.com", Phone = "9876543210" },
                    new NotifyContact { Name = "Again", Email = "VLE@example.com" }
                }
            });

            Assert.Equal(new[] { "vle@example.com", "pema@example.com" }, email.Sent.Select(s => s.To));
            Assert.Equal("Dear Pema", email.Sent[1].Subject);
        }
    }
}
