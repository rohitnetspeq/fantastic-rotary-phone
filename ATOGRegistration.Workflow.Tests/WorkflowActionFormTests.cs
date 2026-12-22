using ATOGRegistration.Workflow.Interfaces;
using ATOGRegistration.Workflow.Models.Dtos;
using ATOGRegistration.Workflow.Models.Dtos.Runtime;
using ATOGRegistration.Workflow.Tests.Infrastructure;
using static ATOGRegistration.Workflow.Tests.Infrastructure.TestWorkflows;

namespace ATOGRegistration.Workflow.Tests
{
    /// <summary>
    /// Report forms per action: the step's form (inspection report, on the page) for Approve, an action's own form
    /// (rejection reasons, in its dialog) for Reject, and an own form on a waiting period's early action.
    /// </summary>
    public class WorkflowActionFormTests : IDisposable
    {
        private const string SubjectId = "app-1";

        private readonly WorkflowTestHost _host = new();

        public WorkflowActionFormTests()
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
            { "id": "verify", "type": "review", "name": "Verification",
              "params": { "assign": { "by": "role", "roles": ["HQ Official"], "zoneLevel": "State" },
                          "stageFormId": "inspection", "stageFormTitle": "Inspection report",
                          "actions": [
                            { "key": "approve", "kind": "wired", "label": "Approve", "stageFormMode": "required" },
                            { "key": "reject", "kind": "wired", "label": "Reject", "remarksMode": "required",
                              "stageFormMode": "required", "formId": "rejection", "formTitle": "Reasons for rejection" },
                            { "key": "objection", "kind": "wired", "label": "Objection period" } ] } },
            { "id": "period", "type": "waitPeriod", "name": "Objection Period",
              "params": { "days": 20, "assign": { "by": "role", "roles": ["HQ Official"], "zoneLevel": "State" },
                          "actions": [ { "key": "objected", "kind": "wired", "label": "Record objection",
                                         "stageFormMode": "optional", "formId": "objection" } ] } },
            { "id": "approved", "type": "end", "name": "Approved", "params": { "outcome": "Approved" } },
            { "id": "rejected", "type": "end", "name": "Rejected", "params": { "outcome": "Rejected" } }
          ],
          "connections": [
            { "from": "trigger", "output": "next", "to": "verify" },
            { "from": "verify", "output": "approve", "to": "approved" },
            { "from": "verify", "output": "reject", "to": "rejected" },
            { "from": "verify", "output": "objection", "to": "period" },
            { "from": "period", "output": "elapsed", "to": "approved" },
            { "from": "period", "output": "objected", "to": "rejected" }
          ]
        }
        """;

        private async Task StartAsync()
        {
            var service = await _host.PublishServiceAsync(Definition);
            using var scope = _host.Scope();
            Assert.True((await _host.Get<IWorkflowEngine>(scope).StartAsync(service, SubjectId, WorkflowTestHost.Actor(Applicant))).Success);
        }

        private async Task<WorkflowResult<ActionOutcomeDto>> ActAsync(string actionKey, string? answers, string? remarks = "Reason")
        {
            var task = await _host.SingleOpenTaskAsync(SubjectId);
            using var scope = _host.Scope();
            return await _host.Get<IWorkflowEngine>(scope).ExecuteActionAsync(
                new ExecuteActionRequest { TaskId = task.Id, ActionKey = actionKey, Remarks = remarks, StageFormData = answers }, WorkflowTestHost.Actor(Hq1));
        }

        private async Task<IReadOnlyList<TimelineEntryDto>> TimelineAsync()
        {
            using var scope = _host.Scope();
            return await _host.Get<IWorkflowQueryService>(scope).GetTimelineAsync(SubjectId);
        }

        [Fact]
        public async Task An_action_lists_its_own_form_and_the_step_form_stays_with_the_others()
        {
            await StartAsync();
            var task = await _host.SingleOpenTaskAsync(SubjectId);
            using var scope = _host.Scope();
            var detail = (await _host.Get<IWorkflowQueryService>(scope).GetTaskAsync(task.Id, Hq1)).Data!;

            var approve = detail.Actions.Single(a => a.Key == "approve");
            Assert.Equal("required", approve.StageFormMode);
            Assert.Null(approve.FormId); // the step's form, on the page

            var reject = detail.Actions.Single(a => a.Key == "reject");
            Assert.Equal("required", reject.StageFormMode);
            Assert.Equal("rejection", reject.FormId);
            Assert.Equal("Reasons for rejection", reject.FormTitle);

            Assert.Equal("hidden", detail.Actions.Single(a => a.Key == "objection").StageFormMode);
        }

        [Fact]
        public async Task A_required_own_form_must_be_filled_and_is_saved_as_its_report()
        {
            await StartAsync();

            var refused = await ActAsync("reject", null);
            Assert.False(refused.Success);
            Assert.Contains("Reasons for rejection", refused.Message);

            Assert.True((await ActAsync("reject", """{ "reason": "Not eligible" }""")).Success);
            var saved = (await TimelineAsync()).Single(e => e.StageForm != null);
            Assert.Equal("rejection", saved.StageForm!.FormId);
            Assert.Equal("Reasons for rejection", saved.StageForm.Title);
            Assert.Contains("Not eligible", saved.StageForm.DataJson);
        }

        [Fact]
        public async Task The_step_form_is_still_saved_with_actions_that_use_it()
        {
            await StartAsync();

            Assert.True((await ActAsync("approve", """{ "visited": true }""", remarks: null)).Success);
            Assert.Equal("inspection", (await TimelineAsync()).Single(e => e.StageForm != null).StageForm!.FormId);
        }

        [Fact]
        public async Task A_waiting_periods_early_action_can_have_its_own_form()
        {
            await StartAsync();
            Assert.True((await ActAsync("objection", null, remarks: null)).Success);

            Assert.True((await ActAsync("objected", """{ "objector": "Neighbour" }""")).Success);
            Assert.Equal("objection", (await TimelineAsync()).Single(e => e.StageForm != null).StageForm!.FormId);
        }

        [Fact]
        public async Task A_button_can_open_its_form_with_the_latest_answers_to_correct_them()
        {
            // "Correct report" records the inspection report again without moving the application
            var definition = Definition.Replace(
                "{ \"key\": \"objection\", \"kind\": \"wired\", \"label\": \"Objection period\" } ] } },",
                "{ \"key\": \"objection\", \"kind\": \"wired\", \"label\": \"Objection period\" },\n"
                + "                            { \"key\": \"correct\", \"kind\": \"stay\", \"label\": \"Correct report\", \"stageFormMode\": \"required\", \"formId\": \"inspection\", \"prefillForm\": true } ] } },");
            var service = await _host.PublishServiceAsync(definition);
            using (var scope = _host.Scope())
                Assert.True((await _host.Get<IWorkflowEngine>(scope).StartAsync(service, SubjectId, WorkflowTestHost.Actor(Applicant))).Success);

            Assert.True((await ActAsync("correct", """{ "note": "Shop is 20 sq m" }""")).Success);
            using (var scope = _host.Scope())
            {
                var detail = (await _host.Get<IWorkflowQueryService>(scope).GetActionableTaskAsync(SubjectId, Hq1)).Data!;
                Assert.Contains("20 sq m", detail.Actions.Single(a => a.Key == "correct").FormDataJson);
                Assert.Null(detail.Actions.Single(a => a.Key == "reject").FormDataJson); // not set to start from the answers
            }

            Assert.True((await ActAsync("correct", """{ "note": "Shop is 25 sq m" }""")).Success);
            var versions = (await TimelineAsync()).Where(e => e.StageForm?.FormId == "inspection").Select(e => e.StageForm!.DataJson).ToList();
            Assert.Equal(2, versions.Count); // both versions kept
        }

        [Fact]
        public async Task A_report_form_can_start_from_the_applicants_rows()
        {
            // The applicant's plots become the valuation table's rows; the officer adds the rate
            _host.Subjects.Subjects[SubjectId].DataJson = """{ "name": "Karma", "plots": [ { "plotNo": "101", "area": 1.5 }, { "plotNo": "102", "area": 2 } ], "mobile": "98" }""";
            _host.Forms.Fields["inspection"] = new() { new() { Name = "plots", Type = "paneldynamic" }, new() { Name = "rateNote", Type = "text" } };
            _host.Forms.Fields["rejection"] = new() { new() { Name = "name", Type = "text" } };
            var definition = Definition
                .Replace("\"stageFormTitle\": \"Inspection report\",", "\"stageFormTitle\": \"Inspection report\", \"stageFormFromApplication\": true,")
                .Replace("\"formTitle\": \"Reasons for rejection\" }", "\"formTitle\": \"Reasons for rejection\", \"prefillFromApplication\": true }")
                .Replace("{ \"key\": \"objection\", \"kind\": \"wired\", \"label\": \"Objection period\" } ] } },",
                    "{ \"key\": \"objection\", \"kind\": \"wired\", \"label\": \"Objection period\" },\n"
                    + "                            { \"key\": \"save\", \"kind\": \"stay\", \"label\": \"Save valuation\", \"stageFormMode\": \"required\" } ] } },");
            var service = await _host.PublishServiceAsync(definition);
            using (var scope = _host.Scope())
                Assert.True((await _host.Get<IWorkflowEngine>(scope).StartAsync(service, SubjectId, WorkflowTestHost.Actor(Applicant))).Success);

            TaskDetailDto Detail()
            {
                using var scope = _host.Scope();
                return _host.Get<IWorkflowQueryService>(scope).GetActionableTaskAsync(SubjectId, Hq1).GetAwaiter().GetResult().Data!;
            }

            var detail = Detail();
            Assert.Equal("""{"plots":[{"plotNo":"101","area":1.5},{"plotNo":"102","area":2}]}""", detail.StageFormDataJson); // only the form's own questions
            Assert.Equal("""{"name":"Karma"}""", detail.Actions.Single(a => a.Key == "reject").FormDataJson);

            // Once saved, the saved answers win
            Assert.True((await ActAsync("save", """{ "plots": [ { "plotNo": "101", "area": 1.5, "rate": 900 } ] }""")).Success);
            Assert.Contains("\"rate\": 900", Detail().StageFormDataJson);
        }

        [Fact]
        public void An_own_form_without_a_report_form_chosen_is_reported()
        {
            using var scope = _host.Scope();
            var result = _host.Get<IWorkflowDefinitionService>(scope).Validate(Definition.Replace("\"formId\": \"rejection\"", "\"formId\": \"\""));
            Assert.Contains(result.Issues, i => i.Message.Contains("no report form is chosen"));
        }
    }
}
