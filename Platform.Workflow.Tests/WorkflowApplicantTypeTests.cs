using Platform.Workflow.Interfaces;
using Platform.Workflow.Models.Dtos.Definitions;
using Platform.Workflow.Models.Enums;
using Platform.Workflow.Tests.Infrastructure;
using static Platform.Workflow.Tests.Infrastructure.TestWorkflows;

namespace Platform.Workflow.Tests
{
    /// <summary>Application types where officials, citizens or both apply.</summary>
    public class WorkflowApplicantTypeTests : IDisposable
    {
        private readonly WorkflowTestHost _host = new();

        public WorkflowApplicantTypeTests()
        {
            AddStandardUsers(_host.Directory);
        }

        public void Dispose() => _host.Dispose();

        [Fact]
        public async Task With_both_each_application_records_who_applied()
        {
            var (code, id) = await _host.PublishServiceWithIdAsync(ThreeLevelLicence);
            using (var scope = _host.Scope())
            {
                var updated = await _host.Get<IWorkflowServiceCatalog>(scope).UpdateAsync(id, new SaveServiceRequest
                {
                    Code = code,
                    Name = code,
                    WorkflowCode = code + "_WF",
                    ApplicantType = WfApplicantType.Both,
                    UseWorkflowEngine = true
                }, WorkflowTestHost.Admin);
                Assert.True(updated.Success, updated.Message);
                Assert.Equal(WfApplicantType.Both, updated.Data!.ApplicantType);
            }

            _host.Subjects.Add("by-official", Inspector1).ApplicantType = WfApplicantType.Official;
            _host.Subjects.Add("by-citizen", Applicant).ApplicantType = WfApplicantType.Citizen;
            _host.Subjects.Add("not-said", Applicant);

            foreach (var subject in new[] { "by-official", "by-citizen", "not-said" })
            {
                using var scope = _host.Scope();
                Assert.True((await _host.Get<IWorkflowEngine>(scope).StartAsync(code, subject, WorkflowTestHost.Actor(Applicant))).Success);
            }

            Assert.Equal(WfApplicantType.Official, (await _host.InstanceAsync("by-official")).ApplicantType);
            Assert.Equal(WfApplicantType.Citizen, (await _host.InstanceAsync("by-citizen")).ApplicantType);
            Assert.Equal(WfApplicantType.Citizen, (await _host.InstanceAsync("not-said")).ApplicantType);
        }

        [Fact]
        public async Task A_single_applicant_type_is_used_whatever_the_host_says()
        {
            var code = await _host.PublishServiceAsync(ThreeLevelLicence);
            _host.Subjects.Add("app-1", Applicant).ApplicantType = WfApplicantType.Citizen;

            using (var scope = _host.Scope())
                Assert.True((await _host.Get<IWorkflowEngine>(scope).StartAsync(code, "app-1", WorkflowTestHost.Actor(Applicant))).Success);

            Assert.Equal(WfApplicantType.Official, (await _host.InstanceAsync("app-1")).ApplicantType);
        }
    }
}
