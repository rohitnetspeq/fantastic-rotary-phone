using ATOGRegistration.Workflow.Interfaces;
using ATOGRegistration.Workflow.Models.Constants;
using ATOGRegistration.Workflow.Models.Dtos.Definitions;
using ATOGRegistration.Workflow.Models.Dtos.Runtime;
using ATOGRegistration.Workflow.Models.Enums;
using ATOGRegistration.Workflow.Tests.Infrastructure;
using static ATOGRegistration.Workflow.Tests.Infrastructure.TestWorkflows;

namespace ATOGRegistration.Workflow.Tests
{
    /// <summary>
    /// Officers check each uploaded document at a step: forwarding waits until all are verified, a return sends back the
    /// ones marked, a replaced file must be checked again, each step keeps its own checks; buttons enabled only when a
    /// condition holds; a minimum length of remarks.
    /// </summary>
    public class WorkflowDocumentCheckTests : IDisposable
    {
        private const string SubjectId = "app-1";

        private static string Upload(string name) => $"[{{ \"name\": \"{name}\", \"type\": \"application/pdf\", \"content\": \"/uploads/forms/{name}\" }}]";

        private static readonly string Data = $"{{ \"applicantName\": \"Karma\", \"ageProof\": {Upload("age.pdf")}, \"voterId\": {Upload("voter.pdf")}, \"photo\": [] }}";

        private static readonly string Workflow = ThreeLevelLicence
            .Replace("\"slaHours\": 72,", "\"slaHours\": 72, \"documentChecks\": {},")
            .Replace("{ \"key\": \"fwd\",   \"kind\": \"wired\",     \"label\": \"Verify & Forward\" },",
                "{ \"key\": \"fwd\",   \"kind\": \"wired\",     \"label\": \"Verify & Forward\", \"requireDocumentsVerified\": true },")
            .Replace("{ \"key\": \"toApp\", \"kind\": \"applicant\", \"label\": \"Return to Applicant\", \"remarks\": true, \"pickFields\": true },",
                "{ \"key\": \"toApp\", \"kind\": \"applicant\", \"label\": \"Return to Applicant\", \"remarks\": true, \"returnCheckedDocuments\": true, \"remarksMinLength\": 8 },")
            // District: its own checks, cleared on every resubmission; forwarding only for Form B
            .Replace("\"assign\": { \"by\": \"role\", \"roles\": [\"SWO\"], \"zoneLevel\": \"District\", \"strategy\": \"direct\" },",
                "\"assign\": { \"by\": \"role\", \"roles\": [\"SWO\"], \"zoneLevel\": \"District\", \"strategy\": \"direct\" }, \"documentChecks\": { \"keepOnResubmit\": false },")
            .Replace("{ \"key\": \"fwd\",     \"kind\": \"wired\",   \"label\": \"Forward to HQ\" },",
                "{ \"key\": \"fwd\",     \"kind\": \"wired\",   \"label\": \"Forward to HQ\", \"enabledWhen\": { \"all\": [ { \"field\": \"data.applicantName\", \"op\": \"eq\", \"value\": \"Karma\" } ] }, \"enabledWhenMessage\": \"Only for Karma.\" },");

        private readonly WorkflowTestHost _host = new();

        public WorkflowDocumentCheckTests()
        {
            AddStandardUsers(_host.Directory);
            _host.Subjects.Add(SubjectId, Applicant, blockId: 1, dataJson: Data);
        }

        public void Dispose() => _host.Dispose();

        private async Task StartAsync()
        {
            var service = await _host.PublishServiceAsync(Workflow);
            using var scope = _host.Scope();
            Assert.True((await _host.Get<IWorkflowEngine>(scope).StartAsync(service, SubjectId, WorkflowTestHost.Actor(Applicant))).Success);
        }

        private async Task<Models.Dtos.WorkflowResult<ActionOutcomeDto>> ActAsync(string userId, string actionKey, string? remarks = null)
        {
            var task = await _host.SingleOpenTaskAsync(SubjectId);
            using var scope = _host.Scope();
            return await _host.Get<IWorkflowEngine>(scope).ExecuteActionAsync(
                new ExecuteActionRequest { TaskId = task.Id, ActionKey = actionKey, Remarks = remarks }, WorkflowTestHost.Actor(userId));
        }

        private async Task<Models.Dtos.WorkflowResult<DocumentCheckItemDto>> CheckAsync(string userId, string field, string? status, string? remarks = null)
        {
            var task = await _host.SingleOpenTaskAsync(SubjectId);
            using var scope = _host.Scope();
            return await _host.Get<IWorkflowEngine>(scope).RecordDocumentCheckAsync(
                new RecordDocumentCheckRequest { TaskId = task.Id, Field = field, Status = status, Remarks = remarks }, WorkflowTestHost.Actor(userId));
        }

        private async Task<TaskDetailDto> DetailAsync(string userId)
        {
            using var scope = _host.Scope();
            return (await _host.Get<IWorkflowQueryService>(scope).GetActionableTaskAsync(SubjectId, userId)).Data!;
        }

        [Fact]
        public async Task Forwarding_waits_until_every_uploaded_document_is_verified()
        {
            await StartAsync();
            var detail = await DetailAsync(Inspector1);
            var checks = detail.DocumentChecks!;
            Assert.True(checks.CanCheck);
            Assert.Equal(new[] { "ageProof", "voterId" }, checks.Documents.Select(d => d.Field)); // the empty photo is not listed
            Assert.Equal("Age proof", checks.Documents[0].Title);
            Assert.Contains("Still to verify: Age proof, Voter id", detail.Actions.Single(a => a.Key == "fwd").BlockedReason);

            Assert.Contains("Verify every document first", (await ActAsync(Inspector1, "fwd")).Message);

            // A problem needs remarks; an unknown status or document is refused
            Assert.Contains("Say what is wrong", (await CheckAsync(Inspector1, "ageProof", "unclear")).Message);
            Assert.False((await CheckAsync(Inspector1, "ageProof", "lost")).Success);
            Assert.False((await CheckAsync(Inspector1, "applicantName", "verified")).Success);

            Assert.True((await CheckAsync(Inspector1, "ageProof", "verified")).Success);
            Assert.True((await CheckAsync(Inspector1, "voterId", "verified")).Success);
            Assert.Null((await DetailAsync(Inspector1)).Actions.Single(a => a.Key == "fwd").BlockedReason);
            Assert.True((await ActAsync(Inspector1, "fwd")).Success);

            // The next step keeps its own checks and sees the earlier step's for reference
            var district = (await DetailAsync(Swo)).DocumentChecks!.Documents;
            Assert.All(district, d => Assert.Null(d.Status));
            Assert.Equal("Block Verification: Verified", district[0].OtherSteps.Select(o => $"{o.StepName}: {o.StatusLabel}").Single());
        }

        [Fact]
        public async Task A_return_sends_back_the_documents_marked_and_a_replaced_file_is_checked_again()
        {
            await StartAsync();
            Assert.Contains("Mark the documents", (await DetailAsync(Inspector1)).Actions.Single(a => a.Key == "toApp").BlockedReason);

            Assert.True((await CheckAsync(Inspector1, "ageProof", "unclear", "Blurred scan")).Success);
            Assert.True((await CheckAsync(Inspector1, "voterId", "verified")).Success);

            Assert.Contains("at least 8 characters", (await ActAsync(Inspector1, "toApp", "fix")).Message);
            var returned = await ActAsync(Inspector1, "toApp", "Please upload a clear copy.");
            Assert.True(returned.Success, returned.Message);

            var applicant = await DetailAsync(Applicant);
            Assert.Equal(new[] { "ageProof" }, applicant.EditableFields);
            Assert.Contains("• Age proof: Not clear / unreadable – Blurred scan", applicant.LastRemarks);

            // The applicant replaces the age proof and resubmits: only that document is to check again
            _host.Subjects.Subjects[SubjectId].DataJson = Data.Replace("age.pdf", "age-clear.pdf");
            Assert.True((await ActAsync(Applicant, ActionKinds.Resubmit)).Success);
            var again = (await DetailAsync(Inspector1)).DocumentChecks!.Documents;
            Assert.Equal((true, (string?)null), (again[0].Changed, again[0].Status));
            Assert.Equal(("verified", false), (again[1].Status, again[1].Changed));
        }

        [Fact]
        public async Task A_step_can_clear_its_checks_on_resubmission()
        {
            await StartAsync();
            await CheckAsync(Inspector1, "ageProof", "verified");
            await CheckAsync(Inspector1, "voterId", "verified");
            Assert.True((await ActAsync(Inspector1, "fwd")).Success);

            Assert.True((await CheckAsync(Swo, "ageProof", "verified")).Success);
            Assert.True((await ActAsync(Swo, "toApp", "Signature missing on the form.")).Success);
            Assert.True((await ActAsync(Applicant, ActionKinds.Resubmit)).Success);

            // Back at the district (resubmission goes to the returning step): its checks start again
            Assert.Equal("lvl2", (await _host.SingleOpenTaskAsync(SubjectId)).NodeId);
            Assert.All((await DetailAsync(Swo)).DocumentChecks!.Documents, d => Assert.Null(d.Status));
        }

        [Fact]
        public async Task A_button_is_enabled_only_when_its_condition_holds()
        {
            _host.Subjects.Subjects[SubjectId].DataJson = Data.Replace("Karma", "Pema");
            await StartAsync();
            await CheckAsync(Inspector1, "ageProof", "verified");
            await CheckAsync(Inspector1, "voterId", "verified");
            Assert.True((await ActAsync(Inspector1, "fwd")).Success);

            Assert.Equal("Only for Karma.", (await DetailAsync(Swo)).Actions.Single(a => a.Key == "fwd").BlockedReason);
            Assert.Equal("Only for Karma.", (await ActAsync(Swo, "fwd")).Message);
        }

        [Fact]
        public void The_validator_checks_the_document_settings()
        {
            var bad = ThreeLevelLicence
                .Replace("\"slaHours\": 72,", "\"slaHours\": 72, \"documentChecks\": { \"statuses\": [ { \"key\": \"x\", \"label\": \"X\" }, { \"key\": \"x\", \"label\": \"Y\" } ] },")
                .Replace("{ \"key\": \"rej\",   \"kind\": \"wired\",     \"label\": \"Reject\", \"remarks\": true }",
                    "{ \"key\": \"rej\",   \"kind\": \"wired\",     \"label\": \"Reject\", \"remarks\": true, \"returnCheckedDocuments\": true }")
                .Replace("{ \"key\": \"fwd\",     \"kind\": \"wired\",   \"label\": \"Forward to HQ\" },",
                    "{ \"key\": \"fwd\",     \"kind\": \"wired\",   \"label\": \"Forward to HQ\", \"requireDocumentsVerified\": true },");
            using var scope = _host.Scope();
            var issues = _host.Get<IWorkflowDefinitionService>(scope).Validate(bad).Issues
                .Where(i => i.Severity == ValidationSeverity.Error).Select(i => i.Message).ToList();
            Assert.Contains(issues, m => m.Contains("keys must be unique"));
            Assert.Contains(issues, m => m.Contains("at least one document status must mean"));
            Assert.Contains(issues, m => m.Contains("only a return to the applicant or a hold can send back"));
            Assert.Contains(issues, m => m.Contains("District Verification") && m.Contains("needs the step to check documents"));
        }
    }
}
