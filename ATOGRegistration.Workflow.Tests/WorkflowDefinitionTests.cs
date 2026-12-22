using ATOGRegistration.Workflow.Interfaces;
using ATOGRegistration.Workflow.Models.Dtos;
using ATOGRegistration.Workflow.Models.Dtos.Definitions;
using ATOGRegistration.Workflow.Models.Dtos.Runtime;
using ATOGRegistration.Workflow.Models.Enums;
using ATOGRegistration.Workflow.Tests.Infrastructure;
using static ATOGRegistration.Workflow.Tests.Infrastructure.TestWorkflows;

namespace ATOGRegistration.Workflow.Tests
{
    public class WorkflowDefinitionTests : IDisposable
    {
        private readonly WorkflowTestHost _host = new();

        public void Dispose() => _host.Dispose();

        private ValidationResultDto Validate(string json)
        {
            using var scope = _host.Scope();
            return _host.Get<IWorkflowDefinitionService>(scope).Validate(json);
        }

        private static void AssertError(ValidationResultDto result, string fragment) =>
            Assert.Contains(result.Issues, i => i.Severity == ValidationSeverity.Error
                && i.Message.Contains(fragment, StringComparison.OrdinalIgnoreCase));

        [Fact]
        public void Sample_workflows_are_valid()
        {
            var licence = Validate(ThreeLevelLicence);
            Assert.True(licence.IsValid, string.Join(" | ", licence.Issues.Select(i => i.Message)));

            var condition = Validate(ConditionRouting);
            Assert.True(condition.IsValid, string.Join(" | ", condition.Issues.Select(i => i.Message)));
        }

        [Fact]
        public void Missing_trigger_and_end_are_errors()
        {
            var result = Validate("""{ "nodes": [], "connections": [] }""");

            AssertError(result, "exactly one 'Application Submitted'");
            AssertError(result, "at least one End");
        }

        [Fact]
        public void Unconnected_action_output_is_an_error()
        {
            var json = ThreeLevelLicence.Replace("""{ "from": "lvl1",    "output": "rej",       "to": "rejected" },""", "");

            AssertError(Validate(json), "output 'rej' is not connected");
        }

        [Fact]
        public void Payment_reachable_without_final_approval_is_an_error()
        {
            var json = ThreeLevelLicence.Replace("\"finalApproval\": true", "\"finalApproval\": false");

            AssertError(Validate(json), "without a Final Approval");
        }

        [Fact]
        public void Review_without_assignee_or_actions_is_an_error()
        {
            var json = """
            {
              "nodes": [
                { "id": "t", "type": "applicationSubmitted", "name": "Start" },
                { "id": "r", "type": "review", "name": "Review", "params": { "assign": { "by": "role", "roles": [] }, "actions": [] } },
                { "id": "e", "type": "end", "name": "End", "params": { "outcome": "Approved" } }
              ],
              "connections": [ { "from": "t", "output": "next", "to": "r" } ]
            }
            """;
            var result = Validate(json);

            AssertError(result, "at least one role");
            AssertError(result, "at least one action");
        }

        [Fact]
        public void Automatic_loop_is_an_error()
        {
            var json = """
            {
              "nodes": [
                { "id": "t", "type": "applicationSubmitted", "name": "Start" },
                { "id": "a", "type": "notify", "name": "A", "params": { "message": "x" } },
                { "id": "b", "type": "notify", "name": "B", "params": { "message": "y" } },
                { "id": "c", "type": "condition", "name": "C",
                  "params": { "cases": [ { "key": "done", "when": { "field": "data.x", "op": "notEmpty" } } ] } },
                { "id": "e", "type": "end", "name": "End", "params": { "outcome": "Approved" } }
              ],
              "connections": [
                { "from": "t", "output": "next", "to": "a" },
                { "from": "a", "output": "next", "to": "b" },
                { "from": "b", "output": "next", "to": "c" },
                { "from": "c", "output": "done", "to": "e" },
                { "from": "c", "output": "default", "to": "a" }
              ]
            }
            """;

            AssertError(Validate(json), "form a loop");
        }

        private static string ButtonsWaiting(string forwardWaits, string reportWaits) => $$"""
            {
              "nodes": [
                { "id": "t", "type": "applicationSubmitted", "name": "Start" },
                { "id": "r", "type": "review", "name": "Verify", "params": { "assign": { "by": "role", "roles": ["Officer"] }, "actions": [
                  { "key": "report", "kind": "stay", "label": "Submit report", "enabledWhen": {{reportWaits}} },
                  { "key": "forward", "kind": "wired", "label": "Forward", "enabledWhen": {{forwardWaits}} } ] } },
                { "id": "e", "type": "end", "name": "End", "params": { "outcome": "Approved" } }
              ],
              "connections": [ { "from": "t", "output": "next", "to": "r" }, { "from": "r", "output": "forward", "to": "e" } ]
            }
            """;

        [Fact]
        public void Buttons_waiting_for_each_other_are_an_error()
        {
            var forward = """{ "all": [ { "field": "actions.report", "op": "notEmpty" } ] }""";
            Assert.DoesNotContain(Validate(ButtonsWaiting(forward, "null")).Issues, i => i.Message.Contains("wait for each other"));

            var report = """{ "field": "actions.forward", "op": "eq", "value": true }""";
            AssertError(Validate(ButtonsWaiting(forward, report)), "wait for each other");

            // Either way round is fine when the wait is one of several alternatives
            var reportOr = """{ "any": [ { "field": "actions.forward", "op": "notEmpty" }, { "field": "data.urgent", "op": "eq", "value": "yes" } ] }""";
            Assert.DoesNotContain(Validate(ButtonsWaiting(forward, reportOr)).Issues, i => i.Message.Contains("wait for each other"));
        }

        [Fact]
        public void A_button_checking_a_button_not_on_the_step_is_a_warning()
        {
            var forward = """{ "all": [ { "field": "actions.inspection", "op": "notEmpty" } ] }""";
            Assert.Contains(Validate(ButtonsWaiting(forward, "null")).Issues, i => i.Severity == ValidationSeverity.Warning
                && i.Message.Contains("'inspection', which is not on this step"));
        }

        [Fact]
        public void Unknown_step_type_and_bad_json_are_reported()
        {
            AssertError(Validate("""{ "nodes": [ { "id": "x", "type": "teleport", "name": "X" } ] }"""), "unknown step type");
            AssertError(Validate("{ not json"), "invalid");
        }

        [Fact]
        public async Task Publishing_a_new_version_keeps_running_instances_on_their_version()
        {
            AddStandardUsers(_host.Directory);
            _host.Subjects.Add("old", Applicant);
            _host.Subjects.Add("new", Applicant);
            var service = await _host.PublishServiceAsync(ThreeLevelLicence);

            using var scope = _host.Scope();
            var engine = _host.Get<IWorkflowEngine>(scope);
            var definitions = _host.Get<IWorkflowDefinitionService>(scope);

            Assert.True((await engine.StartAsync(service, "old", WorkflowTestHost.Actor(Applicant))).Success);

            // v2: block verification is renamed
            var draft = await definitions.CreateNewVersionAsync("TEST_SERVICE_WF", WorkflowTestHost.Admin);
            Assert.Equal(2, draft.Data!.Version);
            Assert.Equal(WfDefinitionStatus.Draft, draft.Data.Status);

            var saved = await definitions.SaveDraftAsync(draft.Data.Id, new SaveDefinitionRequest
            {
                Name = draft.Data.Name,
                DefinitionJson = draft.Data.DefinitionJson.Replace("Block Verification", "Block Verification v2"),
                RowVersion = draft.Data.RowVersion
            }, WorkflowTestHost.Admin);
            Assert.True(saved.Success, saved.Message);
            Assert.True((await definitions.PublishAsync(draft.Data.Id, WorkflowTestHost.Admin)).Success);

            Assert.True((await engine.StartAsync(service, "new", WorkflowTestHost.Actor(Applicant))).Success);

            Assert.Equal("Block Verification", (await _host.SingleOpenTaskAsync("old")).NodeName);
            Assert.Equal("Block Verification v2", (await _host.SingleOpenTaskAsync("new")).NodeName);

            var versions = await definitions.GetVersionsAsync("TEST_SERVICE_WF");
            Assert.Single(versions, v => v.IsLatestPublished);
            Assert.True(versions.Single(v => v.IsLatestPublished).Version == 2);

            // Published versions are read-only
            var editPublished = await definitions.SaveDraftAsync(draft.Data.Id, new SaveDefinitionRequest
            {
                Name = "x",
                DefinitionJson = draft.Data.DefinitionJson
            }, WorkflowTestHost.Admin);
            Assert.Equal(WorkflowErrorCode.InvalidState, editPublished.ErrorCode);
        }

        [Fact]
        public async Task Invalid_draft_cannot_be_published()
        {
            using var scope = _host.Scope();
            var definitions = _host.Get<IWorkflowDefinitionService>(scope);
            var created = await definitions.CreateAsync(new CreateDefinitionRequest
            {
                Code = "BROKEN",
                Name = "Broken",
                DefinitionJson = """{ "nodes": [], "connections": [] }"""
            }, WorkflowTestHost.Admin);

            var publish = await definitions.PublishAsync(created.Data!.Id, WorkflowTestHost.Admin);

            Assert.Equal(WorkflowErrorCode.Validation, publish.ErrorCode);
        }

        [Fact]
        public async Task New_workflow_starts_from_a_valid_starter_graph()
        {
            using var scope = _host.Scope();
            var definitions = _host.Get<IWorkflowDefinitionService>(scope);

            var created = await definitions.CreateAsync(new CreateDefinitionRequest { Code = "STARTER", Name = "Starter" }, WorkflowTestHost.Admin);

            Assert.True(created.Success, created.Message);
            Assert.True(definitions.Validate(created.Data!.DefinitionJson).IsValid);
            Assert.Contains(definitions.GetNodeTypes(), t => t.Type == "review");
        }

        [Fact]
        public async Task Unused_published_workflow_can_be_deleted()
        {
            using var scope = _host.Scope();
            var definitions = _host.Get<IWorkflowDefinitionService>(scope);
            var created = await definitions.CreateAsync(new CreateDefinitionRequest { Code = "UNUSED", Name = "Unused" }, WorkflowTestHost.Admin);
            Assert.True((await definitions.PublishAsync(created.Data!.Id, WorkflowTestHost.Admin)).Success);
            Assert.False((await definitions.GetAsync(created.Data.Id)).Data!.IsInUse);

            var deleted = await definitions.DeleteAsync("UNUSED");

            Assert.True(deleted.Success, deleted.Message);
            Assert.Empty(await definitions.GetVersionsAsync("UNUSED"));
        }

        [Fact]
        public async Task Used_workflow_and_version_cannot_be_deleted()
        {
            AddStandardUsers(_host.Directory);
            _host.Subjects.Add("app", Applicant);
            var service = await _host.PublishServiceAsync(ThreeLevelLicence);

            using var scope = _host.Scope();
            var definitions = _host.Get<IWorkflowDefinitionService>(scope);
            Assert.True((await _host.Get<IWorkflowEngine>(scope).StartAsync(service, "app", WorkflowTestHost.Actor(Applicant))).Success);
            var version = (await definitions.GetVersionsAsync("TEST_SERVICE_WF")).Single();

            Assert.True(version.IsInUse);
            Assert.Equal(WorkflowErrorCode.InvalidState, (await definitions.DeleteVersionAsync(version.Id)).ErrorCode);
            Assert.Equal(WorkflowErrorCode.InvalidState, (await definitions.DeleteAsync("TEST_SERVICE_WF")).ErrorCode);
        }

        [Fact]
        public async Task Deleting_the_live_version_makes_the_previous_one_live()
        {
            await _host.PublishServiceAsync(ThreeLevelLicence);

            using var scope = _host.Scope();
            var definitions = _host.Get<IWorkflowDefinitionService>(scope);
            var v2 = await definitions.CreateNewVersionAsync("TEST_SERVICE_WF", WorkflowTestHost.Admin);
            Assert.True((await definitions.PublishAsync(v2.Data!.Id, WorkflowTestHost.Admin)).Success);

            var deleted = await definitions.DeleteVersionAsync(v2.Data.Id);

            Assert.True(deleted.Success, deleted.Message);
            var remaining = Assert.Single(await definitions.GetVersionsAsync("TEST_SERVICE_WF"));
            Assert.Equal(1, remaining.Version);
            Assert.True(remaining.IsLatestPublished);

            // The only published version of a workflow a service uses cannot go
            Assert.Equal(WorkflowErrorCode.InvalidState, (await definitions.DeleteVersionAsync(remaining.Id)).ErrorCode);
        }
    }

    public class WorkflowInboxTests : IDisposable
    {
        private readonly WorkflowTestHost _host = new();

        public WorkflowInboxTests()
        {
            AddStandardUsers(_host.Directory);
            _host.Subjects.Add("app-1", Applicant, blockId: 1);
        }

        public void Dispose() => _host.Dispose();

        private async Task<WorkflowPage<InboxItemDto>> InboxAsync(string userId, InboxView view)
        {
            using var scope = _host.Scope();
            return await _host.Get<IWorkflowQueryService>(scope).GetInboxAsync(new InboxQuery { View = view }, userId);
        }

        [Fact]
        public async Task Pool_shows_tasks_only_to_eligible_officers_in_the_zone()
        {
            var service = await _host.PublishServiceAsync(ThreeLevelLicence);
            using (var scope = _host.Scope())
                await _host.Get<IWorkflowEngine>(scope).StartAsync(service, "app-1", WorkflowTestHost.Actor(Applicant));

            Assert.Equal(1, (await InboxAsync(Inspector1, InboxView.Pool)).TotalCount);
            Assert.Equal(1, (await InboxAsync(Inspector2, InboxView.Pool)).TotalCount);
            Assert.Equal(0, (await InboxAsync(InspectorOtherBlock, InboxView.Pool)).TotalCount);
            Assert.Equal(0, (await InboxAsync(Swo, InboxView.Pool)).TotalCount);
        }

        [Fact]
        public async Task Pool_task_offers_its_actions_to_every_eligible_officer()
        {
            var service = await _host.PublishServiceAsync(ThreeLevelLicence);
            Guid taskId;
            using (var scope = _host.Scope())
            {
                await _host.Get<IWorkflowEngine>(scope).StartAsync(service, "app-1", WorkflowTestHost.Actor(Applicant));
                taskId = (await _host.SingleOpenTaskAsync("app-1")).Id;
            }

            using var queryScope = _host.Scope();
            var query = _host.Get<IWorkflowQueryService>(queryScope);

            foreach (var inspector in new[] { Inspector1, Inspector2 })
            {
                var detail = await query.GetTaskAsync(taskId, inspector);
                Assert.True(detail.Data!.CanAct);
                Assert.Equal(new[] { "fwd", "toApp", "rej" }, detail.Data.Actions.Select(a => a.Key));
            }

            var otherBlock = await query.GetTaskAsync(taskId, InspectorOtherBlock);
            Assert.False(otherBlock.Data!.CanAct);
            Assert.Empty(otherBlock.Data.Actions);
        }

        [Fact]
        public async Task Actionable_task_is_offered_to_the_right_user_with_the_remarks_that_sent_it()
        {
            var service = await _host.PublishServiceAsync(ThreeLevelLicence);
            using var scope = _host.Scope();
            var engine = _host.Get<IWorkflowEngine>(scope);
            var query = _host.Get<IWorkflowQueryService>(scope);
            await engine.StartAsync(service, "app-1", WorkflowTestHost.Actor(Applicant));

            var pool = (await query.GetActionableTaskAsync("app-1", Inspector1)).Data;
            Assert.NotNull(pool);
            Assert.Null(pool!.Task.AssignedToId); // waiting in the block pool
            Assert.Null((await query.GetActionableTaskAsync("app-1", InspectorOtherBlock)).Data);

            await engine.ExecuteActionAsync(new ExecuteActionRequest { TaskId = pool.Task.TaskId, ActionKey = "fwd" }, WorkflowTestHost.Actor(Inspector1));
            var swoTask = (await query.GetActionableTaskAsync("app-1", Swo)).Data!;
            Assert.Equal(Swo, swoTask.Task.AssignedToId); // assigned directly
            await engine.ExecuteActionAsync(new ExecuteActionRequest { TaskId = swoTask.Task.TaskId, ActionKey = "back", Remarks = "Photo unclear" }, WorkflowTestHost.Actor(Swo));

            var returned = (await query.GetActionableTaskAsync("app-1", Inspector1)).Data!;
            Assert.Equal("Photo unclear", returned.LastRemarks);
            Assert.Equal("Return to Sender", returned.LastRemarksAction);
            Assert.Null((await query.GetActionableTaskAsync("app-1", Inspector2)).Data); // went back to insp1 only
        }

        [Fact]
        public async Task Candidates_list_eligible_officers_for_consult_and_transfer()
        {
            var service = await _host.PublishServiceAsync(ThreeLevelLicence);
            using var scope = _host.Scope();
            var engine = _host.Get<IWorkflowEngine>(scope);
            var query = _host.Get<IWorkflowQueryService>(scope);
            await engine.StartAsync(service, "app-1", WorkflowTestHost.Actor(Applicant));
            var t1 = await _host.SingleOpenTaskAsync("app-1");
            await engine.ExecuteActionAsync(new ExecuteActionRequest { TaskId = t1.Id, ActionKey = "fwd" }, WorkflowTestHost.Actor(Inspector1));

            var swoTask = await _host.SingleOpenTaskAsync("app-1");
            var consult = await query.GetActionCandidatesAsync(swoTask.Id, "consult", Swo);
            Assert.Equal(new[] { Hq1, Hq2 }, consult.Data!.Select(u => u.UserId).OrderBy(x => x));

            await engine.ExecuteActionAsync(new ExecuteActionRequest { TaskId = swoTask.Id, ActionKey = "fwd" }, WorkflowTestHost.Actor(Swo));
            var hqTask = await _host.SingleOpenTaskAsync("app-1");
            var transfer = await query.GetActionCandidatesAsync(hqTask.Id, "transfer", Hq1);
            Assert.Equal(new[] { Hq2 }, transfer.Data!.Select(u => u.UserId));
        }

        [Fact]
        public async Task Transfer_can_target_a_role_or_one_user_instead_of_the_step()
        {
            const string original = "\"label\": \"Transfer\" }";
            var toSwo = ThreeLevelLicence.Replace(original,
                "\"label\": \"Transfer\", \"transferTo\": { \"by\": \"role\", \"roles\": [\"SWO\"], \"zoneLevel\": \"State\" } }");
            Assert.NotEqual(ThreeLevelLicence, toSwo);
            var service = await _host.PublishServiceAsync(toSwo);
            using var scope = _host.Scope();
            var engine = _host.Get<IWorkflowEngine>(scope);
            var query = _host.Get<IWorkflowQueryService>(scope);
            await engine.StartAsync(service, "app-1", WorkflowTestHost.Actor(Applicant));
            await engine.ExecuteActionAsync(new ExecuteActionRequest { TaskId = (await _host.SingleOpenTaskAsync("app-1")).Id, ActionKey = "fwd" }, WorkflowTestHost.Actor(Inspector1));
            await engine.ExecuteActionAsync(new ExecuteActionRequest { TaskId = (await _host.SingleOpenTaskAsync("app-1")).Id, ActionKey = "fwd" }, WorkflowTestHost.Actor(Swo));

            var hqTask = await _host.SingleOpenTaskAsync("app-1");
            var candidates = await query.GetActionCandidatesAsync(hqTask.Id, "transfer", Hq1);
            Assert.Equal(new[] { Swo }, candidates.Data!.Select(u => u.UserId));

            // Not in the transfer role: refused, even though eligible for the step
            var refused = await engine.ExecuteActionAsync(new ExecuteActionRequest { TaskId = hqTask.Id, ActionKey = "transfer", TargetUserId = Hq2 }, WorkflowTestHost.Actor(Hq1));
            Assert.False(refused.Success);

            var moved = await engine.ExecuteActionAsync(new ExecuteActionRequest { TaskId = hqTask.Id, ActionKey = "transfer", TargetUserId = Swo }, WorkflowTestHost.Actor(Hq1));
            Assert.True(moved.Success, moved.Message);
            Assert.NotNull((await query.GetActionableTaskAsync("app-1", Swo)).Data);
        }

        [Fact]
        public async Task Return_to_sender_is_hidden_until_there_is_a_sender()
        {
            var service = await _host.PublishServiceAsync(ThreeLevelLicence);
            using var scope = _host.Scope();
            var engine = _host.Get<IWorkflowEngine>(scope);
            await engine.StartAsync(service, "app-1", WorkflowTestHost.Actor(Applicant));
            var first = await _host.SingleOpenTaskAsync("app-1");
            await engine.ExecuteActionAsync(new ExecuteActionRequest { TaskId = first.Id, ActionKey = "fwd" }, WorkflowTestHost.Actor(Inspector1));

            var swoTask = await _host.SingleOpenTaskAsync("app-1");
            using var queryScope = _host.Scope();
            var detail = await _host.Get<IWorkflowQueryService>(queryScope).GetTaskAsync(swoTask.Id, Swo);

            Assert.Contains(detail.Data!.Actions, a => a.Key == "back");

            var timeline = await _host.Get<IWorkflowQueryService>(queryScope).GetTimelineAsync("app-1");
            Assert.Contains(timeline, e => e.EventType == "Started");
            Assert.Contains(timeline, e => e.ActionKey == "fwd" && e.ActorId == Inspector1);
        }
    }
}
