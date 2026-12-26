using ATOGRegistration.Workflow.Interfaces;
using ATOGRegistration.Workflow.Models.Constants;
using ATOGRegistration.Workflow.Models.Dtos;
using ATOGRegistration.Workflow.Models.Dtos.Runtime;
using ATOGRegistration.Workflow.Models.Enums;
using ATOGRegistration.Workflow.Tests.Infrastructure;
using static ATOGRegistration.Workflow.Tests.Infrastructure.TestWorkflows;

namespace ATOGRegistration.Workflow.Tests
{
    /// <summary>Steps where officers must pull an application from the pool before acting.</summary>
    public class WorkflowPullTests : IDisposable
    {
        private const string SubjectId = "app-1";

        // Block Verification requires pulling, with a service-specific button text
        private static readonly string PullWorkflow = ThreeLevelLicence.Replace(
            "\"slaHours\": 72,",
            "\"slaHours\": 72, \"requirePull\": true, \"pullLabel\": \"Take up application\",");

        private readonly WorkflowTestHost _host = new();

        public WorkflowPullTests()
        {
            AddStandardUsers(_host.Directory);
            _host.Subjects.Add(SubjectId, Applicant, blockId: 1);
        }

        public void Dispose() => _host.Dispose();

        private async Task<TaskDetailDto?> ActionableAsync(string userId)
        {
            using var scope = _host.Scope();
            return (await _host.Get<IWorkflowQueryService>(scope).GetActionableTaskAsync(SubjectId, userId)).Data;
        }

        private async Task<WorkflowResult<ActionOutcomeDto>> ActAsync(string userId, string actionKey, string? remarks = null)
        {
            var task = await _host.SingleOpenTaskAsync(SubjectId);
            using var scope = _host.Scope();
            return await _host.Get<IWorkflowEngine>(scope).ExecuteActionAsync(
                new ExecuteActionRequest { TaskId = task.Id, ActionKey = actionKey, Remarks = remarks }, WorkflowTestHost.Actor(userId));
        }

        [Fact]
        public async Task Officer_pulls_from_the_pool_then_gets_the_step_actions()
        {
            var service = await _host.PublishServiceAsync(PullWorkflow);
            using (var scope = _host.Scope())
                Assert.True((await _host.Get<IWorkflowEngine>(scope).StartAsync(service, SubjectId, WorkflowTestHost.Actor(Applicant))).Success);

            // Before pulling: every eligible officer sees only the pull button, and other actions are refused
            foreach (var inspector in new[] { Inspector1, Inspector2 })
            {
                var pool = await ActionableAsync(inspector);
                var only = Assert.Single(pool!.Actions);
                Assert.Equal((ActionKinds.Pull, "Take up application"), (only.Kind, only.Label));
            }
            Assert.Equal(WorkflowErrorCode.Validation, (await ActAsync(Inspector1, "fwd")).ErrorCode);

            // Pull: assigned to inspector 1, status In progress, pushed to the host
            var pulled = await ActAsync(Inspector1, ActionKinds.Pull);
            Assert.True(pulled.Success, pulled.Message);
            Assert.Equal(WfStatus.InProgress, pulled.Data!.Status);
            Assert.Equal(WfStatus.InProgress, _host.Subjects.StatusChanges[^1].Status);
            Assert.Equal(Inspector1, (await _host.SingleOpenTaskAsync(SubjectId)).AssignedToId);

            // Now theirs only, with the step's own buttons
            Assert.Null(await ActionableAsync(Inspector2));
            Assert.Equal(new[] { "fwd", "toApp", "rej" }, (await ActionableAsync(Inspector1))!.Actions.Select(a => a.Key));
            Assert.Equal(WorkflowErrorCode.Validation, (await ActAsync(Inspector2, ActionKinds.Pull)).ErrorCode);

            // Returned to the applicant and resubmitted: back to the same officer without pulling again
            Assert.True((await ActAsync(Inspector1, "toApp", "Fix photo")).Success);
            Assert.True((await ActAsync(Applicant, ActionKinds.Resubmit)).Success);
            var back = await ActionableAsync(Inspector1);
            Assert.Equal((WfStatus.UnderReview, "fwd"), ((await _host.InstanceAsync(SubjectId)).Status, back!.Actions[0].Key));
        }
    }
}
