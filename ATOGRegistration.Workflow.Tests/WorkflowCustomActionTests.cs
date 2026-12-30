using ATOGRegistration.Workflow.Interfaces;
using ATOGRegistration.Workflow.Models.Dtos;
using ATOGRegistration.Workflow.Models.Dtos.Runtime;
using ATOGRegistration.Workflow.Models.Enums;
using ATOGRegistration.Workflow.Tests.Infrastructure;
using System.Text.Json;
using static ATOGRegistration.Workflow.Tests.Infrastructure.TestWorkflows;

namespace ATOGRegistration.Workflow.Tests
{
    /// <summary>Actions with developers' own form / submit / API addresses ("custom").</summary>
    public class WorkflowCustomActionTests : IDisposable
    {
        /// <summary>
        /// Submitted → Review: "Approve" goes through api/inspection/approve, "Note" only has its own dialog →
        /// Generate (own API) → Approved, whose "Reject" after-end action has its own API endpoint.
        /// </summary>
        private const string Definition = """
        {
          "schemaVersion": 1,
          "code": "TEST_SERVICE_WF",
          "nodes": [
            { "id": "trigger", "type": "applicationSubmitted", "name": "Submitted" },
            { "id": "review", "type": "review", "name": "Review", "params": {
                "assign": { "by": "role", "roles": ["HQ Official"], "zoneLevel": "State", "strategy": "pool" },
                "actions": [
                  { "key": "approve", "kind": "wired", "label": "Approve", "finalApproval": true,
                    "custom": { "submitUrl": "/Inspection/Approve", "apiUrl": "api/inspection/approve" } },
                  { "key": "note", "kind": "wired", "label": "Note", "finalApproval": true,
                    "custom": { "formUrl": "/Inspection/NoteForm" } }
                ] } },
            { "id": "generate", "type": "generateDocument", "name": "Generate", "params": {
                "documentLabel": "Licence",
                "assign": { "by": "role", "roles": ["HQ Official"], "zoneLevel": "State", "strategy": "pool" },
                "custom": { "apiUrl": "api/licence/generate" } } },
            { "id": "approved", "type": "end", "name": "Approved", "params": {
                "outcome": "Approved",
                "afterEndActions": [
                  { "key": "reject", "label": "Reject", "behaviour": "status", "outcome": "Rejected", "roles": ["HQ Official"],
                    "custom": { "apiUrl": "api/licence/reject" } }
                ] } }
          ],
          "connections": [
            { "from": "trigger", "output": "next", "to": "review" },
            { "from": "review", "output": "approve", "to": "generate" },
            { "from": "review", "output": "note", "to": "generate" },
            { "from": "generate", "output": "generated", "to": "approved" }
          ]
        }
        """;

        private readonly WorkflowTestHost _host = new();

        public WorkflowCustomActionTests()
        {
            AddStandardUsers(_host.Directory);
        }

        public void Dispose() => _host.Dispose();

        private async Task StartAsync()
        {
            _host.Subjects.Add("app", Applicant);
            var service = await _host.PublishServiceAsync(Definition);
            using var scope = _host.Scope();
            var started = await _host.Get<IWorkflowEngine>(scope).StartAsync(service, "app", WorkflowTestHost.Actor(Applicant));
            Assert.True(started.Success, started.Message);
        }

        private async Task<TaskDetailDto> TaskForAsync(string user)
        {
            using var scope = _host.Scope();
            return (await _host.Get<IWorkflowQueryService>(scope).GetActionableTaskAsync("app", user)).Data!;
        }

        private async Task<WorkflowResult<ActionOutcomeDto>> ActAsync(string key, bool fromOwnEndpoint)
        {
            var task = await TaskForAsync(Hq1);
            using var scope = _host.Scope();
            return await _host.Get<IWorkflowEngine>(scope).ExecuteActionAsync(
                new ExecuteActionRequest { TaskId = task.Task.TaskId, ActionKey = key, FromOwnEndpoint = fromOwnEndpoint },
                WorkflowTestHost.Actor(Hq1));
        }

        [Fact]
        public async Task Custom_addresses_are_offered_with_the_action()
        {
            await StartAsync();

            var actions = (await TaskForAsync(Hq1)).Actions;
            var approve = actions.Single(a => a.Key == "approve");
            Assert.Equal("/Inspection/Approve", approve.Custom!.SubmitUrl);
            Assert.Equal("api/inspection/approve", approve.Custom.ApiUrl);
            Assert.Equal("/Inspection/NoteForm", actions.Single(a => a.Key == "note").Custom!.FormUrl);
        }

        [Fact]
        public async Task An_action_with_its_own_api_endpoint_is_refused_by_the_built_in_one()
        {
            await StartAsync();

            var refused = await ActAsync("approve", fromOwnEndpoint: false);
            Assert.False(refused.Success);
            Assert.Equal(WorkflowErrorCode.InvalidState, refused.ErrorCode);
            Assert.Contains("api/inspection/approve", refused.Message);

            Assert.True((await ActAsync("approve", fromOwnEndpoint: true)).Success);
        }

        [Fact]
        public async Task An_action_with_only_its_own_dialog_still_uses_the_built_in_endpoint()
        {
            await StartAsync();
            Assert.True((await ActAsync("note", fromOwnEndpoint: false)).Success);
        }

        [Fact]
        public async Task Generation_and_after_end_actions_honour_their_own_endpoint()
        {
            await StartAsync();
            Assert.True((await ActAsync("approve", fromOwnEndpoint: true)).Success);
            Assert.Equal("api/licence/generate", (await TaskForAsync(Hq1)).GenerateCustom!.ApiUrl);

            using (var scope = _host.Scope())
            {
                var engine = _host.Get<IWorkflowEngine>(scope);
                var refused = await engine.CompleteGenerationAsync(new SubjectSignalRequest { SubjectId = "app" }, WorkflowTestHost.Actor(Hq1));
                Assert.Equal(WorkflowErrorCode.InvalidState, refused.ErrorCode);
                var generated = await engine.CompleteGenerationAsync(
                    new SubjectSignalRequest { SubjectId = "app", Reference = "LIC-1", FromOwnEndpoint = true }, WorkflowTestHost.Actor(Hq1));
                Assert.True(generated.Success, generated.Message);
                Assert.Equal(WfStatus.Approved, generated.Data!.Status);
            }

            using (var scope = _host.Scope())
            {
                var reject = Assert.Single(await _host.Get<IWorkflowQueryService>(scope).GetEndActionsAsync("app", Hq1));
                Assert.Equal("api/licence/reject", reject.Custom!.ApiUrl);

                var engine = _host.Get<IWorkflowEngine>(scope);
                var request = new EndActionRequest { SubjectId = "app", ActionKey = "reject", Remarks = "Wrong licence" };
                Assert.Equal(WorkflowErrorCode.InvalidState, (await engine.ExecuteEndActionAsync(request, WorkflowTestHost.Actor(Hq1))).ErrorCode);
                request.FromOwnEndpoint = true;
                var rejected = await engine.ExecuteEndActionAsync(request, WorkflowTestHost.Actor(Hq1));
                Assert.True(rejected.Success, rejected.Message);
                Assert.Equal(WfStatus.Rejected, rejected.Data!.Status);
            }
        }

        [Fact]
        public void The_own_endpoint_flag_cannot_be_posted_by_a_client()
        {
            var request = JsonSerializer.Deserialize<ExecuteActionRequest>("""{ "actionKey": "approve", "fromOwnEndpoint": true }""",
                new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
            Assert.False(request.FromOwnEndpoint);
        }

        [Theory]
        [InlineData("\"formUrl\": \"https://evil.example/form\"", "dialog form address")]
        [InlineData("\"submitUrl\": \"//evil.example/post\"", "submit address")]
        [InlineData("\"apiUrl\": \"/api/inspection/approve\"", "API endpoint must start with api/")]
        [InlineData("\"apiUrl\": \"api/../admin\"", "API endpoint must start with api/")]
        public void Custom_addresses_must_stay_inside_the_application(string custom, string message)
        {
            var json = Definition.Replace("\"submitUrl\": \"/Inspection/Approve\", \"apiUrl\": \"api/inspection/approve\"", custom);
            using var scope = _host.Scope();
            var result = _host.Get<IWorkflowDefinitionService>(scope).Validate(json);
            Assert.False(result.IsValid);
            Assert.Contains(result.Issues, i => i.Message.Contains(message));
        }
    }
}
