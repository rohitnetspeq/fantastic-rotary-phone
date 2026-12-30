using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ATOGRegistration.Workflow.Data;
using ATOGRegistration.Workflow.Interfaces;
using ATOGRegistration.Workflow.Interfaces.Adapters;
using ATOGRegistration.Workflow.Models.Dtos;
using ATOGRegistration.Workflow.Models.Dtos.Definitions;
using ATOGRegistration.Workflow.Models.Dtos.Runtime;
using ATOGRegistration.Workflow.Models.Enums;
using ATOGRegistration.Workflow.Services;
using ATOGRegistration.Workflow.Tests.Infrastructure;
using static ATOGRegistration.Workflow.Tests.Infrastructure.TestWorkflows;

namespace ATOGRegistration.Workflow.Tests
{
    /// <summary>
    /// Buttons that ask for a one-time code: sent by a host provider, entered in the dialog, checked with the action
    /// (wrong tries counted, expiry, resend wait, a newer code replacing the older), or checked by a provider that
    /// makes its own codes.
    /// </summary>
    public class WorkflowOtpTests : IDisposable
    {
        private const string SubjectId = "app-1";

        private sealed class FakeOtpProvider : IWorkflowOtpProvider
        {
            public FakeOtpProvider(string key, bool ownCodes = false)
            {
                Key = key;
                VerifiesOwnCodes = ownCodes;
            }

            public string Key { get; }
            public string Label => Key;
            public bool VerifiesOwnCodes { get; }
            public List<WorkflowOtpMessage> Sent { get; } = new();
            public List<WorkflowOtpCheck> Checked { get; } = new();

            public Task<WorkflowOtpSendResult> SendAsync(WorkflowOtpMessage message, CancellationToken cancellationToken = default)
            {
                Sent.Add(message);
                return Task.FromResult(WorkflowOtpSendResult.Ok("******3210", VerifiesOwnCodes ? "req-" + Sent.Count : null));
            }

            public Task<bool> VerifyAsync(WorkflowOtpCheck check, CancellationToken cancellationToken = default)
            {
                Checked.Add(check);
                return Task.FromResult(check.Code == "777777" && check.Reference == "req-" + Sent.Count);
            }
        }

        private readonly FakeOtpProvider _sms = new("sms");
        private readonly FakeOtpProvider _bank = new("bank-otp", ownCodes: true);
        private readonly WorkflowTestHost _host;

        private static string WithOtp(string otpJson) => ThreeLevelLicence.Replace(
            "{ \"key\": \"fwd\",   \"kind\": \"wired\",     \"label\": \"Verify & Forward\" },",
            "{ \"key\": \"fwd\",   \"kind\": \"wired\",     \"label\": \"Verify & Forward\", \"otp\": " + otpJson + " },");

        public WorkflowOtpTests()
        {
            _host = new WorkflowTestHost(configure: (services, _) =>
            {
                services.AddSingleton<IWorkflowOtpProvider>(_sms);
                services.AddSingleton<IWorkflowOtpProvider>(_bank);
            });
            AddStandardUsers(_host.Directory);
            _host.Subjects.Add(SubjectId, Applicant, blockId: 1);
        }

        public void Dispose() => _host.Dispose();

        private async Task StartAsync(string otpJson)
        {
            var service = await _host.PublishServiceAsync(WithOtp(otpJson));
            using var scope = _host.Scope();
            Assert.True((await _host.Get<IWorkflowEngine>(scope).StartAsync(service, SubjectId, WorkflowTestHost.Actor(Applicant))).Success);
        }

        private async Task<Models.Dtos.WorkflowResult<OtpChallengeDto>> SendAsync(string userId = Inspector1)
        {
            var task = await _host.SingleOpenTaskAsync(SubjectId);
            using var scope = _host.Scope();
            return await _host.Get<IWorkflowEngine>(scope).RequestActionOtpAsync(
                new RequestActionOtpRequest { TaskId = task.Id, ActionKey = "fwd" }, WorkflowTestHost.Actor(userId));
        }

        private async Task<Models.Dtos.WorkflowResult<ActionOutcomeDto>> ForwardAsync(string? otp, string userId = Inspector1)
        {
            var task = await _host.SingleOpenTaskAsync(SubjectId);
            using var scope = _host.Scope();
            return await _host.Get<IWorkflowEngine>(scope).ExecuteActionAsync(
                new ExecuteActionRequest { TaskId = task.Id, ActionKey = "fwd", Otp = otp }, WorkflowTestHost.Actor(userId));
        }

        private async Task<string> AtAsync() => (await _host.SingleOpenTaskAsync(SubjectId)).NodeId;

        [Fact]
        public async Task The_officer_confirms_the_action_with_the_code_sent_to_them()
        {
            await StartAsync("""{ "channel": "sms", "length": 8, "message": "{code}: OTP to {action} {number}, {minutes} min." }""");

            using (var scope = _host.Scope())
            {
                var offered = (await _host.Get<IWorkflowQueryService>(scope).GetActionableTaskAsync(SubjectId, Inspector1)).Data!
                    .Actions.Single(a => a.Key == "fwd").Otp!;
                Assert.Equal(("sms", 8, "digits", 5, 60), (offered.Channel, offered.Length, offered.Characters, offered.ValidMinutes, offered.ResendSeconds));
            }

            Assert.Contains("Enter the one-time code", (await ForwardAsync(null)).Message);
            Assert.Contains("Send yourself a one-time code first", (await ForwardAsync("12345678")).Message);

            var sent = await SendAsync();
            Assert.True(sent.Success, sent.Message);
            Assert.Equal("******3210", sent.Data!.SentTo);
            var message = Assert.Single(_sms.Sent);
            Assert.Equal((8, Inspector1), (message.Code!.Length, message.UserId));
            Assert.True(message.Code.All(char.IsDigit));
            Assert.Equal($"{message.Code}: OTP to Verify & Forward APP-{SubjectId}, 5 min.", message.Text);

            var wrong = await ForwardAsync("00000000" == message.Code ? "11111111" : "00000000");
            Assert.False(wrong.Success);
            Assert.Contains("2 tries left", wrong.Message);
            Assert.Equal("lvl1", await AtAsync());

            var right = await ForwardAsync(message.Code);
            Assert.True(right.Success, right.Message);
            Assert.Equal("lvl2", await AtAsync());

            using (var scope = _host.Scope())
            {
                var challenge = await _host.Get<WorkflowDbContext>(scope).utblWfOtpChallenges.AsNoTracking().SingleAsync();
                Assert.Equal(1, challenge.Attempts);
                Assert.NotNull(challenge.UsedOn);
                Assert.NotEqual(message.Code, challenge.CodeHash); // only a hash is kept
            }
        }

        [Fact]
        public async Task Wrong_tries_expiry_and_a_newer_code()
        {
            await StartAsync("""{ "maxAttempts": 2, "resendSeconds": 0, "characters": "alphanumeric" }""");

            // No channel: the first provider
            Assert.True((await SendAsync()).Success);
            var first = Assert.Single(_sms.Sent).Code!;
            Assert.Equal(6, first.Length);
            Assert.DoesNotContain(first, c => c is 'O' or '0' or 'I' or '1' or 'L');

            Assert.Contains("1 try left", (await ForwardAsync("zzzzzz")).Message);
            Assert.Contains("Send a new code", (await ForwardAsync("zzzzzz")).Message);
            Assert.Contains("Too many wrong tries", (await ForwardAsync(first)).Message);

            // A new code replaces the old one; letters may be typed in small letters
            Assert.True((await SendAsync()).Success);
            var second = _sms.Sent[^1].Code!;
            if (second != first)
                Assert.Contains("not right", (await ForwardAsync(first)).Message);

            using (var scope = _host.Scope())
            {
                var db = _host.Get<WorkflowDbContext>(scope);
                var open = await db.utblWfOtpChallenges.SingleAsync(c => c.UsedOn == null);
                open.ExpiresOn = DateTime.UtcNow.AddSeconds(-1);
                await db.SaveChangesAsync();
            }
            Assert.Contains("expired", (await ForwardAsync(second.ToLowerInvariant())).Message);

            Assert.True((await SendAsync()).Success);
            Assert.True((await ForwardAsync(_sms.Sent[^1].Code!.ToLowerInvariant())).Success);
        }

        [Fact]
        public async Task Another_code_waits_for_the_resend_time()
        {
            await StartAsync("""{ "resendSeconds": 120 }""");
            Assert.True((await SendAsync()).Success);
            var again = await SendAsync();
            Assert.False(again.Success);
            Assert.Contains("ask for a new one in", again.Message);
            Assert.Single(_sms.Sent);
        }

        [Fact]
        public async Task A_provider_can_make_and_check_its_own_codes()
        {
            await StartAsync("""{ "channel": "bank-otp" }""");
            Assert.True((await SendAsync()).Success);
            Assert.Null(Assert.Single(_bank.Sent).Code);

            Assert.False((await ForwardAsync("123456")).Success);
            Assert.True((await ForwardAsync("777777")).Success);
            Assert.Equal(("777777", "req-1"), (_bank.Checked[^1].Code, _bank.Checked[^1].Reference));
            using var scope = _host.Scope();
            Assert.Null((await _host.Get<WorkflowDbContext>(scope).utblWfOtpChallenges.AsNoTracking().SingleAsync()).CodeHash);
        }

        [Fact]
        public async Task Only_the_officer_who_may_act_gets_a_code_and_the_channel_must_exist()
        {
            await StartAsync("""{ "channel": "whatsapp" }""");
            Assert.Equal(WorkflowErrorCode.Forbidden, (await SendAsync(InspectorOtherBlock)).ErrorCode);
            var missing = await SendAsync();
            Assert.False(missing.Success);
            Assert.Contains("'whatsapp' are not set up", missing.Message);
        }

        [Fact]
        public void The_validator_checks_the_code_settings()
        {
            using var scope = _host.Scope();
            var issues = _host.Get<IWorkflowDefinitionService>(scope)
                .Validate(WithOtp("""{ "length": 3, "characters": "emoji", "validMinutes": 0, "maxAttempts": 11 }""")).Issues
                .Where(i => i.Severity == ValidationSeverity.Error).Select(i => i.Message).ToList();
            Assert.Contains(issues, m => m.Contains("4 to 10 characters"));
            Assert.Contains(issues, m => m.Contains("digits, letters"));
            Assert.Contains(issues, m => m.Contains("1 to 60 minutes"));
            Assert.Contains(issues, m => m.Contains("1 to 10 tries"));
        }

        [Fact]
        public void Codes_are_random_from_the_chosen_characters()
        {
            var codes = Enumerable.Range(0, 50).Select(_ => WorkflowEngine.NewOtpCode(6, "digits")).ToList();
            Assert.All(codes, c => Assert.True(c.Length == 6 && c.All(char.IsDigit)));
            Assert.True(codes.Distinct().Count() > 40);
            Assert.All(Enumerable.Range(0, 20).Select(_ => WorkflowEngine.NewOtpCode(8, "letters")), c => Assert.True(c.All(char.IsLetter)));
        }
    }
}
