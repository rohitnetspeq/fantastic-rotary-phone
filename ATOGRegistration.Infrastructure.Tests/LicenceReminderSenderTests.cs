using ATOGRegistration.Infrastructure.Services.Licensing;
using ATOGRegistration.Licensing.Models.Dtos;
using ATOGRegistration.Workflow.Models.Dtos.Adapters;
using Xunit;

namespace ATOGRegistration.Infrastructure.Tests
{
    /// <summary>The renewal reminder the holder receives through the workflow notifications.</summary>
    public class LicenceReminderSenderTests
    {
        private static LicenceReminder Reminder(int daysBefore, DateTime validTo, DateTime? opensOn, DateTime? graceEndsOn) => new()
        {
            DaysBefore = daysBefore,
            Licence = new LicenceDto
            {
                Name = "Trade licence", LicenceNumber = "TL/2026-27/0001", SubjectId = "app-1", SubjectNumber = "APP-1",
                HolderUserId = "citizen1", ValidTo = validTo,
                Renewal = new RenewalStatusDto { OpensOn = opensOn, GraceEndsOn = graceEndsOn }
            }
        };

        [Fact]
        public void The_holder_is_told_when_it_expires_how_to_renew_and_until_when_it_can_be_renewed_late()
        {
            var holder = new WorkflowUser { UserId = "citizen1", DisplayName = "Citizen", Email = "c@example.org" };
            var validTo = DateTime.Today.AddDays(7);
            var notification = LicenceReminderSender.Build(Reminder(7, validTo, DateTime.Today.AddDays(-20), validTo.AddDays(30)), holder);

            Assert.Equal("Trade licence TL/2026-27/0001 expires in 7 days", notification.Title);
            Assert.Contains("press Renew", notification.Message);
            Assert.Contains($"until {validTo.AddDays(30):dd MMM yyyy}", notification.Message);
            Assert.True(notification.ToApplicant);
            Assert.Equal(("app-1", "citizen1"), (notification.SubjectId, Assert.Single(notification.Recipients).UserId));
        }

        [Fact]
        public void A_reminder_before_renewal_opens_says_when_it_opens()
        {
            var opens = DateTime.Today.AddDays(5);
            var notification = LicenceReminderSender.Build(Reminder(30, DateTime.Today.AddDays(30), opens, null), new WorkflowUser { UserId = "u" });
            Assert.Contains($"Renewal opens on {opens:dd MMM yyyy}", notification.Message);
            Assert.DoesNotContain("late fee", notification.Message);
        }
    }
}
