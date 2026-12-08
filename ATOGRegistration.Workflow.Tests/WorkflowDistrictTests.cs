using Microsoft.EntityFrameworkCore;
using ATOGRegistration.Workflow.Data;
using ATOGRegistration.Workflow.Interfaces;
using ATOGRegistration.Workflow.Models.Constants;
using ATOGRegistration.Workflow.Models.Dtos;
using ATOGRegistration.Workflow.Models.Dtos.Definitions;
using ATOGRegistration.Workflow.Models.Dtos.Migration;
using ATOGRegistration.Workflow.Tests.Infrastructure;
using static ATOGRegistration.Workflow.Tests.Infrastructure.TestWorkflows;

namespace ATOGRegistration.Workflow.Tests
{
    /// <summary>A service follows its default workflow, except in districts mapped to their own workflow.</summary>
    public class WorkflowDistrictTests : IDisposable
    {
        private const long OwnDistrict = 20;
        private const string DistrictWorkflow = "DISTRICT20_WF";

        private readonly WorkflowTestHost _host = new();
        private Guid _serviceId;
        private string _serviceCode = string.Empty;

        public WorkflowDistrictTests()
        {
            AddStandardUsers(_host.Directory);
        }

        public void Dispose() => _host.Dispose();

        private static string SingleReview(string stepId, string stepName) => $$"""
        {
          "schemaVersion": 1,
          "nodes": [
            { "id": "trigger", "type": "applicationSubmitted", "name": "Application Submitted" },
            { "id": "{{stepId}}", "type": "review", "name": "{{stepName}}",
              "params": { "assign": { "by": "role", "roles": ["HQ Official"], "zoneLevel": "State" },
                          "actions": [ { "key": "approve", "kind": "wired", "label": "Approve", "finalApproval": true } ] } },
            { "id": "done", "type": "end", "name": "Approved", "params": { "outcome": "Approved" } }
          ],
          "connections": [
            { "from": "trigger", "output": "next", "to": "{{stepId}}" },
            { "from": "{{stepId}}", "output": "approve", "to": "done" }
          ]
        }
        """;

        /// <summary>Default workflow (step "state") on the service; district 20 mapped to its own workflow (step "local").</summary>
        private async Task SetUpAsync()
        {
            (_serviceCode, _serviceId) = await _host.PublishServiceWithIdAsync(SingleReview("state", "State Review"));

            using var scope = _host.Scope();
            var definitions = _host.Get<IWorkflowDefinitionService>(scope);
            var created = await definitions.CreateAsync(new CreateDefinitionRequest
            {
                Code = DistrictWorkflow,
                Name = "District 20 workflow",
                DefinitionJson = SingleReview("local", "District Review")
            }, WorkflowTestHost.Admin);
            Assert.True(created.Success, created.Message);
            Assert.True((await definitions.PublishAsync(created.Data!.Id, WorkflowTestHost.Admin)).Success);

            var saved = await SaveServiceAsync(new List<ServiceDistrictWorkflowDto> { new() { DistrictID = OwnDistrict, WorkflowCode = DistrictWorkflow } });
            Assert.True(saved.Success, saved.Message);
        }

        private async Task<WorkflowResult<ServiceDto>> SaveServiceAsync(List<ServiceDistrictWorkflowDto>? districtWorkflows)
        {
            using var scope = _host.Scope();
            return await _host.Get<IWorkflowServiceCatalog>(scope).UpdateAsync(_serviceId, new SaveServiceRequest
            {
                Code = _serviceCode,
                Name = _serviceCode,
                WorkflowCode = _serviceCode + "_WF",
                UseWorkflowEngine = true,
                DistrictWorkflows = districtWorkflows
            }, WorkflowTestHost.Admin);
        }

        private async Task<string> StartAsync(string subjectId)
        {
            using var scope = _host.Scope();
            var started = await _host.Get<IWorkflowEngine>(scope).StartAsync(_serviceCode, subjectId, WorkflowTestHost.Actor(Applicant));
            Assert.True(started.Success, started.Message);
            return started.Data!.CurrentNodeName!;
        }

        [Fact]
        public async Task Applications_follow_their_districts_workflow_and_the_default_elsewhere()
        {
            await SetUpAsync();
            _host.Subjects.Add("elsewhere", Applicant, districtId: 10);
            _host.Subjects.Add("mapped", Applicant, districtId: OwnDistrict);

            Assert.Equal("State Review", await StartAsync("elsewhere"));
            Assert.Equal("District Review", await StartAsync("mapped"));
        }

        [Fact]
        public async Task Saving_without_district_rows_keeps_them_and_invalid_rows_are_refused()
        {
            await SetUpAsync();

            var kept = await SaveServiceAsync(null);
            Assert.Equal(DistrictWorkflow, Assert.Single(kept.Data!.DistrictWorkflows).WorkflowCode);

            var duplicate = await SaveServiceAsync(new()
            {
                new() { DistrictID = 30, WorkflowCode = DistrictWorkflow },
                new() { DistrictID = 30, WorkflowCode = _serviceCode + "_WF" }
            });
            Assert.False(duplicate.Success);

            var unknown = await SaveServiceAsync(new() { new() { DistrictID = 30, WorkflowCode = "NO_SUCH_WF" } });
            Assert.False(unknown.Success);

            // A row equal to the default adds nothing; an empty list removes the overrides
            var same = await SaveServiceAsync(new() { new() { DistrictID = 30, WorkflowCode = _serviceCode + "_WF" } });
            Assert.Empty(same.Data!.DistrictWorkflows);
        }

        [Fact]
        public async Task A_workflow_used_by_a_district_cannot_be_deleted()
        {
            await SetUpAsync();

            using var scope = _host.Scope();
            var deleted = await _host.Get<IWorkflowDefinitionService>(scope).DeleteAsync(DistrictWorkflow);

            Assert.False(deleted.Success);
            Assert.Contains("for a district", deleted.Message);
        }

        [Fact]
        public async Task Migration_runs_per_workflow_and_only_moves_that_workflows_districts()
        {
            await SetUpAsync();
            _host.Subjects.Add("elsewhere", Applicant, districtId: 10);
            _host.Subjects.Add("mapped", Applicant, districtId: OwnDistrict);
            _host.Migration.Add("elsewhere", "Submitted");
            _host.Migration.Add("mapped", "Submitted");

            using (var scope = _host.Scope())
            {
                var migration = _host.Get<IWorkflowMigrationService>(scope);

                var overview = (await migration.GetOverviewAsync(_serviceId)).Data!;
                Assert.Equal(new[] { _serviceCode + "_WF", DistrictWorkflow }, overview.Workflows.Select(w => w.Code));
                Assert.Equal(new long[] { OwnDistrict }, overview.Workflows[1].DistrictIds);

                var report = (await migration.DryRunAsync(Request(null, "state"))).Data!;
                var row = Assert.Single(report.Rows);
                Assert.Equal((1, 1), (row.ToMigrate, row.OtherWorkflow));

                var local = (await migration.ExecuteBatchAsync(Request(DistrictWorkflow, "local"), WorkflowTestHost.Admin)).Data!;
                Assert.Equal((1, 1, 0), (local.Migrated, local.OtherWorkflow, local.Failed));
            }

            Assert.Equal("District Review", (await _host.InstanceAsync("mapped")).CurrentNodeName);
            using (var scope = _host.Scope())
                Assert.False(await _host.Get<WorkflowDbContext>(scope).utblWfInstances.AnyAsync(i => i.SubjectId == "elsewhere"));
        }

        private MigrationRequest Request(string? workflowCode, string nodeId) => new()
        {
            ServiceId = _serviceId,
            WorkflowCode = workflowCode,
            Mappings = { new() { Status = "Submitted", Mode = MigrationModes.Place, NodeId = nodeId } }
        };
    }
}
