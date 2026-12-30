using ATOGRegistration.Workflow.Interfaces;
using ATOGRegistration.Workflow.Models.Constants;
using ATOGRegistration.Workflow.Models.Dtos.Definitions;
using ATOGRegistration.Workflow.Models.Dtos.Runtime;
using ATOGRegistration.Workflow.Services;
using ATOGRegistration.Workflow.Services.Background;
using ATOGRegistration.Workflow.Tests.Infrastructure;
using static ATOGRegistration.Workflow.Tests.Infrastructure.TestWorkflows;

namespace ATOGRegistration.Workflow.Tests
{
    /// <summary>
    /// What a Notify step says and how: fill-ins from the button, its remarks, the answers and who acted; its own
    /// channels; its own DLT SMS text (each fill-in cut to 30 characters) and template id.
    /// </summary>
    public class WorkflowNotifyMessageTests : IDisposable
    {
        private const string SubjectId = "app-1";

        private readonly WorkflowTestHost _host = new();

        public WorkflowNotifyMessageTests()
        {
            AddStandardUsers(_host.Directory);
            _host.Subjects.Add(SubjectId, Applicant, blockId: 1,
                dataJson: """{ "plotNo": "P-42", "visitOn": "2026-12-24", "fenced": true, "uses": ["Shop", "House"], "mobileNo": 9876543210, "emailId": " pema@mail.in ", "citizenName": "Pema Lhamu", "badEmail": "none" }""");
        }

        public void Dispose() => _host.Dispose();

        /// <summary>Block "Reject" → [Notify the applicant] → Rejected.</summary>
        private static string Workflow(string notifyParams) => ThreeLevelLicence
            .Replace("{ \"id\": \"done\", \"type\": \"end\"",
                $"{{ \"id\": \"tellRejected\", \"type\": \"notify\", \"name\": \"Tell the applicant\", \"params\": {{ \"to\": [\"applicant\"], {notifyParams} }} }},\n"
                + "{ \"id\": \"done\", \"type\": \"end\"")
            .Replace("{ \"from\": \"lvl1\",    \"output\": \"rej\",       \"to\": \"rejected\" }",
                "{ \"from\": \"lvl1\", \"output\": \"rej\", \"to\": \"tellRejected\" }, { \"from\": \"tellRejected\", \"output\": \"next\", \"to\": \"rejected\" }");

        private async Task RejectAsync(string workflow, string remarks)
        {
            var service = await _host.PublishServiceAsync(workflow);
            using (var scope = _host.Scope())
                Assert.True((await _host.Get<IWorkflowEngine>(scope).StartAsync(service, SubjectId, WorkflowTestHost.Actor(Applicant))).Success);
            var task = await _host.SingleOpenTaskAsync(SubjectId);
            using (var scope = _host.Scope())
            {
                var result = await _host.Get<IWorkflowEngine>(scope).ExecuteActionAsync(
                    new ExecuteActionRequest { TaskId = task.Id, ActionKey = "rej", Remarks = remarks }, WorkflowTestHost.Actor(Inspector1));
                Assert.True(result.Success, result.Message);
            }
            using (var scope = _host.Scope())
                await _host.Get<WorkflowOutboxProcessor>(scope).ProcessAsync();
        }

        private ATOGRegistration.Workflow.Models.Dtos.Notifications.WorkflowNotification Sent() =>
            _host.Notifier.Sent.Single(n => n.EventType == OutboxEvents.Notify);

        [Fact]
        public async Task The_message_fills_in_the_button_its_remarks_who_acted_and_the_answers()
        {
            await RejectAsync(Workflow("""
                "subject": "{number} {action}",
                "message": "{service}: {number} was {action} by {actor}. Reason: {remarks}. Plot {data.plotNo}, visit {data.visitOn}, fenced {data.fenced}, uses {data.uses}, missing [{data.nothing}], kept {unknown}. Dear {name}."
                """), "Slope not stable");

            var sent = Sent();
            Assert.Equal($"APP-{SubjectId} Reject", sent.Title);
            Assert.EndsWith($"APP-{SubjectId} was Reject by {Inspector1}. Reason: Slope not stable. Plot P-42, visit 24 Dec 2026, fenced Yes, uses Shop, House, missing [], kept {{unknown}}. Dear {{name}}.",
                sent.Message);
            Assert.Equal(new[] { Applicant }, sent.Recipients.Select(r => r.UserId));
            Assert.Empty(sent.Channels);
            Assert.Null(sent.SmsText);
        }

        [Fact]
        public async Task A_notify_step_can_send_only_its_own_dlt_sms()
        {
            await RejectAsync(Workflow("""
                "channels": ["sms"],
                "smsText": "Your application {number} is rejected. Reason: {remarks}. Govt of Sikkim",
                "smsTemplateId": "1107000000000000001"
                """), "The retaining wall drawings are missing from the application");

            var sent = Sent();
            Assert.Equal(new[] { NotifyChannels.Sms }, sent.Channels);
            Assert.Equal("1107000000000000001", sent.SmsTemplateId);
            // DLT variables hold at most 30 characters
            Assert.Equal($"Your application APP-{SubjectId} is rejected. Reason: The retaining wall drawings ar. Govt of Sikkim", sent.SmsText);
        }

        [Fact]
        public async Task The_applicant_is_told_at_the_contact_answered_in_the_form()
        {
            await RejectAsync(Workflow("""
                "message": "Dear {name}, {applicant}: rejected.",
                "applicantMobileField": "mobileNo", "applicantEmailField": "data.emailId", "applicantNameField": "citizenName"
                """), "x");

            var applicant = Sent().Recipients.Single();
            Assert.Equal(Applicant, applicant.UserId);
            Assert.Equal("9876543210", applicant.Phone);
            Assert.Equal("pema@mail.in", applicant.Email);
            Assert.Equal("Pema Lhamu", applicant.DisplayName);
            Assert.True(applicant.AccountContact);
            Assert.Equal("Dear {name}, Pema Lhamu: rejected.", Sent().Message);
            Assert.Empty(Sent().Contacts);
        }

        [Fact]
        public async Task Form_only_never_uses_the_filing_accounts_contact()
        {
            await RejectAsync(Workflow("""
                "message": "Rejected.", "applicantMobileField": "mobileNo", "applicantEmailField": "badEmail", "applicantContact": "formOnly"
                """), "x");

            var applicant = Sent().Recipients.Single();
            Assert.Equal("9876543210", applicant.Phone);
            Assert.Null(applicant.Email);
            Assert.False(applicant.AccountContact);
        }

        [Fact]
        public async Task Both_tells_the_account_and_the_form_contact()
        {
            await RejectAsync(Workflow("""
                "message": "Rejected.", "applicantMobileField": "mobileNo", "applicantEmailField": "emailId", "applicantContact": "both"
                """), "x");

            var applicant = Sent().Recipients.Single();
            Assert.Null(applicant.Phone);
            var contact = Sent().Contacts.Single();
            Assert.Equal("9876543210", contact.Phone);
            Assert.Equal("pema@mail.in", contact.Email);
        }

        [Fact]
        public void The_validator_checks_channels_and_the_sms()
        {
            using var scope = _host.Scope();
            var definitions = _host.Get<IWorkflowDefinitionService>(scope);

            var unknown = definitions.Validate(Workflow("\"channels\": [\"fax\"], \"message\": \"x\"")).Issues;
            Assert.Contains(unknown, i => i.Severity == ValidationSeverity.Error && i.Message.Contains("unknown channel 'fax'"));

            // An SMS-only step needs no email message, but its SMS should name the DLT template
            var smsOnly = definitions.Validate(Workflow("\"channels\": [\"sms\"], \"smsText\": \"Application {number} rejected.\"")).Issues;
            Assert.DoesNotContain(smsOnly, i => i.Severity == ValidationSeverity.Error && i.Message.Contains("Tell the applicant"));
            Assert.Contains(smsOnly, i => i.Severity == ValidationSeverity.Warning && i.Message.Contains("DLT template id"));

            var noText = definitions.Validate(Workflow("\"channels\": [\"sms\", \"email\"], \"message\": \"x\"")).Issues;
            Assert.Contains(noText, i => i.Severity == ValidationSeverity.Warning && i.Message.Contains("no SMS text of its own"));

            var formOnly = definitions.Validate(Workflow("\"message\": \"x\", \"applicantContact\": \"formOnly\"")).Issues;
            Assert.Contains(formOnly, i => i.Severity == ValidationSeverity.Error && i.Message.Contains("applicant's mobile or email"));
        }

        [Fact]
        public void Fill_ins_cut_values_for_sms_and_write_dates_and_lists_as_people_read_them()
        {
            var values = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase) { ["remarks"] = new string('x', 40) };
            Assert.Equal(new string('x', 30) + " {other} .", NotifyFillIns.Fill("{remarks} {other} {data.none}.", values, max: 30));
            Assert.Equal(new[] { "data.a", "reports.f-1.visit" }, NotifyFillIns.StepPaths("{data.a} {appointment.date} {reports.f-1.visit}", "{number} {data.A}"));
            Assert.Equal("21 Dec 2026 02:30 PM", NotifyFillIns.Text(System.Text.Json.JsonDocument.Parse("\"2026-12-21T14:30:00\"").RootElement));
        }
    }
}
