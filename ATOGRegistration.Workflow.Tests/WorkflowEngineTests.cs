using Microsoft.EntityFrameworkCore;
using ATOGRegistration.Workflow.Data;
using ATOGRegistration.Workflow.Models.Constants;
using ATOGRegistration.Workflow.Interfaces;
using ATOGRegistration.Workflow.Models.Dtos;
using ATOGRegistration.Workflow.Models.Dtos.Runtime;
using ATOGRegistration.Workflow.Models.Enums;
using ATOGRegistration.Workflow.Tests.Infrastructure;
using static ATOGRegistration.Workflow.Tests.Infrastructure.TestWorkflows;

namespace ATOGRegistration.Workflow.Tests
{
    public class WorkflowEngineTests : IDisposable
    {
        private const string SubjectId = "app-1";

        private readonly WorkflowTestHost _host = new();

        public WorkflowEngineTests()
        {
            AddStandardUsers(_host.Directory);
            _host.Subjects.Add(SubjectId, Applicant, blockId: 1, districtId: 10);
        }

        public void Dispose() => _host.Dispose();

        // ------------------------------------------------------------------ helpers

        private async Task<string> StartAsync()
        {
            var service = await _host.PublishServiceAsync(ThreeLevelLicence);
            using var scope = _host.Scope();
            var result = await _host.Get<IWorkflowEngine>(scope).StartAsync(service, SubjectId, WorkflowTestHost.Actor(Applicant));
            Assert.True(result.Success, result.Message);
            return service;
        }

        private async Task<WorkflowResult<ActionOutcomeDto>> ActAsync(string userId, string actionKey, string? remarks = null,
            string? targetNodeId = null, string? targetUserId = null, List<string>? fields = null, string? idempotencyKey = null)
        {
            var task = (await _host.OpenTasksAsync(SubjectId)).First(t => t.Status != WfTaskStatus.Waiting);
            return await ActOnAsync(task.Id, userId, actionKey, remarks, targetNodeId, targetUserId, fields, idempotencyKey);
        }

        private async Task<WorkflowResult<ActionOutcomeDto>> ActOnAsync(Guid taskId, string userId, string actionKey, string? remarks = null,
            string? targetNodeId = null, string? targetUserId = null, List<string>? fields = null, string? idempotencyKey = null)
        {
            using var scope = _host.Scope();
            return await _host.Get<IWorkflowEngine>(scope).ExecuteActionAsync(new ExecuteActionRequest
            {
                TaskId = taskId,
                ActionKey = actionKey,
                Remarks = remarks,
                TargetNodeId = targetNodeId,
                TargetUserId = targetUserId,
                ReturnedFields = fields,
                IdempotencyKey = idempotencyKey
            }, WorkflowTestHost.Actor(userId));
        }

        private static void AssertOk(WorkflowResult result) => Assert.True(result.Success, result.Message);

        /// <summary>Drives the application from submission to the HQ step.</summary>
        private async Task MoveToHqAsync()
        {
            await StartAsync();
            AssertOk(await ActAsync(Inspector1, "fwd"));
            AssertOk(await ActAsync(Swo, "fwd"));
        }

        // ------------------------------------------------------------------ tests

        [Fact]
        public async Task Start_creates_pool_task_scoped_to_the_application_block_and_notifies_host()
        {
            await StartAsync();

            var task = await _host.SingleOpenTaskAsync(SubjectId);
            Assert.Equal("lvl1", task.NodeId);
            Assert.Null(task.AssignedToId);
            Assert.Equal(WfZoneLevel.Block, task.ZoneLevel);
            Assert.NotNull(task.DueOn);

            var instance = await _host.InstanceAsync(SubjectId);
            Assert.Equal(WfStatus.UnderReview, instance.Status);
            Assert.Equal(WfStatus.UnderReview, _host.Subjects.StatusChanges.Last().Status);
        }

        [Fact]
        public async Task Starting_twice_returns_the_existing_instance()
        {
            var service = await StartAsync();
            using var scope = _host.Scope();
            var again = await _host.Get<IWorkflowEngine>(scope).StartAsync(service, SubjectId, WorkflowTestHost.Actor(Applicant));

            Assert.True(again.Success);
            Assert.True(again.Data!.AlreadyProcessed);
        }

        [Fact]
        public async Task Officer_outside_the_zone_cannot_act()
        {
            await StartAsync();

            var result = await ActAsync(InspectorOtherBlock, "fwd");

            Assert.False(result.Success);
            Assert.Equal(WorkflowErrorCode.Forbidden, result.ErrorCode);
        }

        [Fact]
        public async Task Forward_assigns_next_step_directly_to_eligible_officer()
        {
            await StartAsync();

            AssertOk(await ActAsync(Inspector1, "fwd"));

            var task = await _host.SingleOpenTaskAsync(SubjectId);
            Assert.Equal("lvl2", task.NodeId);
            Assert.Equal(Swo, task.AssignedToId);
        }

        [Fact]
        public async Task Return_to_sender_goes_back_to_the_same_officer()
        {
            await StartAsync();
            AssertOk(await ActAsync(Inspector2, "fwd"));

            AssertOk(await ActAsync(Swo, "back", remarks: "Check documents"));

            var task = await _host.SingleOpenTaskAsync(SubjectId);
            Assert.Equal("lvl1", task.NodeId);
            Assert.Equal(Inspector2, task.AssignedToId); // not back to the pool
        }

        [Fact]
        public async Task Remarks_are_enforced()
        {
            await StartAsync();
            AssertOk(await ActAsync(Inspector1, "fwd"));

            var result = await ActAsync(Swo, "back");

            Assert.False(result.Success);
            Assert.Equal(WorkflowErrorCode.Validation, result.ErrorCode);
        }

        [Fact]
        public async Task Return_to_applicant_and_resubmit_comes_back_to_the_returning_officer()
        {
            await StartAsync();

            AssertOk(await ActAsync(Inspector1, "toApp", remarks: "Fix name", fields: new List<string> { "name", "dob" }));

            var applicantTask = await _host.SingleOpenTaskAsync(SubjectId);
            Assert.Equal(WfTaskType.Applicant, applicantTask.TaskType);
            Assert.Equal(Applicant, applicantTask.AssignedToId);
            Assert.Equal(new[] { "name", "dob" }, _host.Subjects.EditableFields[SubjectId]);
            Assert.Equal(WfStatus.ReturnedToApplicant, (await _host.InstanceAsync(SubjectId)).Status);

            // Only the applicant can resubmit
            Assert.Equal(WorkflowErrorCode.Forbidden, (await ActAsync(Inspector1, "resubmit")).ErrorCode);
            AssertOk(await ActAsync(Applicant, "resubmit"));

            var task = await _host.SingleOpenTaskAsync(SubjectId);
            Assert.Equal("lvl1", task.NodeId);
            Assert.Equal(Inspector1, task.AssignedToId);
            Assert.Equal(WfStatus.UnderReview, (await _host.InstanceAsync(SubjectId)).Status);
        }

        [Fact]
        public async Task Returned_application_handed_to_another_applicant_is_resubmitted_by_them()
        {
            const string NewApplicant = "vle-2";
            _host.Directory.AddUser(NewApplicant, "VLE");
            await StartAsync();
            AssertOk(await ActAsync(Inspector1, "toApp", remarks: "Fix name", fields: new List<string> { "name" }));

            using (var scope = _host.Scope())
            {
                var engine = _host.Get<IWorkflowEngine>(scope);
                Assert.Equal(WorkflowErrorCode.Validation, (await engine.ChangeApplicantAsync(
                    new ChangeApplicantRequest { SubjectId = SubjectId }, WorkflowTestHost.Actor(NewApplicant))).ErrorCode);
                AssertOk(await engine.ChangeApplicantAsync(
                    new ChangeApplicantRequest { SubjectId = SubjectId, NewApplicantUserId = NewApplicant, Remarks = "Applicant's OTP" },
                    WorkflowTestHost.Actor(NewApplicant)));
            }

            // The open correction step and the application now belong to the new applicant; status and step stay
            var applicantTask = await _host.SingleOpenTaskAsync(SubjectId);
            Assert.Equal((WfTaskType.Applicant, NewApplicant), (applicantTask.TaskType, applicantTask.AssignedToId));
            var instance = await _host.InstanceAsync(SubjectId);
            Assert.Equal((NewApplicant, WfStatus.ReturnedToApplicant), (instance.ApplicantUserId, instance.Status));
            Assert.Equal(WorkflowErrorCode.Forbidden, (await ActAsync(Applicant, "resubmit")).ErrorCode);
            AssertOk(await ActAsync(NewApplicant, "resubmit"));
            Assert.Equal("lvl1", (await _host.SingleOpenTaskAsync(SubjectId)).NodeId);

            using (var scope = _host.Scope())
            {
                var entry = await _host.Get<WorkflowDbContext>(scope).utblWfAuditLogs.AsNoTracking()
                    .SingleAsync(a => a.EventType == AuditEvents.ApplicantChanged);
                Assert.Equal(("Applicant's OTP", NewApplicant), (entry.Remarks, entry.ActorId));
            }
        }

        [Fact]
        public async Task Wired_return_can_skip_levels_and_reaches_the_original_officer()
        {
            await MoveToHqAsync();

            AssertOk(await ActAsync(Hq1, "toLvl1", remarks: "Site visit needed"));

            var task = await _host.SingleOpenTaskAsync(SubjectId);
            Assert.Equal("lvl1", task.NodeId);
            Assert.Equal(Inspector1, task.AssignedToId);

            // Return stack was truncated: forwarding again must not offer a stale "sender"
            AssertOk(await ActAsync(Inspector1, "fwd"));
            Assert.Equal("lvl2", (await _host.SingleOpenTaskAsync(SubjectId)).NodeId);
        }

        [Fact]
        public async Task Choose_step_only_allows_visited_steps()
        {
            await MoveToHqAsync();

            var invalid = await ActAsync(Hq1, "choose", targetNodeId: "pay");
            Assert.Equal(WorkflowErrorCode.Validation, invalid.ErrorCode);

            AssertOk(await ActAsync(Hq1, "choose", targetNodeId: "lvl2"));
            var task = await _host.SingleOpenTaskAsync(SubjectId);
            Assert.Equal("lvl2", task.NodeId);
            Assert.Equal(Swo, task.AssignedToId);
        }

        [Fact]
        public async Task Final_approval_then_payment_then_generation_completes_the_application()
        {
            await MoveToHqAsync();

            AssertOk(await ActAsync(Hq1, "approve"));

            var instance = await _host.InstanceAsync(SubjectId);
            Assert.True(instance.IsApproved);
            Assert.Equal(Hq1, instance.ApprovedById);
            Assert.Equal(WfStatus.ApprovedPaymentPending, instance.Status);
            var paymentTask = await _host.SingleOpenTaskAsync(SubjectId);
            Assert.Equal(WfTaskType.External, paymentTask.TaskType);

            using (var scope = _host.Scope())
            {
                var engine = _host.Get<IWorkflowEngine>(scope);

                // Generation is not possible before payment
                var early = await engine.CompleteGenerationAsync(new SubjectSignalRequest { SubjectId = SubjectId }, WorkflowTestHost.Actor(Hq1));
                Assert.Equal(WorkflowErrorCode.InvalidState, early.ErrorCode);

                AssertOk(await engine.CompletePaymentAsync(new SubjectSignalRequest { SubjectId = SubjectId, Reference = "PAY-123" }, WorkflowTestHost.Actor(Applicant)));
            }

            Assert.Equal(WfStatus.GenerationPending, (await _host.InstanceAsync(SubjectId)).Status);
            var generateTask = await _host.SingleOpenTaskAsync(SubjectId);
            Assert.Equal(WfTaskType.Generate, generateTask.TaskType);

            using (var scope = _host.Scope())
            {
                var engine = _host.Get<IWorkflowEngine>(scope);

                var notEligible = await engine.CompleteGenerationAsync(new SubjectSignalRequest { SubjectId = SubjectId }, WorkflowTestHost.Actor(Swo));
                Assert.Equal(WorkflowErrorCode.Forbidden, notEligible.ErrorCode);

                AssertOk(await engine.CompleteGenerationAsync(new SubjectSignalRequest { SubjectId = SubjectId, Reference = "LIC-001" }, WorkflowTestHost.Actor(Hq2)));
            }

            instance = await _host.InstanceAsync(SubjectId);
            Assert.Equal(WfStatus.Completed, instance.Status);
            Assert.NotNull(instance.CompletedOn);
            Assert.Empty(await _host.OpenTasksAsync(SubjectId));
            Assert.Equal(WfStatus.Completed, _host.Subjects.StatusChanges.Last().Status);
        }

        [Fact]
        public async Task Reject_ends_the_workflow_without_approval()
        {
            await MoveToHqAsync();

            AssertOk(await ActAsync(Hq1, "rej", remarks: "Not eligible"));

            var instance = await _host.InstanceAsync(SubjectId);
            Assert.Equal(WfStatus.Rejected, instance.Status);
            Assert.False(instance.IsApproved);
            Assert.NotNull(instance.CompletedOn);
        }

        [Fact]
        public async Task Consult_waits_for_reply_and_returns_to_the_same_officer()
        {
            await StartAsync();
            AssertOk(await ActAsync(Inspector1, "fwd"));

            AssertOk(await ActAsync(Swo, "consult", remarks: "Please advise", targetUserId: Hq1));

            var tasks = await _host.OpenTasksAsync(SubjectId);
            var parent = Assert.Single(tasks, t => t.TaskType == WfTaskType.Official);
            var consult = Assert.Single(tasks, t => t.TaskType == WfTaskType.Consult);
            Assert.Equal(WfTaskStatus.Waiting, parent.Status);
            Assert.Equal(Hq1, consult.AssignedToId);

            // Parent is blocked until the reply arrives
            Assert.Equal(WorkflowErrorCode.InvalidState, (await ActOnAsync(parent.Id, Swo, "fwd")).ErrorCode);

            AssertOk(await ActOnAsync(consult.Id, Hq1, "reply", remarks: "Looks fine"));

            parent = await _host.SingleOpenTaskAsync(SubjectId);
            Assert.NotEqual(WfTaskStatus.Waiting, parent.Status);
            AssertOk(await ActOnAsync(parent.Id, Swo, "fwd"));
            Assert.Equal("lvl3", (await _host.SingleOpenTaskAsync(SubjectId)).NodeId);
        }

        [Fact]
        public async Task Consult_target_must_hold_an_allowed_role()
        {
            await StartAsync();
            AssertOk(await ActAsync(Inspector1, "fwd"));

            var result = await ActAsync(Swo, "consult", targetUserId: Inspector2);

            Assert.Equal(WorkflowErrorCode.Validation, result.ErrorCode);
        }

        [Fact]
        public async Task Transfer_hands_the_task_to_another_eligible_officer()
        {
            await MoveToHqAsync();

            AssertOk(await ActAsync(Hq1, "transfer", targetUserId: Hq2));

            var task = await _host.SingleOpenTaskAsync(SubjectId);
            Assert.Equal(Hq2, task.AssignedToId);
            Assert.Equal(WorkflowErrorCode.Forbidden, (await ActAsync(Hq1, "approve")).ErrorCode);
            AssertOk(await ActAsync(Hq2, "approve"));
        }

        [Fact]
        public async Task Repeated_idempotency_key_is_processed_once()
        {
            await StartAsync();
            var task = await _host.SingleOpenTaskAsync(SubjectId);

            AssertOk(await ActOnAsync(task.Id, Inspector1, "fwd", idempotencyKey: "click-1"));
            var repeat = await ActOnAsync(task.Id, Inspector1, "fwd", idempotencyKey: "click-1");

            Assert.True(repeat.Success);
            Assert.True(repeat.Data!.AlreadyProcessed);
            Assert.Equal("lvl2", (await _host.SingleOpenTaskAsync(SubjectId)).NodeId);
        }

        [Fact]
        public async Task Completed_task_cannot_be_acted_on_again()
        {
            await StartAsync();
            var task = await _host.SingleOpenTaskAsync(SubjectId);
            AssertOk(await ActOnAsync(task.Id, Inspector1, "fwd"));

            var again = await ActOnAsync(task.Id, Inspector2, "fwd");

            Assert.Equal(WorkflowErrorCode.Conflict, again.ErrorCode);
        }

        [Fact]
        public async Task Withdraw_is_applicant_only_and_cancels_open_tasks()
        {
            await StartAsync();
            using var scope = _host.Scope();
            var engine = _host.Get<IWorkflowEngine>(scope);

            var byOfficer = await engine.WithdrawAsync(new SubjectSignalRequest { SubjectId = SubjectId }, WorkflowTestHost.Actor(Inspector1));
            Assert.Equal(WorkflowErrorCode.Forbidden, byOfficer.ErrorCode);

            AssertOk(await engine.WithdrawAsync(new SubjectSignalRequest { SubjectId = SubjectId, Remarks = "No longer needed" }, WorkflowTestHost.Actor(Applicant)));

            Assert.Equal(WfStatus.Withdrawn, (await _host.InstanceAsync(SubjectId)).Status);
            Assert.Empty(await _host.OpenTasksAsync(SubjectId));
        }

        [Fact]
        public async Task Admin_move_requires_reason_and_reopens_at_the_chosen_step()
        {
            await MoveToHqAsync();
            AssertOk(await ActAsync(Hq1, "rej", remarks: "Rejected"));

            using var scope = _host.Scope();
            var engine = _host.Get<IWorkflowEngine>(scope);

            var noReason = await engine.AdminMoveAsync(new AdminMoveRequest { SubjectId = SubjectId, NodeId = "lvl3" }, WorkflowTestHost.Admin);
            Assert.Equal(WorkflowErrorCode.Validation, noReason.ErrorCode);

            AssertOk(await engine.AdminMoveAsync(new AdminMoveRequest { SubjectId = SubjectId, NodeId = "lvl3", Reason = "Appeal accepted" }, WorkflowTestHost.Admin));

            var instance = await _host.InstanceAsync(SubjectId);
            Assert.Null(instance.CompletedOn);
            Assert.Equal(WfStatus.UnderReview, instance.Status);
            Assert.Equal("lvl3", (await _host.SingleOpenTaskAsync(SubjectId)).NodeId);
        }

        [Fact]
        public async Task Condition_routes_on_form_data()
        {
            _host.Subjects.Add("small", Applicant, dataJson: """{ "amount": 500 }""");
            _host.Subjects.Add("large", Applicant, dataJson: """{ "amount": "2500" }""");
            var service = await _host.PublishServiceAsync(ConditionRouting, "COND");

            using var scope = _host.Scope();
            var engine = _host.Get<IWorkflowEngine>(scope);
            var small = await engine.StartAsync(service, "small", WorkflowTestHost.Actor(Applicant));
            var large = await engine.StartAsync(service, "large", WorkflowTestHost.Actor(Applicant));

            Assert.Equal(WfStatus.Approved, small.Data!.Status);
            Assert.True(small.Data.IsApproved);
            Assert.Equal(WfStatus.UnderReview, large.Data!.Status);
            Assert.Equal("hq", large.Data.CurrentNodeId);
        }
    }
}
