using ATOGRegistration.Workflow.Interfaces;
using ATOGRegistration.Workflow.Models.Constants;
using ATOGRegistration.Workflow.Models.Dtos;
using ATOGRegistration.Workflow.Models.Dtos.Runtime;
using ATOGRegistration.Workflow.Models.Enums;
using ATOGRegistration.Workflow.Tests.Infrastructure;
using static ATOGRegistration.Workflow.Tests.Infrastructure.TestWorkflows;

namespace ATOGRegistration.Workflow.Tests
{
    /// <summary>"Open page" actions, action visibility conditions and host status codes.</summary>
    public class WorkflowPageActionTests : IDisposable
    {
        /// <summary>
        /// Submitted → Review (status 101) → Approved (status 102). The review offers "Approve", plus a page action
        /// and an "Escalate" button only for large requests. Approved offers Convert (page) for Form B to inspectors.
        /// </summary>
        private const string Definition = """
        {
          "schemaVersion": 1,
          "code": "TEST_SERVICE_WF",
          "nodes": [
            { "id": "trigger", "type": "applicationSubmitted", "name": "Submitted" },
            { "id": "review", "type": "review", "name": "Review", "params": {
                "statusCode": 101,
                "assign": { "by": "role", "roles": ["HQ Official"], "zoneLevel": "State", "strategy": "pool" },
                "actions": [
                  { "key": "approve", "kind": "wired", "label": "Approve", "finalApproval": true },
                  { "key": "inspect", "kind": "openPage", "label": "Open inspection", "pageUrl": "/inspect?id={subjectId}" },
                  { "key": "escalate", "kind": "wired", "label": "Escalate",
                    "condition": { "all": [ { "field": "data.amount", "op": "gt", "value": 1000 } ] } }
                ] } },
            { "id": "approved", "type": "end", "name": "Approved", "params": {
                "outcome": "Approved", "statusCode": 102,
                "afterEndActions": [
                  { "key": "convert", "label": "Convert", "behaviour": "openPage", "pageUrl": "/convert?id={subjectId}",
                    "roles": ["Inspectors"],
                    "condition": { "all": [ { "field": "subject.formName", "op": "eq", "value": "Form B" } ] } }
                ] } }
          ],
          "connections": [
            { "from": "trigger", "output": "next", "to": "review" },
            { "from": "review", "output": "approve", "to": "approved" },
            { "from": "review", "output": "escalate", "to": "approved" }
          ]
        }
        """;

        private readonly WorkflowTestHost _host = new();

        public WorkflowPageActionTests()
        {
            AddStandardUsers(_host.Directory);
        }

        public void Dispose() => _host.Dispose();

        private async Task StartAsync(string formName = "Form B", string data = """{ "amount": 50 }""")
        {
            var subject = _host.Subjects.Add("app", Applicant, dataJson: data);
            subject.Properties["formName"] = formName;
            var service = await _host.PublishServiceAsync(Definition);
            using var scope = _host.Scope();
            var started = await _host.Get<IWorkflowEngine>(scope).StartAsync(service, "app", WorkflowTestHost.Actor(Applicant));
            Assert.True(started.Success, started.Message);
        }

        private async Task<TaskDetailDto> TaskForAsync(string user)
        {
            using var scope = _host.Scope();
            var task = await _host.Get<IWorkflowQueryService>(scope).GetActionableTaskAsync("app", user);
            return task.Data!;
        }

        private async Task<WorkflowResult<ActionOutcomeDto>> ActAsync(string user, string key)
        {
            var task = await TaskForAsync(user);
            using var scope = _host.Scope();
            return await _host.Get<IWorkflowEngine>(scope).ExecuteActionAsync(
                new ExecuteActionRequest { TaskId = task.Task.TaskId, ActionKey = key }, WorkflowTestHost.Actor(user));
        }

        [Fact]
        public async Task Steps_pass_their_status_code_to_the_host()
        {
            await StartAsync();
            Assert.Equal(101, _host.Subjects.StatusChanges.Last().HostStatusCode);

            Assert.True((await ActAsync(Hq1, "approve")).Success);

            Assert.Equal(WfStatus.Approved, _host.Subjects.StatusChanges.Last().Status);
            Assert.Equal(102, _host.Subjects.StatusChanges.Last().HostStatusCode);
        }

        [Fact]
        public async Task Conditional_actions_are_offered_only_when_the_condition_holds()
        {
            await StartAsync(data: """{ "amount": 50 }""");

            var actions = (await TaskForAsync(Hq1)).Actions;
            Assert.DoesNotContain(actions, a => a.Key == "escalate");
            Assert.Equal(WorkflowErrorCode.Validation, (await ActAsync(Hq1, "escalate")).ErrorCode);
        }

        [Fact]
        public async Task Conditional_action_is_offered_when_the_condition_holds()
        {
            await StartAsync(data: """{ "amount": 5000 }""");

            Assert.Contains((await TaskForAsync(Hq1)).Actions, a => a.Key == "escalate");
            Assert.True((await ActAsync(Hq1, "escalate")).Success);
        }

        [Fact]
        public async Task Page_actions_only_link_to_the_page()
        {
            await StartAsync();

            var inspect = (await TaskForAsync(Hq1)).Actions.Single(a => a.Key == "inspect");
            Assert.Equal(ActionKinds.OpenPage, inspect.Kind);
            Assert.Equal("/inspect?id={subjectId}", inspect.PageUrl);
            Assert.Equal(WorkflowErrorCode.InvalidState, (await ActAsync(Hq1, "inspect")).ErrorCode);
        }

        [Fact]
        public async Task After_end_page_action_is_shown_by_condition_and_recorded_without_changing_the_outcome()
        {
            await StartAsync(formName: "Form B");
            Assert.True((await ActAsync(Hq1, "approve")).Success);

            using (var scope = _host.Scope())
            {
                var queries = _host.Get<IWorkflowQueryService>(scope);
                var convert = Assert.Single(await queries.GetEndActionsAsync("app", Inspector1));
                Assert.Equal(ActionKinds.OpenPage, convert.Kind);
                Assert.False(convert.RemarksRequired);
                Assert.Empty(await queries.GetEndActionsAsync("app", Hq1)); // not an inspector
            }

            // The convert page saved Form A and reports back; the condition no longer holds, the action still records
            _host.Subjects.Subjects["app"].Properties["formName"] = "Form A";
            using (var scope = _host.Scope())
            {
                var recorded = await _host.Get<IWorkflowEngine>(scope).ExecuteEndActionAsync(
                    new EndActionRequest { SubjectId = "app", ActionKey = "convert" }, WorkflowTestHost.Actor(Inspector1));
                Assert.True(recorded.Success, recorded.Message);
            }

            var instance = await _host.InstanceAsync("app");
            Assert.Equal(WfStatus.Approved, instance.Status);
            Assert.True(instance.IsApproved);

            using (var scope = _host.Scope())
            {
                var timeline = await _host.Get<IWorkflowQueryService>(scope).GetTimelineAsync("app");
                Assert.Contains(timeline, t => t.EventType == AuditEvents.EndAction && t.ActionKey == "convert");
                Assert.Empty(await _host.Get<IWorkflowQueryService>(scope).GetEndActionsAsync("app", Inspector1));
            }
        }

        [Fact]
        public async Task Page_actions_need_a_page_address()
        {
            using var scope = _host.Scope();
            var result = _host.Get<IWorkflowDefinitionService>(scope).Validate(Definition.Replace("\"pageUrl\": \"/inspect?id={subjectId}\"", "\"pageUrl\": \"\""));

            Assert.Contains(result.Issues, i => i.Message.Contains("address of the page", StringComparison.OrdinalIgnoreCase));
        }
    }
}
