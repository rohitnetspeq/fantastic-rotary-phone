using ATOGRegistration.Workflow.Interfaces;
using ATOGRegistration.Workflow.Models.Dtos;
using ATOGRegistration.Workflow.Models.Dtos.Runtime;
using ATOGRegistration.Workflow.Models.Enums;
using ATOGRegistration.Workflow.Tests.Infrastructure;
using static ATOGRegistration.Workflow.Tests.Infrastructure.TestWorkflows;

namespace ATOGRegistration.Workflow.Tests
{
    /// <summary>
    /// "Officer picks who acts next": a wired or send-to-step button lists the officers eligible for the step it leads to
    /// (that step's role and jurisdiction, for this application) and the task goes to the one picked.
    /// </summary>
    public class WorkflowNextOfficerTests : IDisposable
    {
        private const string SubjectId = "app-1";
        private const string Swo2 = "swo-2", SwoOtherDistrict = "swo-other";

        // Block verification's "Verify & Forward" must name the district officer; HQ's "Send to step" may name one
        private static readonly string Workflow = ThreeLevelLicence
            .Replace("{ \"key\": \"fwd\",   \"kind\": \"wired\",     \"label\": \"Verify & Forward\" }",
                "{ \"key\": \"fwd\",   \"kind\": \"wired\",     \"label\": \"Verify & Forward\", \"pickNextOfficer\": \"required\" }")
            .Replace("{ \"key\": \"choose\",   \"kind\": \"chooseStep\", \"label\": \"Send to step...\", \"allowed\": \"visited\" }",
                "{ \"key\": \"choose\",   \"kind\": \"chooseStep\", \"label\": \"Send to step...\", \"allowed\": \"visited\", \"pickNextOfficer\": \"optional\" }");

        private readonly WorkflowTestHost _host = new();

        public WorkflowNextOfficerTests()
        {
            AddStandardUsers(_host.Directory);
            _host.Directory.AddUser(Swo2, "SWO", WfZoneLevel.District, 10).AddUser(SwoOtherDistrict, "SWO", WfZoneLevel.District, 11);
            _host.Subjects.Add(SubjectId, Applicant, blockId: 1);
        }

        public void Dispose() => _host.Dispose();

        private async Task StartAsync(string workflow)
        {
            var service = await _host.PublishServiceAsync(workflow);
            using var scope = _host.Scope();
            Assert.True((await _host.Get<IWorkflowEngine>(scope).StartAsync(service, SubjectId, WorkflowTestHost.Actor(Applicant))).Success);
        }

        private async Task<WorkflowResult<ActionOutcomeDto>> ActAsync(string userId, string actionKey, string? nextOfficer = null, string? targetNodeId = null)
        {
            var task = await _host.SingleOpenTaskAsync(SubjectId);
            using var scope = _host.Scope();
            return await _host.Get<IWorkflowEngine>(scope).ExecuteActionAsync(new ExecuteActionRequest
            {
                TaskId = task.Id, ActionKey = actionKey, NextOfficerId = nextOfficer, TargetNodeId = targetNodeId
            }, WorkflowTestHost.Actor(userId));
        }

        private async Task<List<string>> CandidatesAsync(string userId, string actionKey, string? targetNodeId = null)
        {
            var task = await _host.SingleOpenTaskAsync(SubjectId);
            using var scope = _host.Scope();
            var result = await _host.Get<IWorkflowQueryService>(scope).GetNextOfficerCandidatesAsync(task.Id, actionKey, targetNodeId, userId);
            Assert.True(result.Success, result.Message);
            return result.Data!.Select(u => u.UserId).OrderBy(u => u).ToList();
        }

        [Fact]
        public async Task The_officer_picks_one_of_the_next_steps_officers_and_it_goes_to_them()
        {
            await StartAsync(Workflow);

            // The district's SWOs only (the application is in district 10)
            Assert.Equal(new[] { Swo, Swo2 }.OrderBy(u => u), await CandidatesAsync(Inspector1, "fwd"));

            using (var scope = _host.Scope())
            {
                var detail = (await _host.Get<IWorkflowQueryService>(scope).GetActionableTaskAsync(SubjectId, Inspector1)).Data!;
                var fwd = detail.Actions.Single(a => a.Key == "fwd");
                Assert.Equal(("required", "District Verification"), (fwd.PickNextOfficer, fwd.NextStepName));
            }

            var none = await ActAsync(Inspector1, "fwd");
            Assert.False(none.Success);
            Assert.Contains("Choose the officer", none.Message);
            Assert.False((await ActAsync(Inspector1, "fwd", SwoOtherDistrict)).Success); // another district

            var picked = await ActAsync(Inspector1, "fwd", Swo2);
            Assert.True(picked.Success, picked.Message);
            var task = await _host.SingleOpenTaskAsync(SubjectId);
            Assert.Equal(("lvl2", Swo2), (task.NodeId, task.AssignedToId));
        }

        [Fact]
        public async Task Send_to_step_lists_the_officers_of_the_chosen_step_and_picking_is_optional()
        {
            await StartAsync(Workflow);
            Assert.True((await ActAsync(Inspector1, "fwd", Swo)).Success);
            using (var scope = _host.Scope())
            {
                var task = await _host.SingleOpenTaskAsync(SubjectId);
                Assert.True((await _host.Get<IWorkflowEngine>(scope).ExecuteActionAsync(new ExecuteActionRequest { TaskId = task.Id, ActionKey = "fwd" }, WorkflowTestHost.Actor(Swo))).Success);
            }

            // At HQ: back to block verification, picking one of the block's inspectors
            Assert.Empty(await CandidatesAsync(Hq1, "choose")); // no step chosen yet
            Assert.Equal(new[] { Inspector1, Inspector2 }.OrderBy(u => u), await CandidatesAsync(Hq1, "choose", "lvl1"));

            var sent = await ActAsync(Hq1, "choose", Inspector2, "lvl1");
            Assert.True(sent.Success, sent.Message);
            Assert.Equal(Inspector2, (await _host.SingleOpenTaskAsync(SubjectId)).AssignedToId);
        }

        [Fact]
        public void Picking_needs_a_button_leading_to_an_officer_step()
        {
            // HQ's Approve leads to the payment wait: nobody to pick there
            var invalid = ThreeLevelLicence.Replace(
                "{ \"key\": \"approve\",  \"kind\": \"wired\",      \"label\": \"Approve\", \"finalApproval\": true }",
                "{ \"key\": \"approve\",  \"kind\": \"wired\",      \"label\": \"Approve\", \"finalApproval\": true, \"pickNextOfficer\": \"optional\" }");
            using var scope = _host.Scope();
            var definitions = _host.Get<IWorkflowDefinitionService>(scope);
            Assert.Contains(definitions.Validate(invalid).Issues, i => i.Message.Contains("does not lead to an officer step"));
            Assert.DoesNotContain(definitions.Validate(Workflow).Issues, i => i.Message.Contains("next officer") || i.Message.Contains("officer step assigned"));
        }
    }
}
