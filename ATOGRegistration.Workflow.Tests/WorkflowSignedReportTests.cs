using ATOGRegistration.Workflow.Interfaces;
using ATOGRegistration.Workflow.Models.Constants;
using ATOGRegistration.Workflow.Models.Dtos;
using ATOGRegistration.Workflow.Models.Dtos.Runtime;
using ATOGRegistration.Workflow.Models.Enums;
using ATOGRegistration.Workflow.Tests.Infrastructure;
using static ATOGRegistration.Workflow.Tests.Infrastructure.TestWorkflows;

namespace ATOGRegistration.Workflow.Tests
{
    /// <summary>
    /// A saved report downloaded, signed and uploaded back (e.g. marking order: the BO saves the plot-wise verification,
    /// then downloads it, signs it and uploads the signed copy with Forward to RO): a button's upload offers the latest
    /// saved copy of a report form, and the button stays disabled until that report is saved, at this step or an earlier one.
    /// </summary>
    public class WorkflowSignedReportTests : IDisposable
    {
        private const string SubjectId = "app-1";

        private readonly WorkflowTestHost _host = new();

        public WorkflowSignedReportTests()
        {
            AddStandardUsers(_host.Directory);
            _host.Subjects.Add(SubjectId, Applicant);
        }

        public void Dispose() => _host.Dispose();

        private const string Definition = """
        {
          "schemaVersion": 1,
          "nodes": [
            { "id": "trigger", "type": "applicationSubmitted", "name": "Application Submitted" },
            { "id": "bo", "type": "review", "name": "Plot-wise verification",
              "params": { "assign": { "by": "role", "roles": ["HQ Official"], "zoneLevel": "State" },
                          "stageFormId": "plotVerification", "stageFormTitle": "Plot-wise verification",
                          "actions": [
                            { "key": "save", "kind": "stay", "label": "Save verification", "stageFormMode": "required" },
                            { "key": "toSign", "kind": "wired", "label": "Verification done" },
                            { "key": "forward", "kind": "wired", "label": "Forward to RO",
                              "document": { "mode": "required", "label": "Signed verification", "reportFormId": "plotVerification" } } ] } },
            { "id": "sign", "type": "review", "name": "Signed verification",
              "params": { "assign": { "by": "role", "roles": ["HQ Official"], "zoneLevel": "State" },
                          "actions": [
                            { "key": "forward", "kind": "wired", "label": "Forward to RO",
                              "document": { "mode": "required", "label": "Signed verification", "reportFormId": "plotVerification" } } ] } },
            { "id": "approved", "type": "end", "name": "Approved", "params": { "outcome": "Approved" } }
          ],
          "connections": [
            { "from": "trigger", "output": "next", "to": "bo" },
            { "from": "bo", "output": "toSign", "to": "sign" },
            { "from": "bo", "output": "forward", "to": "approved" },
            { "from": "sign", "output": "forward", "to": "approved" }
          ]
        }
        """;

        private static readonly ActionDocumentRef Signed = new() { Path = "/uploads/documents/signed.pdf", FileName = "signed.pdf" };

        private async Task StartAsync()
        {
            var service = await _host.PublishServiceAsync(Definition);
            using var scope = _host.Scope();
            Assert.True((await _host.Get<IWorkflowEngine>(scope).StartAsync(service, SubjectId, WorkflowTestHost.Actor(Applicant))).Success);
        }

        private async Task<WorkflowResult<ActionOutcomeDto>> ActAsync(string actionKey, string? answers = null, ActionDocumentRef? document = null)
        {
            var task = await _host.SingleOpenTaskAsync(SubjectId);
            using var scope = _host.Scope();
            return await _host.Get<IWorkflowEngine>(scope).ExecuteActionAsync(
                new ExecuteActionRequest { TaskId = task.Id, ActionKey = actionKey, StageFormData = answers, Document = document }, WorkflowTestHost.Actor(Hq1));
        }

        private async Task<AvailableActionDto> ActionAsync(string key)
        {
            using var scope = _host.Scope();
            var detail = (await _host.Get<IWorkflowQueryService>(scope).GetActionableTaskAsync(SubjectId, Hq1)).Data!;
            return detail.Actions.Single(a => a.Key == key);
        }

        [Fact]
        public async Task The_button_waits_for_the_report_then_offers_it_with_the_upload()
        {
            await StartAsync();

            // Not saved yet: offered disabled, and refused if pressed anyway
            var forward = await ActionAsync("forward");
            Assert.NotNull(forward.BlockedReason);
            Assert.Equal("plotVerification", forward.DocumentReportFormId);
            Assert.Equal(WorkflowErrorCode.Validation, (await ActAsync("forward", document: Signed)).ErrorCode);

            var saved = await ActAsync("save", """{ "plots": [ { "plotNo": "12/3", "match": "Yes" } ] }""");
            Assert.True(saved.Success, saved.Message);

            forward = await ActionAsync("forward");
            Assert.Null(forward.BlockedReason);
            Assert.Equal((FieldModes.Required, "Signed verification"), (forward.DocumentMode, forward.DocumentLabel));

            // The signed copy is still required
            Assert.False((await ActAsync("forward")).Success);
            var forwarded = await ActAsync("forward", document: Signed);
            Assert.True(forwarded.Success, forwarded.Message);
            Assert.Equal(WfStatus.Approved, forwarded.Data!.Status);
        }

        [Fact]
        public async Task A_report_saved_at_an_earlier_step_is_signed_at_the_next()
        {
            await StartAsync();
            Assert.True((await ActAsync("save", """{ "plots": [] }""")).Success);
            Assert.True((await ActAsync("toSign")).Success);

            var forward = await ActionAsync("forward");
            Assert.Null(forward.BlockedReason);
            Assert.Equal("plotVerification", forward.DocumentReportFormId);
            Assert.True((await ActAsync("forward", document: Signed)).Success);
        }

        [Fact]
        public async Task Without_the_report_the_next_step_stays_locked()
        {
            await StartAsync();
            Assert.True((await ActAsync("toSign")).Success);

            Assert.NotNull((await ActionAsync("forward")).BlockedReason);
            Assert.False((await ActAsync("forward", document: Signed)).Success);
        }

        // Way 2: "Submit verification" saves the form (step 1) and goes on to "Upload signed verification" (step 2);
        // "Forward to RO" waits until step 2 was taken at this step
        private const string TwoStepDefinition = """
        {
          "schemaVersion": 1,
          "nodes": [
            { "id": "trigger", "type": "applicationSubmitted", "name": "Application Submitted" },
            { "id": "bo", "type": "review", "name": "Field verification",
              "params": { "assign": { "by": "role", "roles": ["HQ Official"], "zoneLevel": "State" },
                          "actions": [
                            { "key": "submit", "kind": "stay", "label": "Submit verification", "stageFormMode": "required",
                              "formId": "plotVerification", "formTitle": "Plot-wise verification", "thenAction": "upload" },
                            { "key": "upload", "kind": "stay", "label": "Upload signed verification", "remarksMode": "required",
                              "document": { "mode": "required", "label": "Signed verification", "reportFormId": "plotVerification" } },
                            { "key": "forward", "kind": "wired", "label": "Forward to RO",
                              "enabledWhen": { "all": [ { "field": "actions.upload", "op": "notEmpty" } ] },
                              "enabledWhenMessage": "Upload the signed verification first." } ] } },
            { "id": "ro", "type": "review", "name": "RO review",
              "params": { "assign": { "by": "role", "roles": ["HQ Official"], "zoneLevel": "State" },
                          "actions": [
                            { "key": "back", "kind": "sender", "label": "Return to BO", "remarksMode": "required" },
                            { "key": "approve", "kind": "wired", "label": "Approve" } ] } },
            { "id": "approved", "type": "end", "name": "Approved", "params": { "outcome": "Approved" } }
          ],
          "connections": [
            { "from": "trigger", "output": "next", "to": "bo" },
            { "from": "bo", "output": "forward", "to": "ro" },
            { "from": "ro", "output": "approve", "to": "approved" }
          ]
        }
        """;

        private async Task StartTwoStepAsync()
        {
            var service = await _host.PublishServiceAsync(TwoStepDefinition);
            using var scope = _host.Scope();
            Assert.True((await _host.Get<IWorkflowEngine>(scope).StartAsync(service, SubjectId, WorkflowTestHost.Actor(Applicant))).Success);
        }

        private async Task<WorkflowResult<ActionOutcomeDto>> ActWithRemarksAsync(string actionKey, string remarks, ActionDocumentRef? document = null)
        {
            var task = await _host.SingleOpenTaskAsync(SubjectId);
            using var scope = _host.Scope();
            return await _host.Get<IWorkflowEngine>(scope).ExecuteActionAsync(
                new ExecuteActionRequest { TaskId = task.Id, ActionKey = actionKey, Remarks = remarks, Document = document }, WorkflowTestHost.Actor(Hq1));
        }

        [Fact]
        public async Task A_two_step_button_saves_the_form_then_takes_the_upload()
        {
            await StartTwoStepAsync();

            var submit = await ActionAsync("submit");
            var upload = await ActionAsync("upload");
            Assert.Equal(("upload", false), (submit.ThenAction, submit.OwnFormSaved));
            Assert.Equal("submit", upload.SecondStepOf);
            Assert.NotNull(upload.BlockedReason); // nothing saved to download yet
            Assert.Equal("Upload the signed verification first.", (await ActionAsync("forward")).BlockedReason);

            // Step 1: the form
            Assert.True((await ActAsync("submit", """{ "plots": [ { "plotNo": "12/3" } ] }""")).Success);
            Assert.True((await ActionAsync("submit")).OwnFormSaved);
            Assert.Null((await ActionAsync("upload")).BlockedReason);
            Assert.NotNull((await ActionAsync("forward")).BlockedReason);

            // Step 2: the signed copy with remarks; then Forward to RO opens up
            Assert.False((await ActWithRemarksAsync("upload", "Signed", null)).Success);
            Assert.True((await ActWithRemarksAsync("upload", "Signed and verified on site.", Signed)).Success);
            Assert.Null((await ActionAsync("forward")).BlockedReason);
            Assert.Equal("RO review", (await ActAsync("forward")).Data!.CurrentNodeName);
        }

        [Fact]
        public async Task Buttons_taken_count_until_the_application_comes_back_to_the_step()
        {
            await StartTwoStepAsync();
            Assert.True((await ActAsync("submit", """{ "plots": [] }""")).Success);
            Assert.True((await ActWithRemarksAsync("upload", "Signed.", Signed)).Success);
            Assert.True((await ActAsync("forward")).Success);

            // The RO sends it back: the signed copy must be uploaded again before forwarding (the saved form stays)
            Assert.True((await ActWithRemarksAsync("back", "Re-check plot 12/3.")).Success);
            Assert.NotNull((await ActionAsync("forward")).BlockedReason);
            Assert.True((await ActionAsync("submit")).OwnFormSaved);
            Assert.True((await ActWithRemarksAsync("upload", "Signed again.", Signed)).Success);
            Assert.True((await ActAsync("forward")).Success);
        }

        [Fact]
        public async Task Only_a_stay_button_with_its_own_form_goes_on_to_a_second_step()
        {
            var wired = TwoStepDefinition.Replace("\"key\": \"submit\", \"kind\": \"stay\"", "\"key\": \"submit\", \"kind\": \"wired\"");
            await Assert.ThrowsAnyAsync<Exception>(() => _host.PublishServiceAsync(wired));
            var missing = TwoStepDefinition.Replace("\"thenAction\": \"upload\"", "\"thenAction\": \"nothing\"");
            await Assert.ThrowsAnyAsync<Exception>(() => _host.PublishServiceAsync(missing));
        }
    }
}
