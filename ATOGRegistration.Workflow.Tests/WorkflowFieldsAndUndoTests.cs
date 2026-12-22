using ATOGRegistration.Workflow.Interfaces;
using ATOGRegistration.Workflow.Models.Constants;
using ATOGRegistration.Workflow.Models.Dtos;
using ATOGRegistration.Workflow.Models.Dtos.Adapters;
using ATOGRegistration.Workflow.Models.Dtos.Runtime;
using ATOGRegistration.Workflow.Models.Enums;
using ATOGRegistration.Workflow.Services.SubjectFields;
using ATOGRegistration.Workflow.Tests.Infrastructure;
using static ATOGRegistration.Workflow.Tests.Infrastructure.TestWorkflows;

namespace ATOGRegistration.Workflow.Tests
{
    /// <summary>Setting application fields, taking back from the applicant, and reopening a finished application.</summary>
    public class WorkflowFieldsAndUndoTests : IDisposable
    {
        private const string SubjectId = "app-1";

        private readonly WorkflowTestHost _host = new();

        public WorkflowFieldsAndUndoTests()
        {
            AddStandardUsers(_host.Directory);
            _host.Subjects.Add(SubjectId, Applicant, blockId: 1, dataJson: """{ "licence": { "no": "LIC-9" } }""");
        }

        public void Dispose() => _host.Dispose();

        /// <summary>
        /// Verification (HQ) → approve (sets fields) → Update Fields → End Approved (sets a field, can be reopened);
        /// reject → End Rejected (reopen); send to applicant → Applicant Action (on hold) → resubmitted → verification.
        /// </summary>
        private const string Flow = """
        {
          "schemaVersion": 1,
          "nodes": [
            { "id": "trigger", "type": "applicationSubmitted", "name": "Application Submitted" },
            { "id": "verify", "type": "review", "name": "Verification",
              "params": { "assign": { "by": "role", "roles": ["HQ Official"], "zoneLevel": "State" },
                "actions": [
                  { "key": "approve", "kind": "wired", "label": "Approve", "finalApproval": true,
                    "setFields": [
                      { "field": "IsPaid", "source": "value", "value": true },
                      { "field": "ValidTill", "source": "today", "offset": 1, "unit": "years" },
                      { "field": "ApprovedBy", "source": "actorName" },
                      { "field": "Note", "source": "data", "value": "data.licence.no" },
                      { "field": "data.approvedOn", "source": "today" },
                      { "field": "data.approvalRemarks", "source": "remarks" } ] },
                  { "key": "reject", "kind": "wired", "label": "Reject", "remarks": true },
                  { "key": "docs", "kind": "wired", "label": "Ask for documents", "remarks": true },
                  { "key": "back", "kind": "applicant", "label": "Return to applicant", "remarks": true },
                  { "key": "bad", "kind": "wired", "label": "Bad field", "setFields": [ { "field": "ApplicationNumber", "source": "value", "value": "X" } ] } ] } },
            { "id": "stamp", "type": "updateFields", "name": "Stamp", "params": { "setFields": [ { "field": "Score", "source": "value", "value": 5 } ] } },
            { "id": "approved", "type": "end", "name": "Approved",
              "params": { "outcome": "Approved", "setFields": [ { "field": "Note", "source": "remarks" } ],
                "afterEndActions": [ { "key": "undo", "label": "Undo approval", "behaviour": "reopen", "roles": ["HQ Official"] } ] } },
            { "id": "rejected", "type": "end", "name": "Rejected",
              "params": { "outcome": "Rejected",
                "afterEndActions": [ { "key": "reopen", "label": "Undo reject", "behaviour": "reopen", "roles": ["HQ Official"],
                                       "setFields": [ { "field": "IsPaid", "source": "value", "value": false } ] } ] } },
            { "id": "docs", "type": "applicantAction", "name": "Upload documents", "params": { "kind": "upload", "status": "OnHold" } }
          ],
          "connections": [
            { "from": "trigger", "output": "next", "to": "verify" },
            { "from": "verify", "output": "approve", "to": "stamp" },
            { "from": "stamp", "output": "next", "to": "approved" },
            { "from": "verify", "output": "reject", "to": "rejected" },
            { "from": "verify", "output": "docs", "to": "docs" },
            { "from": "verify", "output": "bad", "to": "approved" },
            { "from": "docs", "output": "resubmitted", "to": "verify" }
          ]
        }
        """;

        private async Task StartAsync()
        {
            var service = await _host.PublishServiceAsync(Flow);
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

        private async Task<WorkflowResult<ActionOutcomeDto>> RecallAsync(string userId, string? remarks = "Wrong request")
        {
            using var scope = _host.Scope();
            return await _host.Get<IWorkflowEngine>(scope).RecallAsync(new RecallRequest { SubjectId = SubjectId, Remarks = remarks }, WorkflowTestHost.Actor(userId));
        }

        private async Task<AvailableActionDto?> RecallActionAsync(string userId)
        {
            using var scope = _host.Scope();
            return await _host.Get<IWorkflowQueryService>(scope).GetRecallActionAsync(SubjectId, userId);
        }

        // ------------------------------------------------------------------ fields

        [Fact]
        public async Task Action_step_and_end_set_fields_once_with_typed_values()
        {
            await StartAsync();

            var approved = await ActAsync(Hq1, "approve", "All good");
            Assert.True(approved.Success, approved.Message);

            var (subject, values) = Assert.Single(_host.Fields.Applied);
            Assert.Equal(SubjectId, subject);
            Assert.Equal(true, values["IsPaid"]);
            Assert.Equal(DateTime.Now.Date.AddYears(1), values["ValidTill"]);
            Assert.Equal(Hq1, values["ApprovedBy"]);
            Assert.Equal(5L, values["Score"]);
            // The End step's remarks value replaces the action's form answer for the same field
            Assert.Equal("All good", values["Note"]);
        }

        [Fact]
        public async Task Data_fields_set_form_answers_not_columns()
        {
            await StartAsync();

            Assert.True((await ActAsync(Hq1, "approve", "All good")).Success);

            var (subject, answers) = Assert.Single(_host.Answers.Applied);
            Assert.Equal(SubjectId, subject);
            Assert.Equal(DateTime.Now.Date, answers["approvedOn"]);
            Assert.Equal("All good", answers["approvalRemarks"]);
            Assert.DoesNotContain(_host.Fields.Applied.Single().Values.Keys, k => k.StartsWith("data.", StringComparison.OrdinalIgnoreCase));
        }

        [Fact]
        public async Task A_field_that_cannot_be_set_fails_the_action_and_changes_nothing()
        {
            await StartAsync();

            var result = await ActAsync(Hq1, "bad");
            Assert.Equal(WorkflowErrorCode.Validation, result.ErrorCode);
            Assert.Contains("cannot be set", result.Message);
            Assert.Empty(_host.Fields.Applied);
            Assert.Equal("Verification", (await _host.InstanceAsync(SubjectId)).CurrentNodeName);
        }

        [Fact]
        public void Values_are_converted_to_the_field_type()
        {
            var flag = new SubjectFieldInfo { Label = "Paid", Type = SubjectFieldTypes.Boolean };
            var date = new SubjectFieldInfo { Label = "Valid till", Type = SubjectFieldTypes.Date, IsNullable = true };
            var text = new SubjectFieldInfo { Label = "Code", Type = SubjectFieldTypes.Text, MaxLength = 3 };

            Assert.Equal(true, SqlTableSubjectFields.Convert(flag, "yes"));
            Assert.Equal(new DateTime(2027, 3, 31), SqlTableSubjectFields.Convert(date, "2027-03-31"));
            Assert.Equal(DBNull.Value, SqlTableSubjectFields.Convert(date, null));
            Assert.Contains("yes or no", Assert.Throws<WorkflowException>(() => SqlTableSubjectFields.Convert(flag, "maybe")).Message);
            Assert.Contains("cannot be empty", Assert.Throws<WorkflowException>(() => SqlTableSubjectFields.Convert(flag, null)).Message);
            Assert.Contains("at most 3", Assert.Throws<WorkflowException>(() => SqlTableSubjectFields.Convert(text, "ABCD")).Message);
        }

        // ------------------------------------------------------------------ take back from the applicant

        [Fact]
        public async Task An_officer_takes_back_an_application_returned_to_the_applicant()
        {
            await StartAsync();
            Assert.True((await ActAsync(Hq1, "back", "Photo missing")).Success);

            // The officer who returned it and others of the step may take it back; the applicant and other roles may not
            Assert.NotNull(await RecallActionAsync(Hq1));
            Assert.NotNull(await RecallActionAsync(Hq2));
            Assert.Null(await RecallActionAsync(Applicant));
            Assert.Null(await RecallActionAsync(Swo));
            Assert.Equal(WorkflowErrorCode.Forbidden, (await RecallAsync(Swo)).ErrorCode);
            Assert.Equal(WorkflowErrorCode.Validation, (await RecallAsync(Hq2, remarks: null)).ErrorCode);

            var recalled = await RecallAsync(Hq2);
            Assert.True(recalled.Success, recalled.Message);
            Assert.Equal((WfStatus.UnderReview, "Verification"), (recalled.Data!.Status, recalled.Data.CurrentNodeName));

            // Back with the officer who returned it; the applicant can no longer resubmit
            var task = await _host.SingleOpenTaskAsync(SubjectId);
            Assert.Equal((WfTaskType.Official, Hq1), (task.TaskType, task.AssignedToId));
            Assert.Null(await RecallActionAsync(Hq1));
        }

        [Fact]
        public async Task An_applicant_action_step_on_hold_can_be_resubmitted_or_taken_back()
        {
            await StartAsync();
            var sent = await ActAsync(Hq1, "docs", "Upload the NOC");
            Assert.Equal((WfStatus.OnHold, "Upload documents"), (sent.Data!.Status, sent.Data.CurrentNodeName));

            // Taken back by the officer before the applicant resubmits
            Assert.Equal("Take off hold (take back)", (await RecallActionAsync(Hq1))!.Label);
            Assert.True((await RecallAsync(Hq1)).Success);
            Assert.Equal(Hq1, (await _host.SingleOpenTaskAsync(SubjectId)).AssignedToId);

            // Sent again; this time the applicant resubmits and it returns to the same officer
            Assert.True((await ActAsync(Hq1, "docs", "Upload the NOC")).Success);
            var resubmitted = await ActAsync(Applicant, OutputKeys.Resubmitted);
            Assert.True(resubmitted.Success, resubmitted.Message);
            Assert.Equal((WfStatus.UnderReview, "Verification"), (resubmitted.Data!.Status, resubmitted.Data.CurrentNodeName));
            Assert.Equal(Hq1, (await _host.SingleOpenTaskAsync(SubjectId)).AssignedToId);
        }

        // ------------------------------------------------------------------ reopen a finished application

        [Fact]
        public async Task A_rejected_application_is_reopened_at_the_step_and_officer_that_rejected_it()
        {
            await StartAsync();
            Assert.Equal(WfStatus.Rejected, (await ActAsync(Hq1, "reject", "Incomplete")).Data!.Status);

            using (var scope = _host.Scope())
            {
                var queries = _host.Get<IWorkflowQueryService>(scope);
                var offered = Assert.Single(await queries.GetEndActionsAsync(SubjectId, Hq2));
                Assert.Equal(("reopen", "warning", true), (offered.Key, offered.Style, offered.RemarksRequired));
                Assert.Empty(await queries.GetEndActionsAsync(SubjectId, Swo));

                var engine = _host.Get<IWorkflowEngine>(scope);
                Assert.Equal(WorkflowErrorCode.Validation, (await engine.ExecuteEndActionAsync(new EndActionRequest { SubjectId = SubjectId, ActionKey = "reopen" }, WorkflowTestHost.Actor(Hq2))).ErrorCode);

                var reopened = await engine.ExecuteEndActionAsync(new EndActionRequest { SubjectId = SubjectId, ActionKey = "reopen", Remarks = "Rejected by mistake" }, WorkflowTestHost.Actor(Hq2));
                Assert.True(reopened.Success, reopened.Message);
                Assert.Equal((WfStatus.UnderReview, "Verification"), (reopened.Data!.Status, reopened.Data.CurrentNodeName));
            }

            var instance = await _host.InstanceAsync(SubjectId);
            Assert.Null(instance.CompletedOn);
            Assert.Equal(Hq1, (await _host.SingleOpenTaskAsync(SubjectId)).AssignedToId);
            Assert.Equal(false, Assert.Single(_host.Fields.Applied).Values["IsPaid"]);

            // And it can be approved this time; undoing the approval revokes it
            Assert.True((await ActAsync(Hq1, "approve", "Fixed")).Data!.IsApproved);
            using (var scope = _host.Scope())
            {
                var undone = await _host.Get<IWorkflowEngine>(scope).ExecuteEndActionAsync(
                    new EndActionRequest { SubjectId = SubjectId, ActionKey = "undo", Remarks = "Approved too early" }, WorkflowTestHost.Actor(Hq1));
                Assert.True(undone.Success, undone.Message);
                Assert.False(undone.Data!.IsApproved);
                Assert.Equal("Verification", undone.Data.CurrentNodeName);
            }
        }
    }
}
