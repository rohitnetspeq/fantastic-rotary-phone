using Microsoft.EntityFrameworkCore;
using ATOGRegistration.Workflow.Data;
using ATOGRegistration.Workflow.Interfaces;
using ATOGRegistration.Workflow.Models.Dtos.Runtime;
using ATOGRegistration.Workflow.Models.Enums;
using ATOGRegistration.Workflow.Tests.Infrastructure;
using static ATOGRegistration.Workflow.Tests.Infrastructure.TestWorkflows;

namespace ATOGRegistration.Workflow.Tests
{
    /// <summary>Waiting Period: waits some days from arrival or from date fields; officers may end it early.</summary>
    public class WorkflowWaitPeriodTests : IDisposable
    {
        private const string SubjectId = "app-1";

        private readonly WorkflowTestHost _host = new();

        public WorkflowWaitPeriodTests() => AddStandardUsers(_host.Directory);

        public void Dispose() => _host.Dispose();

        /// <summary>Submitted → 20-day objection period → NOC check → approved; HQ may record an objection → objection review.</summary>
        private static string Period(string countFrom = "arrival", string dateFields = "[]", bool early = true) => $$"""
        {
          "schemaVersion": 1,
          "nodes": [
            { "id": "trigger", "type": "applicationSubmitted", "name": "Application Submitted" },
            { "id": "period", "type": "waitPeriod", "name": "Objection Period",
              "params": { "days": 20, "countFrom": "{{countFrom}}", "dateFields": {{dateFields}},
                          "assign": { "by": "role", "roles": ["HQ Official"], "zoneLevel": "State" },
                          "actions": [ {{(early ? "{ \"key\": \"objection\", \"kind\": \"wired\", \"label\": \"Record objection\", \"remarksMode\": \"required\" }" : "")}} ] } },
            { "id": "noc", "type": "review", "name": "NOC Check",
              "params": { "assign": { "by": "role", "roles": ["HQ Official"], "zoneLevel": "State" },
                          "actions": [ { "key": "approve", "kind": "wired", "label": "Approve", "finalApproval": true } ] } },
            { "id": "objection", "type": "review", "name": "Verify Objection",
              "params": { "assign": { "by": "role", "roles": ["HQ Official"], "zoneLevel": "State" },
                          "actions": [ { "key": "resolved", "kind": "wired", "label": "Resolved" } ] } },
            { "id": "done", "type": "end", "name": "Approved", "params": { "outcome": "Approved" } }
          ],
          "connections": [
            { "from": "trigger", "output": "next", "to": "period" },
            { "from": "period", "output": "elapsed", "to": "noc" },
            {{(early ? "{ \"from\": \"period\", \"output\": \"objection\", \"to\": \"objection\" }," : "")}}
            { "from": "objection", "output": "resolved", "to": "noc" },
            { "from": "noc", "output": "approve", "to": "done" }
          ]
        }
        """;

        private async Task StartAsync(string json, string? dataJson = null)
        {
            _host.Subjects.Add(SubjectId, Applicant, dataJson: dataJson);
            var service = await _host.PublishServiceAsync(json);
            using var scope = _host.Scope();
            var started = await _host.Get<IWorkflowEngine>(scope).StartAsync(service, SubjectId, WorkflowTestHost.Actor(Applicant));
            Assert.True(started.Success, started.Message);
        }

        private async Task<int> ElapseAsync()
        {
            using var scope = _host.Scope();
            return await _host.Get<IWorkflowEngine>(scope).ElapseWaitingPeriodsAsync();
        }

        private async Task SetElapsesOnAsync(DateTime value)
        {
            using var scope = _host.Scope();
            await _host.Get<WorkflowDbContext>(scope).utblWfTasks
                .Where(t => t.Instance.SubjectId == SubjectId && t.IsTimer)
                .ExecuteUpdateAsync(s => s.SetProperty(t => t.ElapsesOn, value));
        }

        private static DateTime LocalDateUtc(int year, int month, int day) =>
            DateTime.SpecifyKind(new DateTime(year, month, day), DateTimeKind.Local).ToUniversalTime();

        [Fact]
        public async Task It_waits_the_days_from_arrival_then_moves_on_by_itself()
        {
            await StartAsync(Period());

            var task = await _host.SingleOpenTaskAsync(SubjectId);
            Assert.True(task.IsTimer);
            Assert.Equal(WfTaskType.Official, task.TaskType);
            Assert.Null(task.DueOn); // no overdue reminders for a timer
            Assert.InRange(task.ElapsesOn!.Value, DateTime.UtcNow.AddDays(20).AddMinutes(-5), DateTime.UtcNow.AddDays(20));
            Assert.Equal((WfStatus.UnderReview, "Objection Period"), ((await _host.InstanceAsync(SubjectId)).Status, (await _host.InstanceAsync(SubjectId)).CurrentNodeName));

            Assert.Equal(0, await ElapseAsync()); // not over yet

            await SetElapsesOnAsync(DateTime.UtcNow.AddMinutes(-1));
            Assert.Equal(1, await ElapseAsync());
            Assert.Equal("NOC Check", (await _host.InstanceAsync(SubjectId)).CurrentNodeName);

            using var scope = _host.Scope();
            var timeline = await _host.Get<IWorkflowQueryService>(scope).GetTimelineAsync(SubjectId);
            Assert.Contains(timeline, e => e.ActionLabel == "Waiting period ended" && e.ActorType == WfActorType.System);
        }

        [Fact]
        public async Task Without_early_actions_nobody_has_a_task_but_it_still_ends()
        {
            await StartAsync(Period(early: false));

            var task = await _host.SingleOpenTaskAsync(SubjectId);
            Assert.Equal((WfTaskType.External, (string?)null), (task.TaskType, task.AssignedToId));

            await SetElapsesOnAsync(DateTime.UtcNow.AddMinutes(-1));
            Assert.Equal(1, await ElapseAsync());
            Assert.Equal("NOC Check", (await _host.InstanceAsync(SubjectId)).CurrentNodeName);
        }

        [Fact]
        public async Task It_counts_from_the_latest_date_field()
        {
            var issued = DateTime.Today.AddDays(-3);
            var published = DateTime.Today.AddDays(-1);
            await StartAsync(Period("fields", """["data.noticeIssuedOn", "data.noticePublishedOn"]"""),
                $$"""{ "noticeIssuedOn": "{{issued:yyyy-MM-dd}}", "noticePublishedOn": "{{published:dd/MM/yyyy}}" }""");

            var task = await _host.SingleOpenTaskAsync(SubjectId);
            Assert.Equal(LocalDateUtc(published.Year, published.Month, published.Day).AddDays(20), task.ElapsesOn);

            using var scope = _host.Scope();
            var detail = (await _host.Get<IWorkflowQueryService>(scope).GetActionableTaskAsync(SubjectId, Hq1)).Data!;
            Assert.Contains($"ends on {published.AddDays(20):dd MMM yyyy}", detail.Instructions);
        }

        [Fact]
        public async Task It_waits_for_an_empty_date_then_counts_from_it()
        {
            await StartAsync(Period("fields", """["data.noticeIssuedOn", "data.noticePublishedOn"]"""),
                """{ "noticeIssuedOn": "2026-01-01" }""");

            var task = await _host.SingleOpenTaskAsync(SubjectId);
            Assert.Null(task.ElapsesOn);
            Assert.Equal(0, await ElapseAsync()); // still no published date

            // Recorded later, long ago enough that the period is already over
            _host.Subjects.Subjects[SubjectId].DataJson = """{ "noticeIssuedOn": "2026-01-01", "noticePublishedOn": "2026-01-05" }""";
            Assert.Equal(1, await ElapseAsync());
            Assert.Equal("NOC Check", (await _host.InstanceAsync(SubjectId)).CurrentNodeName);
        }

        [Fact]
        public async Task A_date_found_later_in_the_future_sets_the_end()
        {
            await StartAsync(Period("fields", """["data.noticePublishedOn"]"""));
            Assert.Null((await _host.SingleOpenTaskAsync(SubjectId)).ElapsesOn);

            var published = DateTime.Today;
            _host.Subjects.Subjects[SubjectId].DataJson = $$"""{ "noticePublishedOn": "{{published:yyyy-MM-dd}}" }""";
            Assert.Equal(0, await ElapseAsync());
            Assert.Equal(LocalDateUtc(published.Year, published.Month, published.Day).AddDays(20), (await _host.SingleOpenTaskAsync(SubjectId)).ElapsesOn);
        }

        [Fact]
        public async Task A_period_already_over_on_arrival_passes_straight_through()
        {
            await StartAsync(Period("fields", """["data.noticePublishedOn"]"""), """{ "noticePublishedOn": "2020-01-01" }""");
            Assert.Equal("NOC Check", (await _host.InstanceAsync(SubjectId)).CurrentNodeName);
        }

        [Fact]
        public async Task An_officer_ends_it_early_and_the_timer_stops()
        {
            await StartAsync(Period());
            var task = await _host.SingleOpenTaskAsync(SubjectId);

            using (var scope = _host.Scope())
            {
                var engine = _host.Get<IWorkflowEngine>(scope);
                var noRemarks = await engine.ExecuteActionAsync(new ExecuteActionRequest { TaskId = task.Id, ActionKey = "objection" }, WorkflowTestHost.Actor(Hq1));
                Assert.False(noRemarks.Success);
                var done = await engine.ExecuteActionAsync(
                    new ExecuteActionRequest { TaskId = task.Id, ActionKey = "objection", Remarks = "Objection by a boundary holder" }, WorkflowTestHost.Actor(Hq1));
                Assert.True(done.Success, done.Message);
            }

            Assert.Equal("Verify Objection", (await _host.InstanceAsync(SubjectId)).CurrentNodeName);
            await SetElapsesOnAsync(DateTime.UtcNow.AddDays(-1)); // the finished timer task is not open any more
            Assert.Equal(0, await ElapseAsync());
            Assert.Equal("Verify Objection", (await _host.InstanceAsync(SubjectId)).CurrentNodeName);
        }

        [Fact]
        public void Its_settings_are_checked()
        {
            using var scope = _host.Scope();
            var validator = _host.Get<IWorkflowDefinitionService>(scope);

            Assert.Contains(validator.Validate(Period().Replace("\"days\": 20", "\"days\": 0")).Issues, i => i.Message.Contains("1 to"));
            Assert.Contains(validator.Validate(Period("fields")).Issues, i => i.Message.Contains("date field(s)"));
            Assert.Contains(validator.Validate(Period("fields", """["noticeDate"]""")).Issues, i => i.Message.Contains("must be a form field"));
            Assert.Contains(validator.Validate(Period().Replace("\"kind\": \"wired\", \"label\": \"Record objection\"", "\"kind\": \"sender\", \"label\": \"Record objection\""))
                .Issues, i => i.Message.Contains("must lead to a step"));
            Assert.Contains(validator.Validate(Period().Replace("{ \"from\": \"period\", \"output\": \"objection\", \"to\": \"objection\" },", string.Empty))
                .Issues, i => i.Message.Contains("'objection' is not connected"));
            Assert.DoesNotContain(validator.Validate(Period()).Issues, i => i.Severity == Models.Dtos.Definitions.ValidationSeverity.Error);
        }
    }
}
