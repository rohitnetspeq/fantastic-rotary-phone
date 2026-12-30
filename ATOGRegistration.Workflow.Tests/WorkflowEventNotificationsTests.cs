using ATOGRegistration.Workflow.Interfaces;
using ATOGRegistration.Workflow.Models.Constants;
using ATOGRegistration.Workflow.Models.Dtos;
using ATOGRegistration.Workflow.Models.Dtos.Adapters;
using ATOGRegistration.Workflow.Models.Dtos.Definitions;
using ATOGRegistration.Workflow.Models.Dtos.Notifications;
using ATOGRegistration.Workflow.Models.Dtos.Runtime;
using ATOGRegistration.Workflow.Models.Enums;
using ATOGRegistration.Workflow.Services.Background;
using ATOGRegistration.Workflow.Tests.Infrastructure;
using static ATOGRegistration.Workflow.Tests.Infrastructure.TestWorkflows;

namespace ATOGRegistration.Workflow.Tests
{
    /// <summary>
    /// Notify steps with several messages (the applicant on one DLT template, the officers on another), and the
    /// workflow's own notifications on events that have no arrow to a Notify step (reassigned, every return…).
    /// </summary>
    public class WorkflowEventNotificationsTests : IDisposable
    {
        private const string SubjectId = "app-1";
        private const string Supervisor = "sup1";

        private readonly WorkflowTestHost _host = new();

        public WorkflowEventNotificationsTests()
        {
            AddStandardUsers(_host.Directory);
            _host.Directory.AddUser(Supervisor, "Block Supervisor", WfZoneLevel.Block, 1);
            _host.Subjects.Add(SubjectId, Applicant, blockId: 1);
        }

        public void Dispose() => _host.Dispose();

        private static string WithNotifications(string workflow, string notifications) =>
            workflow.Replace("\"connections\": [", $"\"notifications\": {notifications},\n  \"connections\": [");

        private async Task StartAsync(string workflow)
        {
            var service = await _host.PublishServiceAsync(workflow);
            using var scope = _host.Scope();
            Assert.True((await _host.Get<IWorkflowEngine>(scope).StartAsync(service, SubjectId, WorkflowTestHost.Actor(Applicant))).Success);
        }

        private async Task<WorkflowResult<ActionOutcomeDto>> ActAsync(string userId, string actionKey, string? remarks = null)
        {
            var task = await _host.SingleOpenTaskAsync(SubjectId);
            using var scope = _host.Scope();
            return await _host.Get<IWorkflowEngine>(scope).ExecuteActionAsync(
                new ExecuteActionRequest { TaskId = task.Id, ActionKey = actionKey, Remarks = remarks }, WorkflowTestHost.Actor(userId));
        }

        /// <summary>The Notify notifications sent since the last call.</summary>
        private async Task<List<WorkflowNotification>> SentAsync()
        {
            using (var scope = _host.Scope())
                await _host.Get<WorkflowOutboxProcessor>(scope).ProcessAsync();
            var sent = _host.Notifier.Sent.Where(n => n.EventType == OutboxEvents.Notify).ToList();
            _host.Notifier.Sent.Clear();
            return sent;
        }

        private static string[] To(WorkflowNotification n) => n.Recipients.Select(r => r.UserId).OrderBy(u => u).ToArray();

        private ValidationResultDto Validate(string json)
        {
            using var scope = _host.Scope();
            return _host.Get<IWorkflowDefinitionService>(scope).Validate(json);
        }

        [Fact]
        public async Task A_notify_step_sends_each_message_to_its_own_people_with_its_own_dlt_template()
        {
            var workflow = ThreeLevelLicence
                .Replace("{ \"id\": \"done\", \"type\": \"end\"",
                    "{ \"id\": \"tell\", \"type\": \"notify\", \"name\": \"Tell\", \"params\": {"
                    + " \"to\": [\"applicant\"], \"channels\": [\"sms\"], \"smsText\": \"Dear Applicant, {number} is verified.\", \"smsTemplateId\": \"T-APP\","
                    + " \"messages\": [ { \"to\": [\"actor\", \"nextOfficer\"], \"channels\": [\"sms\"], \"smsText\": \"Sir, {number} forwarded by {actor}.\", \"smsTemplateId\": \"T-OFF\" } ] } },\n"
                    + "{ \"id\": \"done\", \"type\": \"end\"")
                .Replace("{ \"from\": \"lvl1\",    \"output\": \"fwd\",       \"to\": \"lvl2\" }",
                    "{ \"from\": \"lvl1\", \"output\": \"fwd\", \"to\": \"tell\" }, { \"from\": \"tell\", \"output\": \"next\", \"to\": \"lvl2\" }");
            await StartAsync(workflow);
            await SentAsync();

            Assert.True((await ActAsync(Inspector1, "fwd")).Success);
            var sent = await SentAsync();
            Assert.Equal(2, sent.Count);
            var applicant = sent.Single(n => n.SmsTemplateId == "T-APP");
            Assert.Equal(new[] { Applicant }, To(applicant));
            Assert.StartsWith("Dear Applicant", applicant.SmsText);
            var officers = sent.Single(n => n.SmsTemplateId == "T-OFF");
            Assert.Equal(new[] { Inspector1, Swo }.OrderBy(u => u), To(officers));
            Assert.StartsWith("Sir,", officers.SmsText);
        }

        [Fact]
        public async Task Every_return_to_the_applicant_sends_the_workflows_notification()
        {
            await StartAsync(WithNotifications(ThreeLevelLicence, """
                [ { "name": "Returned", "events": ["returned"], "messages": [
                    { "to": ["applicant"], "channels": ["sms"], "smsText": "Dear Applicant, {number} was returned: {remarks}", "smsTemplateId": "T-RET" },
                    { "to": ["actor"], "channels": ["email"], "subject": "Returned", "message": "You returned {number} ({action})." } ] } ]
                """));
            await SentAsync();

            Assert.True((await ActAsync(Inspector1, "toApp", "Attach the deed.")).Success);
            var sent = await SentAsync();
            Assert.Equal(2, sent.Count);
            var applicant = sent.Single(n => n.SmsTemplateId == "T-RET");
            Assert.Equal(new[] { Applicant }, To(applicant));
            Assert.Contains("Attach the deed.", applicant.SmsText);
            var officer = sent.Single(n => n.SmsTemplateId == null);
            Assert.Equal(new[] { Inspector1 }, To(officer));
            Assert.Contains("Return to Applicant", officer.Message);

            // Not on other buttons
            using (var scope = _host.Scope())
            {
                var task = await _host.SingleOpenTaskAsync(SubjectId);
                Assert.True((await _host.Get<IWorkflowEngine>(scope).ExecuteActionAsync(
                    new ExecuteActionRequest { TaskId = task.Id, ActionKey = ActionKinds.Resubmit }, WorkflowTestHost.Actor(Applicant))).Success);
            }
            Assert.True((await ActAsync(Inspector1, "fwd")).Success);
            Assert.Empty(await SentAsync());
        }

        [Fact]
        public async Task A_reassignment_tells_the_officer_who_had_it_and_the_one_who_has_it_now_only_at_the_chosen_steps()
        {
            var workflow = ThreeLevelLicence.Replace("\"slaHours\": 72,",
                "\"slaHours\": 72, \"requirePull\": true, \"reassign\": { \"by\": \"role\", \"roles\": [\"Block Supervisor\"], \"zoneLevel\": \"Block\" },");
            await StartAsync(WithNotifications(workflow, """
                [ { "events": ["reassigned"], "nodeIds": ["lvl1"], "messages": [
                    { "to": ["previousOfficer"], "message": "{number} was taken off you: {action}." },
                    { "to": ["nextOfficer"], "message": "{number} is now yours." } ] },
                  { "events": ["reassigned"], "nodeIds": ["lvl2"], "messages": [ { "to": ["applicant"], "message": "Never at the block." } ] },
                  { "events": ["reassigned"], "disabled": true, "messages": [ { "to": ["applicant"], "message": "Switched off." } ] } ]
                """));
            Assert.True((await ActAsync(Inspector1, ActionKinds.Pull)).Success);
            await SentAsync();

            using (var scope = _host.Scope())
                Assert.True((await _host.Get<IWorkflowEngine>(scope).ReassignAsync(
                    new ReassignRequest { SubjectId = SubjectId, TargetUserId = Inspector2 }, WorkflowTestHost.Actor(Supervisor))).Success);

            var sent = await SentAsync();
            Assert.Equal(2, sent.Count);
            var previous = sent.Single(n => n.Message.Contains("taken off you"));
            Assert.Equal(new[] { Inspector1 }, To(previous));
            Assert.Contains("Reassigned from", previous.Message);
            Assert.Equal(new[] { Inspector2 }, To(sent.Single(n => n.Message.Contains("now yours"))));
        }

        [Fact]
        public void Notifications_are_validated()
        {
            var result = Validate(WithNotifications(ThreeLevelLicence, """
                [ { "events": ["teleported"], "nodeIds": ["nowhere"], "messages": [ { "to": [], "message": "Hi" } ] },
                  { "events": ["reassigned"], "messages": [] } ]
                """));
            var errors = result.Issues.Where(i => i.Severity == ValidationSeverity.Error).Select(i => i.Message).ToList();
            Assert.Contains(errors, e => e.Contains("unknown event 'teleported'"));
            Assert.Contains(errors, e => e.Contains("step 'nowhere' no longer exists"));
            Assert.Contains(errors, e => e.Contains("choose who is told"));
            Assert.Contains(errors, e => e.Contains("add a message"));

            // "Who had it before" is only for events; a step's second message is checked too
            var step = Validate(ThreeLevelLicence
                .Replace("{ \"id\": \"done\", \"type\": \"end\"",
                    "{ \"id\": \"tell\", \"type\": \"notify\", \"name\": \"Tell\", \"params\": { \"to\": [\"previousOfficer\"], \"message\": \"Hi\","
                    + " \"messages\": [ { \"to\": [\"role\"], \"message\": \"Hi\" } ] } },\n{ \"id\": \"done\", \"type\": \"end\"")
                .Replace("{ \"from\": \"lvl1\",    \"output\": \"fwd\",       \"to\": \"lvl2\" }",
                    "{ \"from\": \"lvl1\", \"output\": \"fwd\", \"to\": \"tell\" }, { \"from\": \"tell\", \"output\": \"next\", \"to\": \"lvl2\" }"));
            var stepErrors = step.Issues.Where(i => i.Severity == ValidationSeverity.Error).Select(i => i.Message).ToList();
            Assert.Contains(stepErrors, e => e.Contains("Tell → message 1") && e.Contains("only for the workflow's notifications"));
            Assert.Contains(stepErrors, e => e.Contains("Tell → message 2") && e.Contains("select the roles"));
        }
    }
}
