using ATOGRegistration.Workflow.Interfaces;
using ATOGRegistration.Workflow.Models.Dtos;
using ATOGRegistration.Workflow.Models.Dtos.Definitions;
using ATOGRegistration.Workflow.Models.Dtos.Migration;
using ATOGRegistration.Workflow.Models.Dtos.Runtime;
using ATOGRegistration.Workflow.Models.Enums;
using ATOGRegistration.Workflow.Tests.Infrastructure;
using static ATOGRegistration.Workflow.Tests.Infrastructure.TestWorkflows;

namespace ATOGRegistration.Workflow.Tests
{
    public class WorkflowVersionUpgradeTests : IDisposable
    {
        private const string Code = "TEST_SERVICE_WF";

        /// <summary>Submitted → Review (HQ) → Approved.</summary>
        private const string V1 = """
        {
          "schemaVersion": 1,
          "code": "TEST_SERVICE_WF",
          "nodes": [
            { "id": "trigger", "type": "applicationSubmitted", "name": "Submitted" },
            { "id": "review", "type": "review", "name": "Review", "params": {
                "assign": { "by": "role", "roles": ["HQ Official"], "zoneLevel": "State", "strategy": "pool" },
                "actions": [ { "key": "approve", "kind": "wired", "label": "Approve", "finalApproval": true } ] } },
            { "id": "approved", "type": "end", "name": "Approved", "params": { "outcome": "Approved" } }
          ],
          "connections": [
            { "from": "trigger", "output": "next", "to": "review" },
            { "from": "review", "output": "approve", "to": "approved" }
          ]
        }
        """;

        private readonly WorkflowTestHost _host = new();
        private string _service = string.Empty;

        public WorkflowVersionUpgradeTests()
        {
            AddStandardUsers(_host.Directory);
            _host.Subjects.Add("done", Applicant);
            _host.Subjects.Add("open", Applicant);
        }

        public void Dispose() => _host.Dispose();

        /// <summary>"done" finishes on v1, "open" waits at the v1 review; then v2 is published from <paramref name="v2"/>.</summary>
        private async Task ArrangeAsync(Func<string, string> v2)
        {
            _service = await _host.PublishServiceAsync(V1);
            using (var scope = _host.Scope())
            {
                var engine = _host.Get<IWorkflowEngine>(scope);
                Assert.True((await engine.StartAsync(_service, "done", WorkflowTestHost.Actor(Applicant))).Success);
                Assert.True((await engine.StartAsync(_service, "open", WorkflowTestHost.Actor(Applicant))).Success);
            }
            var task = await _host.SingleOpenTaskAsync("done");
            using (var scope = _host.Scope())
            {
                var approved = await _host.Get<IWorkflowEngine>(scope).ExecuteActionAsync(
                    new ExecuteActionRequest { TaskId = task.Id, ActionKey = "approve" }, WorkflowTestHost.Actor(Hq1));
                Assert.True(approved.Success, approved.Message);
            }

            using (var scope = _host.Scope())
            {
                var definitions = _host.Get<IWorkflowDefinitionService>(scope);
                var draft = await definitions.CreateNewVersionAsync(Code, WorkflowTestHost.Admin);
                var saved = await definitions.SaveDraftAsync(draft.Data!.Id, new SaveDefinitionRequest
                {
                    Name = draft.Data.Name,
                    DefinitionJson = v2(V1)
                }, WorkflowTestHost.Admin);
                Assert.True(saved.Success, saved.Message);
                var published = await definitions.PublishAsync(draft.Data.Id, WorkflowTestHost.Admin);
                Assert.True(published.Success, published.Message);
            }
        }

        private async Task<VersionUpgradeOverviewDto> OverviewAsync()
        {
            using var scope = _host.Scope();
            var overview = await _host.Get<IWorkflowMigrationService>(scope).GetUpgradeOverviewAsync(Code);
            Assert.True(overview.Success, overview.Message);
            return overview.Data!;
        }

        private async Task<WorkflowResult<VersionUpgradeResult>> UpgradeAsync(VersionUpgradeOverviewDto overview, Func<VersionUpgradeGroupDto, string?>? target = null, int batchSize = 50)
        {
            using var scope = _host.Scope();
            return await _host.Get<IWorkflowMigrationService>(scope).UpgradeBatchAsync(new VersionUpgradeRequest
            {
                Code = Code,
                BatchSize = batchSize,
                Mappings = overview.Groups.Select(g => new VersionUpgradeMapping
                {
                    FromDefinitionId = g.FromDefinitionId,
                    NodeId = g.NodeId,
                    IsFinished = g.IsFinished,
                    TargetNodeId = (target ?? (x => x.SuggestedNodeId))(g) ?? string.Empty
                }).ToList()
            }, WorkflowTestHost.Admin);
        }

        [Fact]
        public async Task Same_steps_are_suggested_and_applications_move_keeping_their_state()
        {
            // v2 adds an after-end action on Approved
            await ArrangeAsync(json => json.Replace("""{ "outcome": "Approved" }""",
                """{ "outcome": "Approved", "afterEndActions": [ { "key": "cancel", "label": "Cancel", "outcome": "Cancelled", "roles": ["HQ Official"] } ] }"""));
            var openTask = await _host.SingleOpenTaskAsync("open");

            var overview = await OverviewAsync();
            Assert.Equal(2, overview.TargetVersion);
            Assert.Equal(2, overview.Total);
            Assert.All(overview.Groups, g => Assert.Equal(g.NodeId, g.SuggestedNodeId));

            var result = await UpgradeAsync(overview);
            Assert.True(result.Success, result.Message);
            Assert.Equal(2, result.Data!.Upgraded);
            Assert.Equal(0, result.Data.Remaining);

            // Finished: outcome kept, v2's after-end actions available
            var done = await _host.InstanceAsync("done");
            Assert.Equal(overview.TargetDefinitionId, done.DefinitionId);
            Assert.Equal(WfStatus.Approved, done.Status);
            using (var scope = _host.Scope())
                Assert.Single(await _host.Get<IWorkflowQueryService>(scope).GetEndActionsAsync("done", Hq1));

            // In progress at the same step: the same task carries on
            Assert.Equal(overview.TargetDefinitionId, (await _host.InstanceAsync("open")).DefinitionId);
            Assert.Equal(openTask.Id, (await _host.SingleOpenTaskAsync("open")).Id);

            using (var scope = _host.Scope())
            {
                var timeline = await _host.Get<IWorkflowQueryService>(scope).GetTimelineAsync("open");
                Assert.Contains(timeline, t => t.EventType == "VersionUpgraded");
            }
        }

        [Fact]
        public async Task Same_step_tasks_take_the_new_versions_assignment()
        {
            // v2 hands the review to another role
            await ArrangeAsync(json => json.Replace("\"roles\": [\"HQ Official\"]", "\"roles\": [\"Inspectors\"]"));
            var openTask = await _host.SingleOpenTaskAsync("open");

            var result = await UpgradeAsync(await OverviewAsync());
            Assert.True(result.Success, result.Message);

            var task = await _host.SingleOpenTaskAsync("open");
            Assert.Equal(openTask.Id, task.Id);
            Assert.Equal("|Inspectors|", task.AssignedRoles);

            using var scope = _host.Scope();
            var queries = _host.Get<IWorkflowQueryService>(scope);
            Assert.NotNull((await queries.GetActionableTaskAsync("open", Inspector1)).Data);
            Assert.Null((await queries.GetActionableTaskAsync("open", Hq1)).Data);
        }

        [Fact]
        public async Task Removed_steps_need_a_target_and_move_like_an_admin_move()
        {
            // v2 renames the review step id, so "review" no longer exists
            await ArrangeAsync(json => json
                .Replace("\"id\": \"review\"", "\"id\": \"hq_review\"")
                .Replace("\"to\": \"review\"", "\"to\": \"hq_review\"")
                .Replace("\"from\": \"review\"", "\"from\": \"hq_review\""));
            var oldTask = await _host.SingleOpenTaskAsync("open");

            var overview = await OverviewAsync();
            var open = overview.Groups.Single(g => !g.IsFinished);
            Assert.Null(open.SuggestedNodeId);

            var missing = await UpgradeAsync(overview);
            Assert.Equal(WorkflowErrorCode.Validation, missing.ErrorCode);
            Assert.Equal(open.FromDefinitionId, (await _host.InstanceAsync("open")).DefinitionId); // nothing moved

            var checkOnly = await UpgradeAsync(overview, g => g.IsFinished ? g.SuggestedNodeId : "hq_review", batchSize: 0);
            Assert.True(checkOnly.Success, checkOnly.Message);
            Assert.Equal(2, checkOnly.Data!.Remaining);

            var result = await UpgradeAsync(overview, g => g.IsFinished ? g.SuggestedNodeId : "hq_review");
            Assert.True(result.Success, result.Message);

            var task = await _host.SingleOpenTaskAsync("open");
            Assert.NotEqual(oldTask.Id, task.Id);
            Assert.Equal("hq_review", task.NodeId);
        }

        [Fact]
        public async Task Finished_applications_only_move_to_end_steps()
        {
            await ArrangeAsync(json => json.Replace("\"name\": \"Review\"", "\"name\": \"Review v2\""));
            var overview = await OverviewAsync();

            var result = await UpgradeAsync(overview, g => "review");

            Assert.Equal(WorkflowErrorCode.Validation, result.ErrorCode);
            Assert.Contains("not an End step", result.Message);
        }
    }
}
