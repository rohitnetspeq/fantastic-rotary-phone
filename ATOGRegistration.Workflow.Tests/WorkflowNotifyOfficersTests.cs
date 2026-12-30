using ATOGRegistration.Workflow.Interfaces;
using ATOGRegistration.Workflow.Models.Constants;
using ATOGRegistration.Workflow.Models.Dtos;
using ATOGRegistration.Workflow.Models.Dtos.Definitions;
using ATOGRegistration.Workflow.Models.Dtos.Runtime;
using ATOGRegistration.Workflow.Models.Enums;
using ATOGRegistration.Workflow.Services.Background;
using ATOGRegistration.Workflow.Tests.Infrastructure;
using static ATOGRegistration.Workflow.Tests.Infrastructure.TestWorkflows;

namespace ATOGRegistration.Workflow.Tests
{
    /// <summary>
    /// A Notify step on the arrow between two officer steps: the button still leads to the officer step after it (the
    /// officer picks who acts next, returns go back to the same officer), and the message goes officer to officer: the
    /// one who acted, the next officer (the one picked), an earlier step's officer, a role in the application's area.
    /// </summary>
    public class WorkflowNotifyOfficersTests : IDisposable
    {
        private const string SubjectId = "app-1";
        private const string Swo2 = "swo-2";

        private readonly WorkflowTestHost _host = new();

        public WorkflowNotifyOfficersTests()
        {
            AddStandardUsers(_host.Directory);
            _host.Directory.AddUser(Swo2, "SWO", WfZoneLevel.District, 10);
            _host.Subjects.Add(SubjectId, Applicant, blockId: 1);
        }

        public void Dispose() => _host.Dispose();

        /// <summary>Block → [Notify] → District, and District → [Notify] → HQ; HQ's return to the block goes through a Notify too.</summary>
        private static string Workflow(string toDistrict, string toHq) => ThreeLevelLicence
            .Replace("{ \"key\": \"fwd\",   \"kind\": \"wired\",     \"label\": \"Verify & Forward\" }",
                "{ \"key\": \"fwd\",   \"kind\": \"wired\",     \"label\": \"Verify & Forward\", \"pickNextOfficer\": \"required\" }")
            .Replace("{ \"id\": \"done\", \"type\": \"end\"",
                $"{{ \"id\": \"tellDistrict\", \"type\": \"notify\", \"name\": \"Tell the district\", \"params\": {{ {toDistrict}, \"message\": \"Application {{number}} was sent to you.\" }} }},\n"
                + $"{{ \"id\": \"tellHq\", \"type\": \"notify\", \"name\": \"Tell HQ\", \"params\": {{ {toHq}, \"message\": \"Application {{number}} went to HQ.\" }} }},\n"
                + "{ \"id\": \"tellBlock\", \"type\": \"notify\", \"name\": \"Tell the block\", \"params\": { \"to\": [\"nextOfficer\"], \"message\": \"Application {number} is back.\" } },\n"
                + "{ \"id\": \"done\", \"type\": \"end\"")
            .Replace("{ \"from\": \"lvl1\",    \"output\": \"fwd\",       \"to\": \"lvl2\" }",
                "{ \"from\": \"lvl1\", \"output\": \"fwd\", \"to\": \"tellDistrict\" }, { \"from\": \"tellDistrict\", \"output\": \"next\", \"to\": \"lvl2\" }")
            .Replace("{ \"from\": \"lvl2\",    \"output\": \"fwd\",       \"to\": \"lvl3\" }",
                "{ \"from\": \"lvl2\", \"output\": \"fwd\", \"to\": \"tellHq\" }, { \"from\": \"tellHq\", \"output\": \"next\", \"to\": \"lvl3\" }")
            .Replace("{ \"from\": \"lvl3\",    \"output\": \"toLvl1\",    \"to\": \"lvl1\" }",
                "{ \"from\": \"lvl3\", \"output\": \"toLvl1\", \"to\": \"tellBlock\" }, { \"from\": \"tellBlock\", \"output\": \"next\", \"to\": \"lvl1\" }");

        private static readonly string Default = Workflow("\"to\": [\"nextOfficer\"]",
            "\"to\": [\"actor\", \"stepOfficer\", \"role\"], \"stepNodeId\": \"lvl1\", \"roles\": [\"Inspectors\"], \"zoneLevel\": \"Block\"");

        private async Task StartAsync(string workflow)
        {
            var service = await _host.PublishServiceAsync(workflow);
            using var scope = _host.Scope();
            Assert.True((await _host.Get<IWorkflowEngine>(scope).StartAsync(service, SubjectId, WorkflowTestHost.Actor(Applicant))).Success);
        }

        private async Task<WorkflowResult<ActionOutcomeDto>> ActAsync(string userId, string actionKey, string? nextOfficer = null, string? remarks = null)
        {
            var task = await _host.SingleOpenTaskAsync(SubjectId);
            using var scope = _host.Scope();
            return await _host.Get<IWorkflowEngine>(scope).ExecuteActionAsync(new ExecuteActionRequest
            {
                TaskId = task.Id, ActionKey = actionKey, NextOfficerId = nextOfficer, Remarks = remarks
            }, WorkflowTestHost.Actor(userId));
        }

        private async Task<List<string>> NotifiedAsync(string message)
        {
            using (var scope = _host.Scope())
                await _host.Get<WorkflowOutboxProcessor>(scope).ProcessAsync();
            var sent = _host.Notifier.Sent.Where(n => n.EventType == OutboxEvents.Notify && n.Message.Contains(message)).ToList();
            _host.Notifier.Sent.Clear();
            return sent.SelectMany(n => n.Recipients).Select(r => r.UserId).OrderBy(u => u).ToList();
        }

        [Fact]
        public async Task The_officer_picks_the_next_officer_through_a_notify_step_and_that_officer_is_told()
        {
            await StartAsync(Default);

            // The picked officer's step is the one after the Notify step
            using (var scope = _host.Scope())
            {
                var detail = (await _host.Get<IWorkflowQueryService>(scope).GetActionableTaskAsync(SubjectId, Inspector1)).Data!;
                var fwd = detail.Actions.Single(a => a.Key == "fwd");
                Assert.Equal(("required", "District Verification"), (fwd.PickNextOfficer, fwd.NextStepName));
            }
            Assert.Contains("Choose the officer", (await ActAsync(Inspector1, "fwd")).Message);

            var sent = await ActAsync(Inspector1, "fwd", Swo2);
            Assert.True(sent.Success, sent.Message);
            var task = await _host.SingleOpenTaskAsync(SubjectId);
            Assert.Equal(("lvl2", Swo2), (task.NodeId, task.AssignedToId));
            Assert.Equal(new[] { Swo2 }, await NotifiedAsync("was sent to you"));
        }

        [Fact]
        public async Task A_notify_step_tells_the_officer_who_acted_an_earlier_steps_officer_and_a_role_in_the_area()
        {
            await StartAsync(Default);
            Assert.True((await ActAsync(Inspector2, "fwd", Swo)).Success);
            await NotifiedAsync("was sent to you");

            Assert.True((await ActAsync(Swo, "fwd")).Success);
            // The SWO who acted, the inspector who verified at the block, the block's inspectors (not the other block's)
            Assert.Equal(new[] { Inspector1, Inspector2, Swo }.OrderBy(u => u), await NotifiedAsync("went to HQ"));
        }

        [Fact]
        public async Task The_officer_who_acted_is_told_only_when_chosen()
        {
            await StartAsync(Workflow("\"to\": [\"nextOfficer\"]", "\"to\": [\"role\"], \"roles\": [\"SWO\"]"));
            Assert.True((await ActAsync(Inspector1, "fwd", Swo)).Success);
            Assert.True((await ActAsync(Swo, "fwd")).Success);
            Assert.Equal(new[] { Swo2 }, await NotifiedAsync("went to HQ"));
        }

        [Fact]
        public async Task A_return_through_a_notify_step_goes_back_to_the_same_officer_and_tells_them()
        {
            await StartAsync(Default);
            Assert.True((await ActAsync(Inspector2, "fwd", Swo)).Success);
            Assert.True((await ActAsync(Swo, "fwd")).Success);
            await NotifiedAsync("went to HQ");

            Assert.True((await ActAsync(Hq1, "toLvl1", remarks: "Check the address.")).Success);
            var task = await _host.SingleOpenTaskAsync(SubjectId);
            Assert.Equal(("lvl1", Inspector2), (task.NodeId, task.AssignedToId ?? task.ClaimedById));
            Assert.Equal(new[] { Inspector2 }, await NotifiedAsync("is back"));
        }

        [Fact]
        public void The_validator_checks_the_recipients()
        {
            var bad = Workflow("\"to\": [\"stepOfficer\", \"user\", \"boss\"]", "\"to\": [\"role\"]");
            using var scope = _host.Scope();
            var issues = _host.Get<IWorkflowDefinitionService>(scope).Validate(bad).Issues
                .Where(i => i.Severity == ValidationSeverity.Error).Select(i => i.Message).ToList();
            Assert.Contains(issues, m => m.Contains("unknown recipient 'boss'"));
            Assert.Contains(issues, m => m.Contains("select the officer step"));
            Assert.Contains(issues, m => m.Contains("select the user to notify"));
            Assert.Contains(issues, m => m.Contains("'Tell HQ': select the roles"));
            Assert.DoesNotContain(issues, m => m.Contains("does not lead to an officer step"));
        }
    }
}
