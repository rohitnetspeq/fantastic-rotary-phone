using Microsoft.EntityFrameworkCore;
using ATOGRegistration.Workflow.Data;
using ATOGRegistration.Workflow.Interfaces;
using ATOGRegistration.Workflow.Models.Constants;
using ATOGRegistration.Workflow.Models.Dtos;
using ATOGRegistration.Workflow.Models.Dtos.Definitions;
using ATOGRegistration.Workflow.Models.Dtos.Runtime;
using ATOGRegistration.Workflow.Models.Enums;
using ATOGRegistration.Workflow.Tests.Infrastructure;
using System.Text.Json;
using static ATOGRegistration.Workflow.Tests.Infrastructure.TestWorkflows;

namespace ATOGRegistration.Workflow.Tests
{
    /// <summary>The sample workflows in docs/workflow-samples are valid, and the complete one runs end to end.</summary>
    public class WorkflowSampleTests : IDisposable
    {
        /// <summary>The samples' roles are the names created on Sikkim GO ("ATOGRegistration RO", …).</summary>
        private const string SampleRolePrefix = "ATOGRegistration ";

        private const string SubjectId = "sample-app";
        private readonly WorkflowTestHost _host = new();

        public WorkflowSampleTests()
        {
            AddStandardUsers(_host.Directory, SampleRolePrefix);
        }

        public void Dispose() => _host.Dispose();

        public static IEnumerable<object[]> Samples() =>
            Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "Samples"), "*.json")
                .OrderBy(f => f)
                .Select(f => new object[] { Path.GetFileName(f) });

        /// <summary>The sample's graph, with its named-officer placeholders (filled by the SQL script) set to test users.</summary>
        private static string DefinitionOf(string file)
        {
            using var sample = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Samples", file)));
            return sample.RootElement.GetProperty("definition").GetRawText()
                .Replace("__ESTAB_ID__", Swo).Replace("__ESTAB_NAME__", "Establishment Officer")
                .Replace("__PS_ID__", Hq2).Replace("__PS_NAME__", "PS")
                .Replace("__PD_ID__", Hq1).Replace("__PD_NAME__", "Principal Director");
        }

        [Fact]
        public void All_fourteen_samples_are_present() => Assert.Equal(14, Samples().Count());

        [Theory]
        [MemberData(nameof(Samples))]
        public void Sample_is_valid(string file)
        {
            using var scope = _host.Scope();
            var result = _host.Get<IWorkflowDefinitionService>(scope).Validate(DefinitionOf(file));
            var errors = result.Issues.Where(i => i.Severity == ValidationSeverity.Error).Select(i => i.Message).ToList();
            Assert.True(errors.Count == 0, file + ": " + string.Join(" | ", errors));
        }

        private async Task<WorkflowResult<ActionOutcomeDto>> ActAsync(string userId, string actionKey, string? remarks = null, string? stageForm = null)
        {
            var task = await _host.SingleOpenTaskAsync(SubjectId);
            using var scope = _host.Scope();
            return await _host.Get<IWorkflowEngine>(scope).ExecuteActionAsync(
                new ExecuteActionRequest { TaskId = task.Id, ActionKey = actionKey, Remarks = remarks, StageFormData = stageForm },
                WorkflowTestHost.Actor(userId));
        }

        private async Task<string> AtAsync() => (await _host.InstanceAsync(SubjectId)).CurrentNodeId;

        [Fact]
        public async Task Named_officers_sample_routes_through_the_specific_users()
        {
            _host.Subjects.Add(SubjectId, Applicant, dataJson: "{\"leaveDays\":40}");
            var service = await _host.PublishServiceAsync(DefinitionOf("09_sample_09_named_officers.json"));
            using (var scope = _host.Scope())
                Assert.True((await _host.Get<IWorkflowEngine>(scope).StartAsync(service, SubjectId, WorkflowTestHost.Actor(Applicant))).Success);

            // Applicant not posted: any section head (SWO) may recommend; then the named Establishment Officer's desk
            Assert.True((await ActAsync(Swo, "recommend")).Success);
            var estab = await _host.SingleOpenTaskAsync(SubjectId);
            Assert.Equal(("estab", Swo), (estab.NodeId, estab.AssignedToId));
            Assert.Equal(WorkflowErrorCode.Validation, (await ActAsync(Swo, "balanceOk")).ErrorCode); // leave balance form required
            Assert.True((await ActAsync(Swo, "balanceOk", stageForm: "{\"serviceBookChecked\":true,\"balanceBefore\":60,\"daysApplied\":40}")).Success);

            // Department head sanctions; over 30 days it goes to the PS's desk, then the Principal Director's
            Assert.True((await ActAsync(Hq2, "sanction")).Success);
            Assert.Equal(("ps", Hq2), ((await _host.SingleOpenTaskAsync(SubjectId)).NodeId, (await _host.SingleOpenTaskAsync(SubjectId)).AssignedToId));
            Assert.True((await ActAsync(Hq2, "putUp")).Success);
            Assert.Equal(("director", Hq1), ((await AtAsync()), (await _host.SingleOpenTaskAsync(SubjectId)).AssignedToId));

            // Sent back: it returns to the same department head, not to the pool
            Assert.True((await ActAsync(Hq1, "toDept", "Attach the substitute arrangement")).Success);
            Assert.Equal(("dept", Hq2), ((await AtAsync()), (await _host.SingleOpenTaskAsync(SubjectId)).AssignedToId));
            Assert.True((await ActAsync(Hq2, "sanction")).Success);
            Assert.True((await ActAsync(Hq2, "putUp")).Success);
            Assert.True((await ActAsync(Hq1, "sanction", stageForm: "{\"decision\":\"sanction\",\"note\":\"Sanctioned.\"}")).Success);

            // The sanction order is issued by the department head who handled it
            var order = await _host.SingleOpenTaskAsync(SubjectId);
            Assert.Equal(("order", Hq2), (order.NodeId, order.AssignedToId));
            Assert.True((await ActAsync(Hq2, "issue")).Success);
            var instance = await _host.InstanceAsync(SubjectId);
            Assert.Equal((WfStatus.Approved, "sanctioned"), (instance.Status, instance.CurrentNodeId));
        }

        [Fact]
        public async Task Complete_sample_runs_from_submission_to_certificate()
        {
            _host.Subjects.Add(SubjectId, Applicant, blockId: 1, districtId: 10,
                dataJson: "{\"residencyStatus\":\"Local\",\"CertificateType\":\"Permanent\"}");
            var service = await _host.PublishServiceAsync(DefinitionOf("08_sample_08_complete.json"));
            using (var scope = _host.Scope())
                Assert.True((await _host.Get<IWorkflowEngine>(scope).StartAsync(service, SubjectId, WorkflowTestHost.Actor(Applicant))).Success);

            // Local resident: straight to the block inspection, which must be pulled; the report is required to recommend
            Assert.Equal("inspect", await AtAsync());
            Assert.True((await ActAsync(Inspector1, ActionKinds.Pull)).Success);
            Assert.Equal(WorkflowErrorCode.Validation, (await ActAsync(Inspector1, "recommend")).ErrorCode);

            // Returned: the applicant is told; the resubmission goes through the Condition back to the inspector
            Assert.True((await ActAsync(Inspector1, "toApp", "Upload a clearer certificate")).Success);
            Assert.True((await ActAsync(Applicant, ActionKinds.Resubmit)).Success);
            Assert.Equal("inspect", await AtAsync());
            Assert.Equal(Inspector1, (await _host.SingleOpenTaskAsync(SubjectId)).AssignedToId);

            Assert.True((await ActAsync(Inspector1, "recommend", stageForm: "{\"siteVisited\":true,\"recommendation\":\"recommended\"}")).Success);
            Assert.Equal("district", await AtAsync());
            Assert.True((await ActAsync(Swo, "fwd")).Success);
            Assert.True((await ActAsync(Hq1, "approve")).Success);
            Assert.Equal((WfStatus.ApprovedPaymentPending, "pay"), ((await _host.InstanceAsync(SubjectId)).Status, await AtAsync()));

            // Fee paid, then the certificate is generated by the HQ officer who approved
            using (var scope = _host.Scope())
            {
                var engine = _host.Get<IWorkflowEngine>(scope);
                Assert.True((await engine.SignalEventAsync(new EventSignalRequest { SubjectId = SubjectId, EventKey = "payment", Reference = "PAY-1" }, WorkflowActor.System)).Success);
            }
            var generate = await _host.SingleOpenTaskAsync(SubjectId);
            Assert.Equal((WfTaskType.Generate, Hq1), (generate.TaskType, generate.AssignedToId));
            using (var scope = _host.Scope())
            {
                var generated = await _host.Get<IWorkflowEngine>(scope).CompleteGenerationAsync(
                    new SubjectSignalRequest { SubjectId = SubjectId, Reference = "CERT-1" }, WorkflowTestHost.Actor(Hq1));
                Assert.True(generated.Success, generated.Message);
            }

            var instance = await _host.InstanceAsync(SubjectId);
            Assert.Equal((WfStatus.Completed, "completed", true), (instance.Status, instance.CurrentNodeId, instance.IsApproved));

            // Notifications: returned, issued (applicant) and issued (SWOs), in that order
            using (var scope = _host.Scope())
            {
                var messages = await _host.Get<WorkflowDbContext>(scope).utblWfOutbox.AsNoTracking()
                    .Where(o => o.EventType == OutboxEvents.Notify).OrderBy(o => o.Id).Select(o => o.PayloadJson).ToListAsync();
                Assert.Equal(3, messages.Count);
                Assert.Contains("needs corrections", messages[0]);
                Assert.Contains("certificate for application", messages[1]);
                Assert.Contains("Certificate issued for application", messages[2]);
            }
        }
    }
}
