using ATOGRegistration.Workflow.Interfaces;
using ATOGRegistration.Workflow.Models.Dtos.Runtime;
using ATOGRegistration.Workflow.Models.Enums;
using ATOGRegistration.Workflow.Tests.Infrastructure;
using static ATOGRegistration.Workflow.Tests.Infrastructure.TestWorkflows;

namespace ATOGRegistration.Workflow.Tests
{
    public class WorkflowSummaryTests : IDisposable
    {
        private readonly WorkflowTestHost _host = new();

        public WorkflowSummaryTests()
        {
            AddStandardUsers(_host.Directory);
            _host.Subjects.Add("app-1", Applicant, blockId: 1);
            _host.Subjects.Add("app-2", Applicant, blockId: 1);
        }

        public void Dispose() => _host.Dispose();

        private async Task<IReadOnlyDictionary<string, SubjectWorkflowSummaryDto>> SummariesAsync(string userId)
        {
            using var scope = _host.Scope();
            return await _host.Get<IWorkflowQueryService>(scope).GetSubjectSummariesAsync(new[] { "app-1", "app-2", "legacy-1" }, userId);
        }

        [Fact]
        public async Task List_summaries_show_status_and_who_has_something_to_do()
        {
            var service = await _host.PublishServiceAsync(ThreeLevelLicence);
            using (var scope = _host.Scope())
            {
                var engine = _host.Get<IWorkflowEngine>(scope);
                Assert.True((await engine.StartAsync(service, "app-1", WorkflowTestHost.Actor(Applicant))).Success);
                Assert.True((await engine.StartAsync(service, "app-2", WorkflowTestHost.Actor(Applicant))).Success);
            }

            // Pool tasks in block 1: both inspectors may act on them; the other block's inspector and HQ may not
            var inspector = await SummariesAsync(Inspector1);
            Assert.Equal(2, inspector.Count); // legacy-1 has no workflow
            Assert.All(inspector.Values, s => Assert.True(s.NeedsMyAction && s.MyTaskType == WfTaskType.Official));
            Assert.Equal((WfStatus.UnderReview, "Block Verification"), (inspector["app-1"].Status, inspector["app-1"].CurrentNodeName));
            Assert.All((await SummariesAsync(InspectorOtherBlock)).Values, s => Assert.False(s.NeedsMyAction));
            Assert.All((await SummariesAsync(Hq1)).Values, s => Assert.False(s.NeedsMyAction));

            // Inspector 1 acts straight from the pool: no claiming; inspector 2 has nothing left on it
            var taskId = (await _host.SingleOpenTaskAsync("app-1")).Id;
            using (var scope = _host.Scope())
            {
                var engine = _host.Get<IWorkflowEngine>(scope);
                Assert.True((await engine.ExecuteActionAsync(new ExecuteActionRequest { TaskId = taskId, ActionKey = "toApp", Remarks = "Fix photo" },
                    WorkflowTestHost.Actor(Inspector1))).Success);
            }

            Assert.False((await SummariesAsync(Inspector2))["app-1"].NeedsMyAction);
            var applicant = (await SummariesAsync(Applicant))["app-1"];
            Assert.Equal((WfStatus.ReturnedToApplicant, WfTaskType.Applicant), (applicant.Status, applicant.MyTaskType));
        }
    }
}
