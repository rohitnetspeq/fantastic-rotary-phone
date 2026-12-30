using ATOGRegistration.Infrastructure.Services.Licensing;
using ATOGRegistration.Licensing.Models.Enums;
using ATOGRegistration.Workflow.Models.Constants;
using ATOGRegistration.Workflow.Models.Dtos.Adapters;
using ATOGRegistration.Workflow.Models.Enums;
using ATOGRegistration.Workflow.Services;
using Xunit;

namespace ATOGRegistration.Infrastructure.Tests
{
    /// <summary>When the workflow's status changes record a service's licence.</summary>
    public class LicenceWorkflowHandlerTests
    {
        private static WorkflowStatusChange RoundTrip(WorkflowStatusChange change) =>
            LicenceWorkflowHandler.Parse(WorkflowJson.Serialize(change))!;

        [Fact]
        public void The_workflows_payload_is_read_with_its_text_enums()
        {
            var change = RoundTrip(new WorkflowStatusChange { SubjectId = "app-1", Status = WfStatus.GenerationPending, IsApproved = true, ActionKey = "approve" });
            Assert.Equal(("app-1", WfStatus.GenerationPending, true), (change.SubjectId, change.Status, change.IsApproved));
        }

        [Theory]
        [InlineData(LicenceIssueOn.FinalApproval, true, "approve", true)]
        [InlineData(LicenceIssueOn.FinalApproval, false, "fwd", false)]
        [InlineData(LicenceIssueOn.Generated, true, "approve", false)]
        [InlineData(LicenceIssueOn.Generated, true, OutputKeys.Generated, true)]
        public void Licences_are_recorded_at_final_approval_or_when_generated(LicenceIssueOn issueOn, bool approved, string actionKey, bool issue) =>
            Assert.Equal(issue, LicenceWorkflowHandler.IsIssueMoment(issueOn,
                RoundTrip(new WorkflowStatusChange { SubjectId = "app-1", Status = WfStatus.Approved, IsApproved = approved, ActionKey = actionKey })));

        [Theory]
        [InlineData(WfStatus.Completed, true)]
        [InlineData(WfStatus.Approved, true)]
        [InlineData(WfStatus.ApprovedPaymentPending, false)]
        [InlineData(WfStatus.GenerationPending, false)]
        [InlineData(WfStatus.Rejected, false)]
        public void Licences_recorded_when_the_workflow_finishes_wait_for_its_approved_or_completed_end(WfStatus status, bool issue) =>
            Assert.Equal(issue, LicenceWorkflowHandler.IsIssueMoment(LicenceIssueOn.Completed,
                RoundTrip(new WorkflowStatusChange { SubjectId = "app-1", Status = status, IsApproved = true, ActionKey = "x" })));

        [Fact]
        public void A_status_change_is_every_moment_it_matches_but_never_a_button_or_with_the_licence()
        {
            var moments = LicenceWorkflowHandler.Moments(RoundTrip(new WorkflowStatusChange
            {
                SubjectId = "app-1", Status = WfStatus.Completed, IsApproved = true, ActionKey = OutputKeys.Generated
            }));
            Assert.Equal(new[] { LicenceIssueOn.FinalApproval, LicenceIssueOn.Generated, LicenceIssueOn.Completed }, moments);
            Assert.DoesNotContain(LicenceIssueOn.Action, moments);       // workflow.actionTaken
            Assert.DoesNotContain(LicenceIssueOn.WithLicence, moments);  // once the licence is recorded
        }

        [Fact]
        public void Licences_recorded_when_a_fee_is_paid_are_not_recorded_by_the_workflow() =>
            Assert.False(LicenceWorkflowHandler.IsIssueMoment(LicenceIssueOn.FeePaid,
                RoundTrip(new WorkflowStatusChange { SubjectId = "app-1", Status = WfStatus.Completed, IsApproved = true, ActionKey = OutputKeys.Generated })));
    }
}
