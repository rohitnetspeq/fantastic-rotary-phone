using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ATOGRegistration.Workflow.Data;
using ATOGRegistration.Workflow.Interfaces;
using ATOGRegistration.Workflow.Interfaces.Adapters;
using ATOGRegistration.Workflow.Models.Constants;
using ATOGRegistration.Workflow.Models.Dtos;
using ATOGRegistration.Workflow.Models.Dtos.Runtime;
using ATOGRegistration.Workflow.Models.Enums;
using ATOGRegistration.Workflow.Tests.Infrastructure;
using System.Text.Json.Nodes;
using static ATOGRegistration.Workflow.Tests.Infrastructure.TestWorkflows;

namespace ATOGRegistration.Workflow.Tests
{
    /// <summary>
    /// Officer work: a supervisor taking an application back, a bank receipt verified by the officer who handled the
    /// application, bookings of an officer's time without double booking, suggested answers of officer forms, and
    /// details edited after the end under control.
    /// </summary>
    public class WorkflowOfficerWorkTests : IDisposable
    {
        private const string SubjectId = "app-1";
        private const string OtherSubjectId = "app-2";

        private sealed class FixedSuggestions : IWorkflowFieldSuggestions
        {
            public List<WorkflowSuggestionContext> Asked { get; } = new();

            public Task<IReadOnlyDictionary<string, JsonNode?>> SuggestAsync(WorkflowSuggestionContext context, CancellationToken cancellationToken = default)
            {
                Asked.Add(context);
                IReadOnlyDictionary<string, JsonNode?> values = context.Suggestions
                    .Where(s => s.Formula != "broken")
                    .ToDictionary(s => s.Field, s => (JsonNode?)JsonValue.Create(2500));
                return Task.FromResult(values);
            }
        }

        /// <summary>Land records: khatian 12 is found, any other is not.</summary>
        private sealed class FakeLandRecords : IWorkflowExternalChecks
        {
            public IReadOnlyList<WorkflowExternalCheckInfo> List() => new[] { new WorkflowExternalCheckInfo { Code = "landrecords", Name = "Land records" } };

            public string Khatian { get; set; } = "12";

            public Task<WorkflowExternalCheckResult> RunAsync(WorkflowExternalCheckContext context, CancellationToken cancellationToken = default) =>
                Task.FromResult(Khatian == "12"
                    ? new WorkflowExternalCheckResult { Ok = true, Message = "Record found.", Values = new JsonObject { ["owner"] = "Pema", ["area"] = 1.25m } }
                    : WorkflowExternalCheckResult.Fail("No such khatian."));
        }

        private readonly FixedSuggestions _suggestions = new();
        private readonly FakeLandRecords _landRecords = new();
        private readonly WorkflowTestHost _host;

        public WorkflowOfficerWorkTests()
        {
            _host = new WorkflowTestHost(configure: (services, _) =>
            {
                services.AddSingleton<IWorkflowFieldSuggestions>(_suggestions);
                services.AddSingleton<IWorkflowExternalChecks>(_landRecords);
            });
            AddStandardUsers(_host.Directory);
            _host.Subjects.Add(SubjectId, Applicant, blockId: 1);
            _host.Subjects.Add(OtherSubjectId, Applicant, blockId: 1);
        }

        public void Dispose() => _host.Dispose();

        private async Task StartAsync(string definition, params string[] subjects)
        {
            var service = await _host.PublishServiceAsync(definition);
            using var scope = _host.Scope();
            foreach (var subject in subjects.Length == 0 ? new[] { SubjectId } : subjects)
                Assert.True((await _host.Get<IWorkflowEngine>(scope).StartAsync(service, subject, WorkflowTestHost.Actor(Applicant))).Success);
        }

        private async Task<WorkflowResult<ActionOutcomeDto>> ActAsync(string userId, string actionKey, string? remarks = null, string subjectId = SubjectId,
            DateTime? appointmentOn = null, string? nextOfficerId = null)
        {
            var task = await _host.SingleOpenTaskAsync(subjectId);
            using var scope = _host.Scope();
            return await _host.Get<IWorkflowEngine>(scope).ExecuteActionAsync(new ExecuteActionRequest
            {
                TaskId = task.Id, ActionKey = actionKey, Remarks = remarks, AppointmentOn = appointmentOn, NextOfficerId = nextOfficerId
            }, WorkflowTestHost.Actor(userId));
        }

        private async Task<AvailableActionDto?> TakeBackActionAsync(string userId)
        {
            using var scope = _host.Scope();
            return await _host.Get<IWorkflowQueryService>(scope).GetTakeBackActionAsync(SubjectId, userId);
        }

        private async Task<WorkflowResult<ActionOutcomeDto>> TakeBackAsync(string userId, string? remarks)
        {
            using var scope = _host.Scope();
            return await _host.Get<IWorkflowEngine>(scope).TakeBackAsync(new TakeBackRequest { SubjectId = SubjectId, Remarks = remarks }, WorkflowTestHost.Actor(userId));
        }

        // ------------------------------------------------------------------ 12. take back

        // HQ returns it to the block inspector; HQ officers may take it back from the block step
        private static readonly string TakeBackWorkflow = ThreeLevelLicence.Replace(
            "\"slaHours\": 72,",
            "\"slaHours\": 72, \"takeBack\": { \"by\": \"role\", \"roles\": [\"HQ Official\"], \"zoneLevel\": \"State\" },");

        [Fact]
        public async Task A_supervisor_takes_an_application_back_to_their_own_step()
        {
            await StartAsync(TakeBackWorkflow);

            // Nothing sent it to the block step yet: nothing to take it back to
            Assert.Null(await TakeBackActionAsync(Hq1));

            Assert.True((await ActAsync(Inspector1, "fwd")).Success);
            Assert.True((await ActAsync(Swo, "fwd")).Success);
            Assert.True((await ActAsync(Hq1, "toLvl1", "Inspect the site again")).Success);
            Assert.Equal((Inspector1, "lvl1"), ((await _host.SingleOpenTaskAsync(SubjectId)).AssignedToId, (await _host.SingleOpenTaskAsync(SubjectId)).NodeId));

            // HQ officers may take it back; the inspector who has it and other roles may not
            var offered = await TakeBackActionAsync(Hq2);
            Assert.Equal((ActionKinds.TakeBack, "Take back", true), (offered!.Kind, offered.Label, offered.RemarksRequired));
            Assert.Contains("HQ Final Approval", offered.ConfirmMessage);
            Assert.Null(await TakeBackActionAsync(Inspector1));
            Assert.Null(await TakeBackActionAsync(Swo));

            Assert.Equal(WorkflowErrorCode.Validation, (await TakeBackAsync(Hq2, " ")).ErrorCode);
            Assert.Equal(WorkflowErrorCode.Forbidden, (await TakeBackAsync(Swo, "Mine")).ErrorCode);
            var taken = await TakeBackAsync(Hq2, "Assigning another inspector");
            Assert.True(taken.Success, taken.Message);

            // At HQ with the supervisor who took it; the inspector's task is gone
            var task = await _host.SingleOpenTaskAsync(SubjectId);
            Assert.Equal(("lvl3", Hq2), (task.NodeId, task.AssignedToId));
            Assert.Equal(WorkflowErrorCode.Forbidden, (await ActAsync(Hq1, "approve")).ErrorCode);
            Assert.True((await ActAsync(Hq2, "approve")).Success);

            using var scope = _host.Scope();
            var entry = await _host.Get<WorkflowDbContext>(scope).utblWfAuditLogs.AsNoTracking().SingleAsync(a => a.EventType == AuditEvents.TakenBack);
            Assert.StartsWith("Taken back from ", entry.ActionLabel);
            Assert.Equal(("Assigning another inspector", Hq2, "lvl1", "lvl3"), (entry.Remarks, entry.ActorId, entry.FromNodeId, entry.ToNodeId));
        }

        [Fact]
        public void Taking_back_needs_an_officer_step_to_go_to()
        {
            using var scope = _host.Scope();
            var definitions = _host.Get<IWorkflowDefinitionService>(scope);
            Assert.Contains(definitions.Validate(TakeBackWorkflow.Replace("\"zoneLevel\": \"State\" },", "\"zoneLevel\": \"State\", \"targetNodeId\": \"pay\" },")).Issues,
                i => i.Message.Contains("must go to an officer step"));
            Assert.Contains(definitions.Validate(TakeBackWorkflow.Replace("\"roles\": [\"HQ Official\"], \"zoneLevel\": \"State\" },", "\"roles\": [], \"zoneLevel\": \"State\" },")).Issues,
                i => i.Message.Contains("roles that may take applications back"));
        }

        // ------------------------------------------------------------------ 10. receipt verified by the handling officer

        [Fact]
        public async Task The_officer_who_handled_the_application_verifies_its_bank_receipt()
        {
            await StartAsync(ThreeLevelLicence.Replace(
                "\"params\": { \"eventKey\": \"payment\", \"label\": \"Licence fee\",",
                "\"params\": { \"eventKey\": \"payment\", \"label\": \"Licence fee\", \"receiptVerifierStepId\": \"lvl1\","));
            Assert.True((await ActAsync(Inspector1, "fwd")).Success);
            Assert.True((await ActAsync(Swo, "fwd")).Success);
            Assert.True((await ActAsync(Hq1, "approve")).Success);

            using var scope = _host.Scope();
            var queries = _host.Get<IWorkflowQueryService>(scope);
            var inspector = await queries.GetOfflineReceiptAccessAsync(SubjectId, "payment", Inspector1);
            Assert.Equal((OfflineReceiptAccessModes.Desk, "Payment Pending"), (inspector.Mode, inspector.StepName));
            Assert.Equal(OfflineReceiptAccessModes.None, (await queries.GetOfflineReceiptAccessAsync(SubjectId, "payment", Inspector2)).Mode);
            Assert.Equal(OfflineReceiptAccessModes.None, (await queries.GetOfflineReceiptAccessAsync(SubjectId, "payment", Swo)).Mode);
            Assert.Equal(OfflineReceiptAccessModes.None, (await queries.GetOfflineReceiptAccessAsync(SubjectId, "other-fee", Inspector1)).Mode);

            Assert.Contains(_host.Get<IWorkflowDefinitionService>(scope).Validate(ThreeLevelLicence.Replace(
                    "\"params\": { \"eventKey\": \"payment\", \"label\": \"Licence fee\",",
                    "\"params\": { \"eventKey\": \"payment\", \"label\": \"Licence fee\", \"receiptVerifierStepId\": \"done\",")).Issues,
                i => i.Message.Contains("officer of an officer step"));
        }

        // ------------------------------------------------------------------ 13. bookings

        // The block inspector books the field inspection (one a day) with "Schedule inspection", which keeps the task
        private static readonly string BookingWorkflow = ThreeLevelLicence.Replace(
            "{ \"key\": \"fwd\",   \"kind\": \"wired\",     \"label\": \"Verify & Forward\" },",
            "{ \"key\": \"fwd\",   \"kind\": \"wired\",     \"label\": \"Verify & Forward\" },\n"
            + "                  { \"key\": \"book\", \"kind\": \"stay\", \"label\": \"Schedule inspection\", \"appointment\": { \"label\": \"Field inspection\", \"perDay\": 1, \"maxDaysAhead\": 60 } },");

        [Fact]
        public async Task An_officer_is_not_booked_twice_on_the_same_day()
        {
            await StartAsync(BookingWorkflow, SubjectId, OtherSubjectId);
            var day = DateTime.Today.AddDays(3);

            using (var scope = _host.Scope())
            {
                var detail = (await _host.Get<IWorkflowQueryService>(scope).GetActionableTaskAsync(SubjectId, Inspector1)).Data!;
                var settings = detail.Actions.Single(a => a.Key == "book").Appointment!;
                Assert.Equal(("Field inspection", AppointmentModes.Date, true, DateTime.Today.ToString("yyyy-MM-dd")), (settings.Label, settings.Mode, settings.Required, settings.MinDate));
            }

            Assert.Equal(WorkflowErrorCode.Validation, (await ActAsync(Inspector1, "book")).ErrorCode); // the date is required
            Assert.Contains("past", (await ActAsync(Inspector1, "book", appointmentOn: DateTime.Today.AddDays(-1))).Message);
            Assert.Contains("up to", (await ActAsync(Inspector1, "book", appointmentOn: DateTime.Today.AddDays(61))).Message);
            Assert.True((await ActAsync(Inspector1, "book", appointmentOn: day)).Success);

            // The same officer, the same day, another application: refused; another day or another officer is fine
            var clash = await ActAsync(Inspector1, "book", subjectId: OtherSubjectId, appointmentOn: day.AddHours(15));
            Assert.Equal(WorkflowErrorCode.Validation, clash.ErrorCode);
            Assert.Contains("already booked", clash.Message);
            Assert.True((await ActAsync(Inspector2, "book", subjectId: OtherSubjectId, appointmentOn: day)).Success);

            // Booking again moves the earlier booking, which frees the day
            var later = day.AddDays(1);
            Assert.True((await ActAsync(Inspector1, "book", appointmentOn: later)).Success);
            using (var scope = _host.Scope())
            {
                var queries = _host.Get<IWorkflowQueryService>(scope);
                var mine = await queries.GetAppointmentsAsync(new AppointmentQuery { OfficerId = Inspector1, From = DateTime.Today });
                Assert.Equal((later, true, "Block Verification"), (mine.Single().StartsOn, mine.Single().WholeDay, mine.Single().StepName));
                var history = await queries.GetAppointmentsAsync(new AppointmentQuery { SubjectId = SubjectId, IncludeCancelled = true });
                Assert.Equal(new[] { "Booked again", null }, history.Select(a => a.CancelReason));
                var entries = await _host.Get<WorkflowDbContext>(scope).utblWfAuditLogs.AsNoTracking()
                    .Where(a => a.EventType == AuditEvents.AppointmentBooked).ToListAsync();
                Assert.Equal(3, entries.Count);
                Assert.Contains(entries, e => e.ActionLabel!.Contains("(was "));
            }

            // The task stayed: the officer still forwards it; a rejected application cancels the booking ahead
            Assert.Equal("lvl1", (await _host.SingleOpenTaskAsync(SubjectId)).NodeId);
            Assert.True((await ActAsync(Inspector1, "rej", "Not eligible")).Success);
            using (var scope = _host.Scope())
            {
                var booking = await _host.Get<WorkflowDbContext>(scope).utblWfAppointments.AsNoTracking()
                    .SingleAsync(a => a.SubjectId == SubjectId && a.StartsOn == later);
                Assert.StartsWith("The application ended", booking.CancelReason);
            }
        }

        [Fact]
        public async Task A_timed_booking_may_not_overlap_and_can_book_the_next_officer()
        {
            // HQ picks the block inspector for a re-inspection and books their time (an hour)
            var definition = ThreeLevelLicence.Replace(
                "{ \"key\": \"toLvl1\",   \"kind\": \"wired\",      \"label\": \"Return to Block Inspector\", \"remarks\": true },",
                "{ \"key\": \"toLvl1\",   \"kind\": \"wired\",      \"label\": \"Return to Block Inspector\", \"remarks\": true, \"pickNextOfficer\": \"required\", "
                + "\"appointment\": { \"label\": \"Re-inspection\", \"mode\": \"dateTime\", \"durationMinutes\": 60, \"officer\": \"nextOfficer\" } },");
            Assert.NotEqual(ThreeLevelLicence, definition);
            await StartAsync(definition, SubjectId, OtherSubjectId);
            foreach (var subject in new[] { SubjectId, OtherSubjectId })
            {
                Assert.True((await ActAsync(Inspector1, "fwd", subjectId: subject)).Success);
                Assert.True((await ActAsync(Swo, "fwd", subjectId: subject)).Success);
            }

            var at = DateTime.Today.AddDays(2).AddHours(10);
            Assert.True((await ActAsync(Hq1, "toLvl1", "Check again", appointmentOn: at, nextOfficerId: Inspector2)).Success);
            var clash = await ActAsync(Hq1, "toLvl1", "Check again", OtherSubjectId, at.AddMinutes(30), Inspector2);
            Assert.Contains("already booked then", clash.Message);
            Assert.True((await ActAsync(Hq1, "toLvl1", "Check again", OtherSubjectId, at.AddMinutes(60), Inspector2)).Success);

            using var scope = _host.Scope();
            var bookings = await _host.Get<IWorkflowQueryService>(scope).GetAppointmentsAsync(new AppointmentQuery { OfficerId = Inspector2 });
            Assert.Equal(new[] { (at, at.AddHours(1)), (at.AddHours(1), at.AddHours(2)) }, bookings.Select(b => (b.StartsOn, b.EndsOn)));

            Assert.Contains(_host.Get<IWorkflowDefinitionService>(scope).Validate(definition.Replace("\"pickNextOfficer\": \"required\", ", "")).Issues,
                i => i.Message.Contains("must pick the next officer"));
        }

        // ------------------------------------------------------------------ 11. suggested answers

        [Fact]
        public async Task Officer_forms_start_with_suggested_answers_they_may_change()
        {
            var definition = """
            {
              "schemaVersion": 1,
              "nodes": [
                { "id": "trigger", "type": "applicationSubmitted", "name": "Submitted" },
                { "id": "assess", "type": "review", "name": "Assessment",
                  "params": { "assign": { "by": "role", "roles": ["HQ Official"], "zoneLevel": "State" },
                              "stageFormId": "assessment", "stageFormTitle": "Fee assessment",
                              "stageFormSuggestions": [ { "field": "fee", "formula": "renewal.daysLate * 10 + 2000" }, { "field": "late", "formula": "broken" } ],
                              "actions": [
                                { "key": "approve", "kind": "wired", "label": "Approve", "stageFormMode": "required" },
                                { "key": "save", "kind": "stay", "label": "Save assessment", "stageFormMode": "required" },
                                { "key": "revise", "kind": "stay", "label": "Revise fee", "stageFormMode": "optional", "formId": "revision",
                                  "suggestions": [ { "field": "amount", "formula": "data.area * 5" } ] } ] } },
                { "id": "approved", "type": "end", "name": "Approved", "params": { "outcome": "Approved" } }
              ],
              "connections": [
                { "from": "trigger", "output": "next", "to": "assess" },
                { "from": "assess", "output": "approve", "to": "approved" }
              ]
            }
            """;
            await StartAsync(definition);

            TaskDetailDto Detail(string userId)
            {
                using var scope = _host.Scope();
                return _host.Get<IWorkflowQueryService>(scope).GetActionableTaskAsync(SubjectId, userId).GetAwaiter().GetResult().Data!;
            }

            var detail = Detail(Hq1);
            Assert.Equal("""{"fee":2500}""", detail.StageFormDataJson);
            Assert.Equal(new[] { "fee" }, detail.StageFormSuggestedFields); // the formula the host could not work out gives none
            var revise = detail.Actions.Single(a => a.Key == "revise");
            Assert.Equal(("""{"amount":2500}""", "amount"), (revise.FormDataJson, revise.SuggestedFields.Single()));
            Assert.Contains(_suggestions.Asked, c => c.FormId == "assessment" && c.ServiceCode == "TEST_SERVICE" && c.UserId == Hq1);

            // What the officer saved wins over the suggestion
            var task = await _host.SingleOpenTaskAsync(SubjectId);
            using (var scope = _host.Scope())
                Assert.True((await _host.Get<IWorkflowEngine>(scope).ExecuteActionAsync(new ExecuteActionRequest
                {
                    TaskId = task.Id, ActionKey = "save", StageFormData = """{ "fee": 1800 }"""
                }, WorkflowTestHost.Actor(Hq1))).Success);
            Assert.Contains("1800", Detail(Hq1).StageFormDataJson);
            Assert.DoesNotContain("fee", Detail(Hq1).StageFormSuggestedFields);

            using (var scope = _host.Scope())
                Assert.Contains(_host.Get<IWorkflowDefinitionService>(scope).Validate(definition.Replace("\"formula\": \"data.area * 5\"", "\"formula\": \"\"")).Issues,
                    i => i.Message.Contains("needs a question and a formula"));
        }

        // ------------------------------------------------------------------ 20. checks with outside systems

        [Fact]
        public async Task A_button_checks_with_an_outside_system_and_later_steps_read_the_result()
        {
            // Block verification checks the land records before forwarding; District routes on the owner found
            var definition = ThreeLevelLicence.Replace(
                "{ \"key\": \"fwd\",   \"kind\": \"wired\",     \"label\": \"Verify & Forward\" },",
                "{ \"key\": \"fwd\",   \"kind\": \"wired\",     \"label\": \"Verify & Forward\", \"externalCheck\": { \"code\": \"landrecords\" } },");
            Assert.NotEqual(ThreeLevelLicence, definition);
            await StartAsync(definition);

            _landRecords.Khatian = "99";
            var refused = await ActAsync(Inspector1, "fwd");
            Assert.Equal(WorkflowErrorCode.Validation, refused.ErrorCode);
            Assert.Equal("Land records: No such khatian.", refused.Message);
            Assert.Equal("lvl1", (await _host.SingleOpenTaskAsync(SubjectId)).NodeId);

            _landRecords.Khatian = "12";
            Assert.True((await ActAsync(Inspector1, "fwd")).Success);
            using var scope = _host.Scope();
            var instance = await _host.InstanceAsync(SubjectId);
            Assert.Contains("\"check_landrecords\":{\"owner\":\"Pema\",\"area\":1.25,\"ok\":true", instance.StateJson);
            var entry = await _host.Get<WorkflowDbContext>(scope).utblWfAuditLogs.AsNoTracking().SingleAsync(a => a.EventType == AuditEvents.ExternalChecked);
            Assert.Equal(("Land records: Record found.", "owner: Pema · area: 1.25"), (entry.ActionLabel, entry.Remarks));

            Assert.Contains(_host.Get<IWorkflowDefinitionService>(scope).Validate(definition.Replace("\"code\": \"landrecords\"", "\"code\": \"\"")).Issues,
                i => i.Message.Contains("outside system"));
        }

        // ------------------------------------------------------------------ 14. edits after the end

        [Fact]
        public async Task Authorised_officers_edit_some_answers_after_the_end()
        {
            var definition = ThreeLevelLicence.Replace(
                "{ \"id\": \"done\", \"type\": \"end\", \"name\": \"Completed\", \"params\": { \"outcome\": \"Completed\" } },",
                "{ \"id\": \"done\", \"type\": \"end\", \"name\": \"Completed\", \"params\": { \"outcome\": \"Completed\", \"afterEndActions\": [ "
                + "{ \"key\": \"editLo\", \"label\": \"Change liaison officer\", \"behaviour\": \"edit\", \"editableFields\": [\"liaisonOfficer\", \"loPhone\"], "
                + "\"refreshDocuments\": true, \"roles\": [\"SWO\"] } ] } },");
            Assert.NotEqual(ThreeLevelLicence, definition);
            await StartAsync(definition);
            Assert.True((await ActAsync(Inspector1, "fwd")).Success);
            Assert.True((await ActAsync(Swo, "fwd")).Success);
            Assert.True((await ActAsync(Hq1, "approve")).Success);
            using (var scope = _host.Scope())
            {
                var engine = _host.Get<IWorkflowEngine>(scope);
                Assert.True((await engine.SignalEventAsync(new EventSignalRequest { SubjectId = SubjectId, EventKey = "payment" }, WorkflowTestHost.Actor(Applicant))).Success);
                Assert.True((await engine.CompleteGenerationAsync(new SubjectSignalRequest { SubjectId = SubjectId }, WorkflowTestHost.Actor(Hq1))).Success);
            }

            using (var scope = _host.Scope())
            {
                var queries = _host.Get<IWorkflowQueryService>(scope);
                var edit = (await queries.GetEndActionsAsync(SubjectId, Swo)).Single();
                Assert.Equal((ActionKinds.OpenPage, EndActionBehaviours.EditPageUrl, true, FieldModes.Optional),
                    (edit.Kind, edit.PageUrl, edit.RefreshDocuments, edit.RemarksMode));
                Assert.Equal(new[] { "liaisonOfficer", "loPhone" }, edit.EditableFields);
                Assert.Empty(await queries.GetEndActionsAsync(SubjectId, Inspector1));

                // The form page saved the answers and reports the action: recorded, the outcome stays
                var recorded = await _host.Get<IWorkflowEngine>(scope).ExecuteEndActionAsync(new EndActionRequest { SubjectId = SubjectId, ActionKey = "editLo" }, WorkflowTestHost.Actor(Swo));
                Assert.True(recorded.Success, recorded.Message);
                Assert.Equal(WfStatus.Completed, recorded.Data!.Status);
                Assert.Equal(WorkflowErrorCode.Forbidden,
                    (await _host.Get<IWorkflowEngine>(scope).ExecuteEndActionAsync(new EndActionRequest { SubjectId = SubjectId, ActionKey = "editLo" }, WorkflowTestHost.Actor(Inspector1))).ErrorCode);

                Assert.Contains(_host.Get<IWorkflowDefinitionService>(scope).Validate(definition.Replace("\"editableFields\": [\"liaisonOfficer\", \"loPhone\"], ", "")).Issues,
                    i => i.Message.Contains("needs the questions that may be changed"));
            }
        }
    }
}
