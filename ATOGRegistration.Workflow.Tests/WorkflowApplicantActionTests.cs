using Microsoft.EntityFrameworkCore;
using ATOGRegistration.Workflow.Data;
using ATOGRegistration.Workflow.Interfaces;
using ATOGRegistration.Workflow.Models.Dtos.Runtime;
using ATOGRegistration.Workflow.Models.Enums;
using ATOGRegistration.Workflow.Tests.Infrastructure;
using static ATOGRegistration.Workflow.Tests.Infrastructure.TestWorkflows;

namespace ATOGRegistration.Workflow.Tests
{
    /// <summary>Applicant Action: a fixed applicant stage with an optional deadline that expires.</summary>
    public class WorkflowApplicantActionTests : IDisposable
    {
        private const string SubjectId = "app-1";

        private readonly WorkflowTestHost _host = new();

        public WorkflowApplicantActionTests()
        {
            AddStandardUsers(_host.Directory);
            _host.Subjects.Add(SubjectId, Applicant);
        }

        public void Dispose() => _host.Dispose();

        /// <summary>Submitted → applicant uploads (deadline 7 days) → HQ check → approved; or deadline passed → rejected.</summary>
        private static string UploadStep(string onDeadline, string kind = "upload") => $$"""
        {
          "schemaVersion": 1,
          "nodes": [
            { "id": "trigger", "type": "applicationSubmitted", "name": "Application Submitted" },
            { "id": "upload", "type": "applicantAction", "name": "Upload undertaking",
              "params": { "kind": "{{kind}}", "deadlineDays": 7, "onDeadline": "{{onDeadline}}" } },
            { "id": "check", "type": "review", "name": "HQ Check",
              "params": { "assign": { "by": "role", "roles": ["HQ Official"], "zoneLevel": "State" },
                          "actions": [ { "key": "approve", "kind": "wired", "label": "Approve", "finalApproval": true } ] } },
            { "id": "done", "type": "end", "name": "Approved", "params": { "outcome": "Approved" } },
            { "id": "lapsed", "type": "end", "name": "Lapsed", "params": { "outcome": "Rejected" } }
          ],
          "connections": [
            { "from": "trigger", "output": "next", "to": "upload" },
            { "from": "upload", "output": "resubmitted", "to": "check" },
            {{(onDeadline == "expire" ? "{ \"from\": \"upload\", \"output\": \"expired\", \"to\": \"lapsed\" }," : "")}}
            { "from": "check", "output": "approve", "to": "done" }
          ]
        }
        """;

        /// <summary>Review whose "Return to applicant" button gives the applicant a correction task with a deadline.</summary>
        private const string ReviewReturn = """
        {
          "schemaVersion": 1,
          "nodes": [
            { "id": "trigger", "type": "applicationSubmitted", "name": "Application Submitted" },
            { "id": "check", "type": "review", "name": "HQ Check",
              "params": { "assign": { "by": "role", "roles": ["HQ Official"], "zoneLevel": "State" },
                          "actions": [
                            { "key": "approve", "kind": "wired", "label": "Approve", "finalApproval": true },
                            { "key": "toApp", "kind": "applicant", "label": "Return to Applicant", "remarks": true } ] } },
            { "id": "done", "type": "end", "name": "Approved", "params": { "outcome": "Approved" } }
          ],
          "connections": [
            { "from": "trigger", "output": "next", "to": "check" },
            { "from": "check", "output": "approve", "to": "done" }
          ]
        }
        """;

        private async Task StartAsync(string json)
        {
            var service = await _host.PublishServiceAsync(json);
            using var scope = _host.Scope();
            Assert.True((await _host.Get<IWorkflowEngine>(scope).StartAsync(service, SubjectId, WorkflowTestHost.Actor(Applicant))).Success);
        }

        private async Task MakeOverdueAsync()
        {
            using var scope = _host.Scope();
            await _host.Get<WorkflowDbContext>(scope).utblWfTasks
                .Where(t => t.Instance.SubjectId == SubjectId && t.Status == WfTaskStatus.Pending)
                .ExecuteUpdateAsync(s => s.SetProperty(t => t.DueOn, DateTime.UtcNow.AddDays(-1)));
        }

        private async Task<int> ExpireAsync()
        {
            using var scope = _host.Scope();
            return await _host.Get<IWorkflowEngine>(scope).ExpireOverdueStepsAsync();
        }

        [Fact]
        public async Task An_expiring_step_follows_its_deadline_passed_connection()
        {
            await StartAsync(UploadStep("expire"));
            var task = await _host.SingleOpenTaskAsync(SubjectId);
            Assert.Equal((WfTaskType.Applicant, Applicant), (task.TaskType, task.AssignedToId));
            Assert.NotNull(task.DueOn);

            Assert.Equal(0, await ExpireAsync()); // not overdue yet

            await MakeOverdueAsync();
            Assert.Equal(1, await ExpireAsync());

            var instance = await _host.InstanceAsync(SubjectId);
            Assert.Equal((WfStatus.Rejected, "Lapsed"), (instance.Status, instance.CurrentNodeName));
            Assert.Empty(await _host.OpenTasksAsync(SubjectId));

            using var scope = _host.Scope();
            var timeline = await _host.Get<IWorkflowQueryService>(scope).GetTimelineAsync(SubjectId);
            Assert.Contains(timeline, e => e.ActionLabel == "Deadline passed" && e.ActorType == WfActorType.System);
        }

        [Fact]
        public async Task A_reminding_step_keeps_waiting_after_its_deadline()
        {
            await StartAsync(UploadStep("remind"));
            await MakeOverdueAsync();

            Assert.Equal(0, await ExpireAsync());
            Assert.Equal("Upload undertaking", (await _host.InstanceAsync(SubjectId)).CurrentNodeName);
        }

        [Fact]
        public async Task A_reviewers_return_to_the_applicant_never_expires()
        {
            await StartAsync(ReviewReturn);
            var review = await _host.SingleOpenTaskAsync(SubjectId);
            using (var scope = _host.Scope())
                Assert.True((await _host.Get<IWorkflowEngine>(scope).ExecuteActionAsync(
                    new ExecuteActionRequest { TaskId = review.Id, ActionKey = "toApp", Remarks = "Fix the address" }, WorkflowTestHost.Actor(Hq1))).Success);

            await MakeOverdueAsync();
            Assert.Equal(0, await ExpireAsync());
            Assert.Equal(WfStatus.ReturnedToApplicant, (await _host.InstanceAsync(SubjectId)).Status);
        }

        [Fact]
        public async Task The_applicants_button_and_message_follow_what_they_must_do()
        {
            await StartAsync(UploadStep("remind", kind: "acknowledge"));

            using var scope = _host.Scope();
            var task = (await _host.Get<IWorkflowQueryService>(scope).GetActionableTaskAsync(SubjectId, Applicant)).Data!;
            Assert.Equal(("Acknowledge", "acknowledge"), (Assert.Single(task.Actions).Label, task.ApplicantKind));
            Assert.Equal("Please read and acknowledge to continue.", task.Instructions);

            var done = await _host.Get<IWorkflowEngine>(scope).ExecuteActionAsync(
                new ExecuteActionRequest { TaskId = task.Task.TaskId, ActionKey = "resubmitted" }, WorkflowTestHost.Actor(Applicant));
            Assert.True(done.Success, done.Message);
            Assert.Equal("HQ Check", (await _host.InstanceAsync(SubjectId)).CurrentNodeName);
        }

        [Fact]
        public async Task Providing_information_unlocks_the_chosen_fields_and_moves_on()
        {
            await StartAsync(UploadStep("remind", kind: "provide").Replace("\"deadlineDays\": 7,", "\"editableFields\": [\"saleDeedValue\", \"witnesses\"], \"deadlineDays\": 7,"));

            using var scope = _host.Scope();
            var task = (await _host.Get<IWorkflowQueryService>(scope).GetActionableTaskAsync(SubjectId, Applicant)).Data!;
            Assert.Equal(("Submit", "provide"), (Assert.Single(task.Actions).Label, task.ApplicantKind));
            Assert.Equal("Please fill in the requested details and submit.", task.Instructions);
            Assert.Equal(new[] { "saleDeedValue", "witnesses" }, task.EditableFields);

            var done = await _host.Get<IWorkflowEngine>(scope).ExecuteActionAsync(
                new ExecuteActionRequest { TaskId = task.Task.TaskId, ActionKey = "resubmitted" }, WorkflowTestHost.Actor(Applicant));
            Assert.True(done.Success, done.Message);
            Assert.Equal("HQ Check", (await _host.InstanceAsync(SubjectId)).CurrentNodeName);
        }

        [Fact]
        public async Task Providing_information_needs_the_fields_to_fill()
        {
            using var scope = _host.Scope();
            var result = _host.Get<IWorkflowDefinitionService>(scope).Validate(UploadStep("remind", kind: "provide"));
            Assert.Contains(result.Issues, i => i.Message.Contains("fields the applicant fills in"));
        }

        [Fact]
        public async Task Expiring_needs_a_deadline_and_a_connection()
        {
            using var scope = _host.Scope();
            var validator = _host.Get<IWorkflowDefinitionService>(scope);

            var noDeadline = validator.Validate(UploadStep("expire").Replace("\"deadlineDays\": 7, ", string.Empty));
            Assert.Contains(noDeadline.Issues, i => i.Message.Contains("deadline (days)"));

            var unconnected = validator.Validate(UploadStep("expire").Replace("{ \"from\": \"upload\", \"output\": \"expired\", \"to\": \"lapsed\" },", string.Empty));
            Assert.Contains(unconnected.Issues, i => i.Message.Contains("'expired' is not connected"));
        }
    }
}
