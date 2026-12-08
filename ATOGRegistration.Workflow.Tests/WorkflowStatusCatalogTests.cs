using ATOGRegistration.Workflow.Interfaces;
using ATOGRegistration.Workflow.Models.Dtos;
using ATOGRegistration.Workflow.Models.Dtos.Statuses;
using ATOGRegistration.Workflow.Models.Enums;
using ATOGRegistration.Workflow.Tests.Infrastructure;
using static ATOGRegistration.Workflow.Tests.Infrastructure.TestWorkflows;

namespace ATOGRegistration.Workflow.Tests
{
    /// <summary>Built-in and custom statuses, shared or per service.</summary>
    public class WorkflowStatusCatalogTests : IDisposable
    {
        private readonly WorkflowTestHost _host = new();

        public WorkflowStatusCatalogTests()
        {
            AddStandardUsers(_host.Directory);
        }

        public void Dispose() => _host.Dispose();

        private async Task<WorkflowResult<WorkflowStatusDto>> SaveAsync(SaveWorkflowStatusRequest request)
        {
            using var scope = _host.Scope();
            return await _host.Get<IWorkflowStatusCatalog>(scope).SaveAsync(request, "admin");
        }

        [Fact]
        public async Task Every_workflow_status_has_a_built_in_entry_that_can_be_renamed_but_not_deactivated()
        {
            using (var scope = _host.Scope())
            {
                var all = await _host.Get<IWorkflowStatusCatalog>(scope).ListAsync();
                Assert.Equal(Enum.GetValues<WfStatus>().Length, all.Count(s => s.IsSystem));
                Assert.All(all, s => Assert.Equal((int)s.Category, s.Id));
            }

            var renamed = await SaveAsync(new SaveWorkflowStatusRequest { Id = (int)WfStatus.UnderReview, Name = "Being verified", Color = "info", IsActive = true });
            Assert.True(renamed.Success, renamed.Message);
            Assert.Equal((WfStatus.UnderReview, (Guid?)null), (renamed.Data!.Category, renamed.Data.ServiceId));

            var deactivated = await SaveAsync(new SaveWorkflowStatusRequest { Id = (int)WfStatus.UnderReview, Name = "Being verified", Color = "info", IsActive = false });
            Assert.Equal(WorkflowErrorCode.Validation, deactivated.ErrorCode);

            using (var scope = _host.Scope())
            {
                var shown = await _host.Get<IWorkflowStatusCatalog>(scope).ResolveAsync(WfStatus.UnderReview, null, null);
                Assert.Equal(((int)WfStatus.UnderReview, "Being verified"), (shown.Id, shown.Name));
            }
        }

        [Fact]
        public async Task A_service_status_is_shown_only_for_its_service_and_its_workflow_status()
        {
            var (_, serviceA) = await _host.PublishServiceWithIdAsync(ThreeLevelLicence, "SERVICE_A");
            var (_, serviceB) = await _host.PublishServiceWithIdAsync(ThreeLevelLicence, "SERVICE_B");

            var received = await SaveAsync(new SaveWorkflowStatusRequest { ServiceId = serviceA, Name = "Received at counter", Category = WfStatus.UnderReview, Color = "primary" });
            Assert.True(received.Success, received.Message);

            // Same name: refused within service A, fine for service B and as a shared status
            Assert.Equal(WorkflowErrorCode.Validation, (await SaveAsync(new SaveWorkflowStatusRequest { ServiceId = serviceA, Name = "Received at counter", Category = WfStatus.Submitted, Color = "info" })).ErrorCode);
            Assert.True((await SaveAsync(new SaveWorkflowStatusRequest { ServiceId = serviceB, Name = "Received at counter", Category = WfStatus.UnderReview, Color = "info" })).Success);
            Assert.True((await SaveAsync(new SaveWorkflowStatusRequest { Name = "Received at counter", Category = WfStatus.UnderReview, Color = "info" })).Success);

            using var scope = _host.Scope();
            var catalog = _host.Get<IWorkflowStatusCatalog>(scope);
            var id = received.Data!.Id;

            Assert.Equal("Received at counter", (await catalog.ResolveAsync(WfStatus.UnderReview, id, serviceA)).Name);
            Assert.Equal((int)WfStatus.UnderReview, (await catalog.ResolveAsync(WfStatus.UnderReview, id, serviceB)).Id);
            Assert.Equal((int)WfStatus.Approved, (await catalog.ResolveAsync(WfStatus.Approved, id, serviceA)).Id);

            var forA = await catalog.ListAsync(serviceA);
            Assert.DoesNotContain(forA, s => s.ServiceId == serviceB);
            Assert.Contains(forA, s => s.ServiceId == null && s.Name == "Received at counter");
        }

        [Fact]
        public async Task A_status_a_step_shows_is_stored_on_the_application_and_cannot_be_deleted()
        {
            var received = await SaveAsync(new SaveWorkflowStatusRequest { Name = "Received at block office", Category = WfStatus.UnderReview, Color = "primary" });
            var id = received.Data!.Id;

            var json = ThreeLevelLicence.Replace("\"slaHours\": 72,", $"\"slaHours\": 72, \"statusCode\": {id},");
            var service = await _host.PublishServiceAsync(json);
            _host.Subjects.Add("app-1", Applicant, blockId: 1);
            using (var scope = _host.Scope())
                Assert.True((await _host.Get<IWorkflowEngine>(scope).StartAsync(service, "app-1", WorkflowTestHost.Actor(Applicant))).Success);

            Assert.Equal(id, (await _host.InstanceAsync("app-1")).StatusId);
            Assert.Equal(("Received at block office", "primary"), (_host.Subjects.StatusChanges[^1].StatusName, _host.Subjects.StatusChanges[^1].StatusColor));

            using (var scope = _host.Scope())
            {
                var catalog = _host.Get<IWorkflowStatusCatalog>(scope);
                Assert.Equal(WorkflowErrorCode.Validation, (await catalog.DeleteAsync(id)).ErrorCode);
                Assert.Equal(WorkflowErrorCode.Validation, (await catalog.DeleteAsync((int)WfStatus.Approved)).ErrorCode);
            }

            var unused = await SaveAsync(new SaveWorkflowStatusRequest { Name = "Spare", Category = WfStatus.Approved, Color = "success" });
            using (var scope = _host.Scope())
                Assert.True((await _host.Get<IWorkflowStatusCatalog>(scope).DeleteAsync(unused.Data!.Id)).Success);
        }
    }
}
