using ATOGRegistration.Workflow.Interfaces;
using ATOGRegistration.Workflow.Models.Dtos;
using ATOGRegistration.Workflow.Models.Dtos.Runtime;
using ATOGRegistration.Workflow.Models.Enums;
using ATOGRegistration.Workflow.Tests.Infrastructure;
using static ATOGRegistration.Workflow.Tests.Infrastructure.TestWorkflows;

namespace ATOGRegistration.Workflow.Tests
{
    /// <summary>Wait for Event: payments and other outside events, whenever they happen.</summary>
    public class WorkflowEventTests : IDisposable
    {
        private const string SubjectId = "app-1";

        private readonly WorkflowTestHost _host = new();

        public WorkflowEventTests()
        {
            AddStandardUsers(_host.Directory);
        }

        public void Dispose() => _host.Dispose();

        /// <summary>Submitted → wait (before any review) → verification → approved.</summary>
        private const string PayFirst = """
        {
          "schemaVersion": 1,
          "nodes": [
            { "id": "trigger", "type": "applicationSubmitted", "name": "Application Submitted" },
            { "id": "fee", "type": "waitForEvent", "name": "Application fee",
              "params": { "eventKey": "payment", "label": "Application fee", "doneWhen": { "field": "subject.paymentStatus", "op": "eq", "value": "Paid" } } },
            { "id": "verify", "type": "review", "name": "Verification",
              "params": { "assign": { "by": "role", "roles": ["HQ Official"], "zoneLevel": "State" },
                          "actions": [ { "key": "approve", "kind": "wired", "label": "Approve", "finalApproval": true } ] } },
            { "id": "done", "type": "end", "name": "Approved", "params": { "outcome": "Approved" } }
          ],
          "connections": [
            { "from": "trigger", "output": "next", "to": "fee" },
            { "from": "fee", "output": "done", "to": "verify" },
            { "from": "verify", "output": "approve", "to": "done" }
          ]
        }
        """;

        /// <summary>Submitted → verification → wait for the licence fee (after approval) → completed; plus a condition on events.</summary>
        private const string PayAfterApproval = """
        {
          "schemaVersion": 1,
          "nodes": [
            { "id": "trigger", "type": "applicationSubmitted", "name": "Application Submitted" },
            { "id": "verify", "type": "review", "name": "Verification",
              "params": { "assign": { "by": "role", "roles": ["HQ Official"], "zoneLevel": "State" },
                          "actions": [ { "key": "approve", "kind": "wired", "label": "Approve", "finalApproval": true } ] } },
            { "id": "paid", "type": "condition", "name": "Fee already paid?",
              "params": { "cases": [ { "key": "yes", "label": "Paid", "when": { "field": "events.payment", "op": "eq", "value": true } } ] } },
            { "id": "fee", "type": "waitForEvent", "name": "Licence fee",
              "params": { "eventKey": "payment", "label": "Licence fee", "waitStatus": "ApprovedPaymentPending" } },
            { "id": "done", "type": "end", "name": "Completed", "params": { "outcome": "Completed" } },
            { "id": "early", "type": "end", "name": "Completed (paid early)", "params": { "outcome": "Completed" } }
          ],
          "connections": [
            { "from": "trigger", "output": "next", "to": "verify" },
            { "from": "verify", "output": "approve", "to": "paid" },
            { "from": "paid", "output": "yes", "to": "early" },
            { "from": "paid", "output": "default", "to": "fee" },
            { "from": "fee", "output": "done", "to": "done" }
          ]
        }
        """;

        private async Task<WorkflowResult<ActionOutcomeDto>> StartAsync(string json)
        {
            var service = await _host.PublishServiceAsync(json);
            using var scope = _host.Scope();
            return await _host.Get<IWorkflowEngine>(scope).StartAsync(service, SubjectId, WorkflowTestHost.Actor(Applicant));
        }

        private async Task<WorkflowResult<ActionOutcomeDto>> SignalAsync(string eventKey, string? reference = null)
        {
            using var scope = _host.Scope();
            return await _host.Get<IWorkflowEngine>(scope).SignalEventAsync(
                new EventSignalRequest { SubjectId = SubjectId, EventKey = eventKey, Reference = reference }, WorkflowTestHost.Actor("payment-gateway"));
        }

        private async Task<WorkflowResult<ActionOutcomeDto>> ApproveAsync()
        {
            var task = await _host.SingleOpenTaskAsync(SubjectId);
            using var scope = _host.Scope();
            return await _host.Get<IWorkflowEngine>(scope).ExecuteActionAsync(
                new ExecuteActionRequest { TaskId = task.Id, ActionKey = "approve" }, WorkflowTestHost.Actor(Hq1));
        }

        [Fact]
        public async Task A_wait_before_any_review_holds_the_application_until_the_event_arrives()
        {
            _host.Subjects.Add(SubjectId, Applicant);
            var started = await StartAsync(PayFirst);
            Assert.Equal((WfStatus.UnderReview, "Application fee"), (started.Data!.Status, started.Data.CurrentNodeName));

            // The applicant's action, with the step's message
            var task = await _host.SingleOpenTaskAsync(SubjectId);
            Assert.Equal((WfTaskType.External, Applicant), (task.TaskType, task.AssignedToId));
            using (var scope = _host.Scope())
                Assert.Equal("Waiting for: Application fee", (await _host.Get<IWorkflowQueryService>(scope).GetActionableTaskAsync(SubjectId, Applicant)).Data!.Instructions);

            // Another event does not move it
            Assert.True((await SignalAsync("inspection")).Success);
            Assert.Equal("Application fee", (await _host.InstanceAsync(SubjectId)).CurrentNodeName);

            var paid = await SignalAsync("Payment", "PAY-77");
            Assert.True(paid.Success, paid.Message);
            Assert.Equal("Verification", paid.Data!.CurrentNodeName);
            Assert.Equal("PAY-77", await CompletedTaskRefAsync(task.Id));
        }

        [Fact]
        public async Task Paid_before_submission_skips_the_wait_through_already_done_when()
        {
            _host.Subjects.Add(SubjectId, Applicant).Properties["paymentStatus"] = "Paid";

            var started = await StartAsync(PayFirst);
            Assert.Equal("Verification", started.Data!.CurrentNodeName);
        }

        [Fact]
        public async Task An_event_reported_early_is_remembered_and_the_wait_passes_through()
        {
            _host.Subjects.Add(SubjectId, Applicant);
            await StartAsync(PayAfterApproval.Replace("\"output\": \"yes\", \"to\": \"early\"", "\"output\": \"yes\", \"to\": \"fee\""));

            // Paid while still under verification: recorded, nothing moves
            var early = await SignalAsync("payment", "PAY-1");
            Assert.True(early.Success, early.Message);
            Assert.Equal("Verification", early.Data!.CurrentNodeName);

            // Approval then runs through the wait without stopping
            var approved = await ApproveAsync();
            Assert.Equal(WfStatus.Completed, approved.Data!.Status);
        }

        [Fact]
        public async Task Conditions_see_reported_events_and_a_late_payment_completes_the_wait()
        {
            _host.Subjects.Add(SubjectId, Applicant);
            await StartAsync(PayAfterApproval);

            var approved = await ApproveAsync();
            Assert.Equal((WfStatus.ApprovedPaymentPending, "Licence fee"), (approved.Data!.Status, approved.Data.CurrentNodeName));
            Assert.True(approved.Data.IsApproved);

            using (var scope = _host.Scope())
            {
                // The older payment call is the same event
                var paid = await _host.Get<IWorkflowEngine>(scope).CompletePaymentAsync(new SubjectSignalRequest { SubjectId = SubjectId }, WorkflowTestHost.Actor(Applicant));
                Assert.Equal((WfStatus.Completed, "Completed"), (paid.Data!.Status, paid.Data.CurrentNodeName));
            }

            // A second application that paid before approval takes the condition's "paid" route
            _host.Subjects.Add("app-2", Applicant);
            using (var scope = _host.Scope())
                Assert.True((await _host.Get<IWorkflowEngine>(scope).StartAsync("TEST_SERVICE", "app-2", WorkflowTestHost.Actor(Applicant))).Success);
            using (var scope = _host.Scope())
                Assert.True((await _host.Get<IWorkflowEngine>(scope).SignalEventAsync(new EventSignalRequest { SubjectId = "app-2", EventKey = "payment" }, WorkflowTestHost.Admin)).Success);
            var task = await _host.SingleOpenTaskAsync("app-2");
            using (var scope = _host.Scope())
            {
                var result = await _host.Get<IWorkflowEngine>(scope).ExecuteActionAsync(new ExecuteActionRequest { TaskId = task.Id, ActionKey = "approve" }, WorkflowTestHost.Actor(Hq1));
                Assert.Equal("Completed (paid early)", result.Data!.CurrentNodeName);
            }
        }

        [Fact]
        public async Task Events_need_a_workflow_in_progress_and_a_valid_key()
        {
            _host.Subjects.Add(SubjectId, Applicant);
            Assert.Equal(WorkflowErrorCode.NotFound, (await SignalAsync("payment")).ErrorCode);

            await StartAsync(PayFirst);
            Assert.Equal(WorkflowErrorCode.Validation, (await SignalAsync("pay ment")).ErrorCode);
        }

        private async Task<string?> CompletedTaskRefAsync(Guid taskId)
        {
            using var scope = _host.Scope();
            return _host.Get<Data.WorkflowDbContext>(scope).utblWfTasks.Single(t => t.Id == taskId).ExternalRef;
        }
    }
}
