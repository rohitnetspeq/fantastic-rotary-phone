using ATOGRegistration.Workflow.Interfaces;
using ATOGRegistration.Workflow.Models.Dtos;
using ATOGRegistration.Workflow.Models.Dtos.Runtime;
using ATOGRegistration.Workflow.Models.Enums;
using ATOGRegistration.Workflow.Tests.Infrastructure;
using static ATOGRegistration.Workflow.Tests.Infrastructure.TestWorkflows;

namespace ATOGRegistration.Workflow.Tests
{
    /// <summary>"Changed details": answers changed on a save of the application form go into the history.</summary>
    public class WorkflowRecordChangesTests : IDisposable
    {
        private const string SubjectId = "app-1";

        private readonly WorkflowTestHost _host = new();

        public WorkflowRecordChangesTests()
        {
            AddStandardUsers(_host.Directory);
            _host.Subjects.Add(SubjectId, Applicant);
        }

        public void Dispose() => _host.Dispose();

        private async Task<WorkflowResult<bool>> RecordAsync(string subjectId, params FieldChange[] changes)
        {
            using var scope = _host.Scope();
            return await _host.Get<IWorkflowEngine>(scope).RecordChangesAsync(
                new RecordChangesRequest { SubjectId = subjectId, Changes = changes.ToList() }, WorkflowTestHost.Actor(Applicant));
        }

        [Fact]
        public async Task Changes_are_recorded_at_the_current_step_without_moving_it()
        {
            var service = await _host.PublishServiceAsync(ThreeLevelLicence);
            using (var scope = _host.Scope())
                Assert.True((await _host.Get<IWorkflowEngine>(scope).StartAsync(service, SubjectId, WorkflowTestHost.Actor(Applicant))).Success);
            var before = await _host.InstanceAsync(SubjectId);

            var recorded = await RecordAsync(SubjectId,
                new FieldChange { Field = "address", Title = "Address", Old = "Old road", New = new string('x', 900) });
            Assert.True(recorded.Success && recorded.Data, recorded.Message);

            var after = await _host.InstanceAsync(SubjectId);
            Assert.Equal((before.CurrentNodeId, before.Status), (after.CurrentNodeId, after.Status));

            using var query = _host.Scope();
            var entry = Assert.Single(await _host.Get<IWorkflowQueryService>(query).GetTimelineAsync(SubjectId), e => e.EventType == "Edited");
            Assert.Equal(("Changed details", WfActorType.Applicant), (entry.ActionLabel, entry.ActorType));
            var change = Assert.Single(entry.Changes!);
            Assert.Equal(("Address", "Old road", 500), (change.Title, change.Old, change.New!.Length));
        }

        [Fact]
        public async Task Nothing_is_recorded_without_a_workflow_or_without_changes()
        {
            Assert.False((await RecordAsync("no-such-app", new FieldChange { Field = "a", New = "1" })).Data);
            Assert.False((await RecordAsync(SubjectId)).Data);
        }
    }
}
