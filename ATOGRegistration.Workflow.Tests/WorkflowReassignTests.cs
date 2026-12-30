using Microsoft.EntityFrameworkCore;
using ATOGRegistration.Workflow.Data;
using ATOGRegistration.Workflow.Interfaces;
using ATOGRegistration.Workflow.Models.Constants;
using ATOGRegistration.Workflow.Models.Dtos;
using ATOGRegistration.Workflow.Models.Dtos.Runtime;
using ATOGRegistration.Workflow.Models.Enums;
using ATOGRegistration.Workflow.Tests.Infrastructure;
using static ATOGRegistration.Workflow.Tests.Infrastructure.TestWorkflows;

namespace ATOGRegistration.Workflow.Tests
{
    /// <summary>Supervisors reassigning applications at an officer step (ReviewParams.Reassign).</summary>
    public class WorkflowReassignTests : IDisposable
    {
        private const string SubjectId = "app-1";
        private const string Supervisor = "sup1";
        private const string SupervisorOtherBlock = "sup-other";

        // Block Verification: officers pull; block supervisors of the application's block may reassign
        private static readonly string ReassignWorkflow = ThreeLevelLicence.Replace(
            "\"slaHours\": 72,",
            "\"slaHours\": 72, \"requirePull\": true, \"reassign\": { \"by\": \"role\", \"roles\": [\"Block Supervisor\"], \"zoneLevel\": \"Block\", \"label\": \"Allot to officer\" },");

        private readonly WorkflowTestHost _host = new();

        public WorkflowReassignTests()
        {
            AddStandardUsers(_host.Directory);
            _host.Directory
                .AddUser(Supervisor, "Block Supervisor", WfZoneLevel.Block, 1)
                .AddUser(SupervisorOtherBlock, "Block Supervisor", WfZoneLevel.Block, 2);
            _host.Subjects.Add(SubjectId, Applicant, blockId: 1);
        }

        public void Dispose() => _host.Dispose();

        private async Task StartAsync(string definition)
        {
            var service = await _host.PublishServiceAsync(definition);
            using var scope = _host.Scope();
            Assert.True((await _host.Get<IWorkflowEngine>(scope).StartAsync(service, SubjectId, WorkflowTestHost.Actor(Applicant))).Success);
        }

        private async Task<WorkflowResult<ActionOutcomeDto>> ActAsync(string userId, string actionKey, string? remarks = null)
        {
            var task = await _host.SingleOpenTaskAsync(SubjectId);
            using var scope = _host.Scope();
            return await _host.Get<IWorkflowEngine>(scope).ExecuteActionAsync(
                new ExecuteActionRequest { TaskId = task.Id, ActionKey = actionKey, Remarks = remarks }, WorkflowTestHost.Actor(userId));
        }

        private async Task<WorkflowResult<ActionOutcomeDto>> ReassignAsync(string userId, string targetUserId, string? remarks = null)
        {
            using var scope = _host.Scope();
            return await _host.Get<IWorkflowEngine>(scope).ReassignAsync(
                new ReassignRequest { SubjectId = SubjectId, TargetUserId = targetUserId, Remarks = remarks }, WorkflowTestHost.Actor(userId));
        }

        private async Task<AvailableActionDto?> ReassignActionAsync(string userId)
        {
            using var scope = _host.Scope();
            return await _host.Get<IWorkflowQueryService>(scope).GetReassignActionAsync(SubjectId, userId);
        }

        [Fact]
        public async Task Supervisor_reassigns_a_pulled_application_to_another_officer_of_the_step()
        {
            await StartAsync(ReassignWorkflow);
            Assert.True((await ActAsync(Inspector1, ActionKinds.Pull)).Success);

            // Offered to the block's supervisor only: not the officer who has it, other officers or other blocks
            var offered = await ReassignActionAsync(Supervisor);
            Assert.Equal((ActionKinds.Reassign, "Allot to officer"), (offered!.Kind, offered.Label));
            Assert.Null(await ReassignActionAsync(Inspector1));
            Assert.Null(await ReassignActionAsync(Inspector2));
            Assert.Null(await ReassignActionAsync(SupervisorOtherBlock));

            using (var scope = _host.Scope())
            {
                var candidates = await _host.Get<IWorkflowQueryService>(scope).GetReassignCandidatesAsync(SubjectId, Supervisor);
                Assert.Equal(new[] { Inspector2 }, candidates.Data!.Select(u => u.UserId));
            }

            Assert.Equal(WorkflowErrorCode.Forbidden, (await ReassignAsync(Inspector2, Inspector2)).ErrorCode);
            Assert.Equal(WorkflowErrorCode.Validation, (await ReassignAsync(Supervisor, InspectorOtherBlock)).ErrorCode);
            Assert.Equal(WorkflowErrorCode.Validation, (await ReassignAsync(Supervisor, Inspector1)).ErrorCode);

            var moved = await ReassignAsync(Supervisor, Inspector2, "Inspector 1 is on leave");
            Assert.True(moved.Success, moved.Message);

            // The new officer has it as pulled, with the step's buttons; status and step stay
            var task = await _host.SingleOpenTaskAsync(SubjectId);
            Assert.Equal((Inspector2, Inspector2, WfTaskStatus.Claimed, "lvl1"), (task.AssignedToId, task.ClaimedById, task.Status, task.NodeId));
            Assert.Equal(WfStatus.InProgress, (await _host.InstanceAsync(SubjectId)).Status);
            Assert.Equal(WorkflowErrorCode.Forbidden, (await ActAsync(Inspector1, "fwd")).ErrorCode);
            Assert.True((await ActAsync(Inspector2, "fwd")).Success);

            using (var scope = _host.Scope())
            {
                var entry = await _host.Get<WorkflowDbContext>(scope).utblWfAuditLogs.AsNoTracking()
                    .SingleAsync(a => a.EventType == AuditEvents.Reassigned);
                Assert.StartsWith("Reassigned from ", entry.ActionLabel);
                Assert.Equal(("Inspector 1 is on leave", Supervisor), (entry.Remarks, entry.ActorId));
            }
        }

        [Fact]
        public async Task Supervisor_allots_an_application_still_in_the_pool()
        {
            await StartAsync(ReassignWorkflow);

            var offered = await ReassignActionAsync(Supervisor);
            Assert.NotNull(offered);
            Assert.True((await ReassignAsync(Supervisor, Inspector1)).Success);

            var task = await _host.SingleOpenTaskAsync(SubjectId);
            Assert.Equal((Inspector1, WfTaskStatus.Claimed), (task.ClaimedById, task.Status));
            Assert.Equal(WfStatus.InProgress, (await _host.InstanceAsync(SubjectId)).Status);

            using (var scope = _host.Scope())
            {
                var entry = await _host.Get<WorkflowDbContext>(scope).utblWfAuditLogs.AsNoTracking()
                    .SingleAsync(a => a.EventType == AuditEvents.Reassigned);
                Assert.StartsWith("Reassigned to ", entry.ActionLabel);
            }
        }

        [Fact]
        public async Task Steps_without_the_setting_cannot_be_reassigned()
        {
            await StartAsync(ThreeLevelLicence);

            Assert.Null(await ReassignActionAsync(Supervisor));
            Assert.Equal(WorkflowErrorCode.InvalidState, (await ReassignAsync(Supervisor, Inspector2)).ErrorCode);
        }

        [Fact]
        public async Task Resubmission_can_start_the_workflow_again()
        {
            // District's "Return to Applicant" restarts the workflow on resubmission
            var restart = ThreeLevelLicence.Replace(
                "{ \"key\": \"toApp\",   \"kind\": \"applicant\", \"label\": \"Return to Applicant\", \"remarks\": true },",
                "{ \"key\": \"toApp\",   \"kind\": \"applicant\", \"label\": \"Return to Applicant\", \"remarks\": true, \"resubmitMode\": \"start\" },");
            Assert.NotEqual(ThreeLevelLicence, restart);
            await StartAsync(restart);

            Assert.True((await ActAsync(Inspector1, "fwd")).Success);
            Assert.True((await ActAsync(Swo, "toApp", "Wrong district")).Success);
            Assert.True((await ActAsync(Applicant, ActionKinds.Resubmit)).Success);

            // Back at the first step's pool, not at District Verification
            var instance = await _host.InstanceAsync(SubjectId);
            var task = await _host.SingleOpenTaskAsync(SubjectId);
            Assert.Equal(("lvl1", WfStatus.UnderReview), (instance.CurrentNodeId, instance.Status));
            Assert.Null(task.AssignedToId);
        }

        [Fact]
        public async Task Applicant_step_of_the_process_shows_pending_with_applicant()
        {
            const string definition = """
            {
              "code": "PROCESS_WF",
              "nodes": [
                { "id": "trigger", "type": "applicationSubmitted", "name": "Submitted" },
                { "id": "docs", "type": "applicantAction", "name": "Upload sale deed",
                  "params": { "kind": "upload", "status": "PendingWithApplicant" } },
                { "id": "check", "type": "review", "name": "Check",
                  "params": { "assign": { "by": "role", "roles": ["HQ Official"] },
                    "actions": [ { "key": "ok", "kind": "wired", "label": "Approve" } ] } },
                { "id": "done", "type": "end", "name": "Done", "params": { "outcome": "Completed" } }
              ],
              "connections": [
                { "from": "trigger", "output": "next", "to": "docs" },
                { "from": "docs", "output": "resubmitted", "to": "check" },
                { "from": "check", "output": "ok", "to": "done" }
              ]
            }
            """;
            await StartAsync(definition);

            Assert.Equal(WfStatus.PendingWithApplicant, (await _host.InstanceAsync(SubjectId)).Status);
            Assert.Equal(WfStatus.PendingWithApplicant, _host.Subjects.StatusChanges[^1].Status);
            Assert.Equal("Pending with applicant", _host.Subjects.StatusChanges[^1].StatusName);

            var task = await _host.SingleOpenTaskAsync(SubjectId);
            using var scope = _host.Scope();
            var submitted = await _host.Get<IWorkflowEngine>(scope).ExecuteActionAsync(
                new ExecuteActionRequest { TaskId = task.Id, ActionKey = OutputKeys.Resubmitted }, WorkflowTestHost.Actor(Applicant));
            Assert.True(submitted.Success, submitted.Message);
            Assert.Equal(WfStatus.UnderReview, submitted.Data!.Status);
        }
    }
}
