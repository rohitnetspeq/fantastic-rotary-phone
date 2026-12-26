using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using ATOGRegistration.Infrastructure.Services.SsoServices;
using ATOGRegistration.SsoServices;
using ATOGRegistration.SsoServices.Data;
using ATOGRegistration.SsoServices.Models;
using ATOGRegistration.SsoServices.Services;
using ATOGRegistration.Workflow.Models.Dtos.Notifications;
using ATOGRegistration.Workflow.Models.Enums;
using System.Net;
using System.Text;
using Xunit;

namespace ATOGRegistration.Infrastructure.Tests
{
    public class SsoServicesTests
    {
        private static SsoServicesOptions Options(bool enabled = true) => new()
        {
            Authority = "https://sso.test",
            ClientId = "ATOGRegistration-services",
            ClientSecret = "secret",
            ClientName = "Trade Licence Service",
            ServiceIds = new(StringComparer.OrdinalIgnoreCase) { ["TRADE"] = 101 },
            Notifications = new SsoNotificationOptions { Enabled = enabled, DeepLink = "sikkimapp://applications/{number}" }
        };

        private static SsoServicesDbContext Db() =>
            new(new DbContextOptionsBuilder<SsoServicesDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

        private static SsoNotificationRequest Request(string key = "wf:1:user-1") => new()
        {
            IdempotencyKey = key,
            CitizenId = "user-1",
            Title = "Application TL-1 approved",
            Message = "Application TL-1 has been approved.",
            Status = "Approved",
            ApplicationReferenceNumber = "TL-1",
            ServiceCode = "trade",
            RedirectLink = "https://service.test/WorkflowTasks/Open?subjectId=5"
        };

        [Fact]
        public async Task Queue_stores_mapped_values_once_per_key()
        {
            using var db = Db();
            var queue = new SsoNotificationQueue(db, Microsoft.Extensions.Options.Options.Create(Options()), NullLogger<SsoNotificationQueue>.Instance);

            Assert.True(await queue.EnqueueAsync(Request()));
            Assert.False(await queue.EnqueueAsync(Request()));

            var row = Assert.Single(db.utblSsoNotifications);
            Assert.Equal(101, row.ServiceId);
            Assert.Equal("Trade Licence Service", row.ClientName);
            Assert.Equal("sikkimapp://applications/TL-1", row.DeepLink);
            Assert.Equal("https://service.test/WorkflowTasks/Open?subjectId=5", row.RedirectLink);
            Assert.Equal("ApplicationStatus", row.NotificationType);
            Assert.Equal(SsoSendState.Pending, row.State);
        }

        [Fact]
        public async Task Queue_does_nothing_when_turned_off()
        {
            using var db = Db();
            var queue = new SsoNotificationQueue(db, Microsoft.Extensions.Options.Options.Create(Options(enabled: false)), NullLogger<SsoNotificationQueue>.Instance);

            Assert.False(queue.Enabled);
            Assert.False(await queue.EnqueueAsync(Request()));
            Assert.Empty(db.utblSsoNotifications);
        }

        [Fact]
        public void Sender_marks_sent_retries_and_gives_up()
        {
            var sent = new utblSsoNotification();
            SsoNotificationSender.Apply(sent, new SsoCallResult { StatusCode = 201, Success = true, Id = "n-9", Outcome = "created" }, 8);
            Assert.Equal(SsoSendState.Sent, sent.State);
            Assert.Equal("n-9", sent.SsoNotificationId);

            var unknownCitizen = new utblSsoNotification();
            SsoNotificationSender.Apply(unknownCitizen, new SsoCallResult { StatusCode = 422, ErrorCode = "CITIZEN_NOT_FOUND", Retry = false }, 8);
            Assert.Equal(SsoSendState.Dead, unknownCitizen.State);

            var down = new utblSsoNotification();
            SsoNotificationSender.Apply(down, new SsoCallResult { StatusCode = 503, Retry = true }, 2);
            Assert.Equal(SsoSendState.Pending, down.State);
            Assert.True(down.NextAttemptOn > DateTime.UtcNow);
            SsoNotificationSender.Apply(down, new SsoCallResult { StatusCode = 503, Retry = true }, 2);
            Assert.Equal(SsoSendState.Dead, down.State);
        }

        [Fact]
        public async Task Api_client_sends_token_and_idempotency_key_and_renews_once_on_401()
        {
            var handler = new FakeSso();
            handler.NotificationAnswers.Enqueue((HttpStatusCode.Unauthorized, "{}"));
            handler.NotificationAnswers.Enqueue((HttpStatusCode.Created,
                "{\"success\":true,\"data\":{\"notificationId\":\"n-1\",\"status\":\"created\"},\"meta\":{\"correlationId\":\"x\"}}"));
            var client = new SsoServiceApiClient(new FakeFactory(handler), Microsoft.Extensions.Options.Options.Create(Options()));

            var result = await client.SendNotificationAsync(new utblSsoNotification
            {
                IdempotencyKey = "wf:7:user-1", CitizenId = "user-1", Title = "t", Message = "m"
            });

            Assert.True(result.Success);
            Assert.Equal("n-1", result.Id);
            // Tokens are cached per process: at least the renewal after the 401 went to the token endpoint
            Assert.InRange(handler.TokenCalls, 1, 2);
            Assert.Equal(2, handler.NotificationRequests.Count);
            Assert.All(handler.NotificationRequests, r =>
            {
                Assert.Equal("wf:7:user-1", r.Headers.GetValues("Idempotency-Key").Single());
                Assert.Equal("Bearer", r.Headers.Authorization?.Scheme);
            });
            Assert.Contains("\"citizenId\":\"user-1\"", handler.LastBody);
            Assert.DoesNotContain("deepLink", handler.LastBody);
        }

        [Fact]
        public async Task Api_client_reads_refusals()
        {
            var handler = new FakeSso();
            handler.NotificationAnswers.Enqueue(((HttpStatusCode)422,
                "{\"success\":false,\"error\":{\"code\":\"CITIZEN_NOT_FOUND\",\"message\":\"unknown\"}}"));
            var client = new SsoServiceApiClient(new FakeFactory(handler), Microsoft.Extensions.Options.Options.Create(Options()));

            var result = await client.SendNotificationAsync(new utblSsoNotification { IdempotencyKey = "k", CitizenId = "x", Title = "t", Message = "m" });

            Assert.False(result.Success);
            Assert.False(result.Retry);
            Assert.Equal("CITIZEN_NOT_FOUND", result.ErrorCode);
        }

        [Fact]
        public void Statistics_count_statuses()
        {
            var counts = WorkflowSsoStatisticsSource.Count("TRADE", new[]
            {
                (WfStatus.Submitted, 3), (WfStatus.UnderReview, 2), (WfStatus.OnHold, 1),
                (WfStatus.Approved, 4), (WfStatus.Completed, 5), (WfStatus.Rejected, 2), (WfStatus.Withdrawn, 1)
            });

            Assert.Equal(18, counts.Received);
            Assert.Equal(6, counts.Processing);
            Assert.Equal(9, counts.Approved);
            Assert.Equal(2, counts.Rejected);
        }

        [Fact]
        public void Workflow_keys_are_stable_per_event_and_person()
        {
            var notification = new WorkflowNotification { EventId = 42, Title = "a", Message = "b" };
            Assert.Equal("wf:42:u1", SsoWorkflowNotifications.Key(notification, "u1"));

            var reminder = new WorkflowNotification { EventType = "licence.reminder", SubjectId = "9", Title = "a", Message = "b" };
            Assert.Equal(SsoWorkflowNotifications.Key(reminder, "u1"), SsoWorkflowNotifications.Key(reminder, "u1"));
            Assert.NotEqual(SsoWorkflowNotifications.Key(reminder, "u1"), SsoWorkflowNotifications.Key(reminder, "u2"));
        }

        [Fact]
        public void Credentials_come_from_the_directory_section_when_empty()
        {
            var configuration = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Workflow:Directory:Sso:Authority"] = "https://sso.test",
                    ["Workflow:Directory:Sso:ClientId"] = "dir-client",
                    ["Workflow:Directory:Sso:ClientSecret"] = "dir-secret",
                    ["SsoServices:ClientId"] = "own-client",
                    ["SsoServices:ServiceIds:TRADE"] = "101"
                })
                .Build();

            var options = ATOGRegistration.SsoServices.DependencyInjection.Read(configuration);

            Assert.Equal("https://sso.test", options.Authority);
            Assert.Equal("own-client", options.ClientId);
            Assert.Equal("dir-secret", options.ClientSecret);
            Assert.Equal(101, options.ServiceIdOf("trade"));
        }

        private sealed class FakeSso : HttpMessageHandler
        {
            public Queue<(HttpStatusCode Status, string Body)> NotificationAnswers { get; } = new();
            public List<HttpRequestMessage> NotificationRequests { get; } = new();
            public int TokenCalls { get; private set; }
            public string LastBody { get; private set; } = string.Empty;

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                if (request.RequestUri!.AbsolutePath == "/connect/token")
                {
                    TokenCalls++;
                    return Json(HttpStatusCode.OK, $"{{\"access_token\":\"token-{TokenCalls}\",\"expires_in\":3600}}");
                }
                NotificationRequests.Add(request);
                LastBody = await request.Content!.ReadAsStringAsync(cancellationToken);
                var (status, body) = NotificationAnswers.Dequeue();
                return Json(status, body);
            }

            private static HttpResponseMessage Json(HttpStatusCode status, string body) =>
                new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        }

        private sealed class FakeFactory : IHttpClientFactory
        {
            private readonly HttpMessageHandler _handler;

            public FakeFactory(HttpMessageHandler handler) => _handler = handler;

            public HttpClient CreateClient(string name) => new(_handler, disposeHandler: false);
        }
    }
}
