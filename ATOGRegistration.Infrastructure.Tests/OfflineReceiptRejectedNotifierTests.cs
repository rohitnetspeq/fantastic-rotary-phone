using ATOGRegistration.Infrastructure.Services.Payment;
using ATOGRegistration.Payment.Models.Dtos;
using ATOGRegistration.Workflow.Models.Dtos.Adapters;
using Xunit;

namespace ATOGRegistration.Infrastructure.Tests
{
    /// <summary>The message the applicant gets when a bank receipt is not accepted.</summary>
    public class OfflineReceiptRejectedNotifierTests
    {
        [Fact]
        public void The_applicant_is_told_why_and_to_upload_a_valid_receipt_for_the_same_challan()
        {
            var notification = OfflineReceiptRejectedNotifier.Build(new OfflineReceiptRejected
            {
                SubjectId = "app-1", SubjectNumber = "APP-1", PayerUserId = "u1", ReceiptNumber = "BR-77", ChallanNumber = "CH261124123456",
                Amount = 1200, Remarks = "The amount on the receipt is wrong."
            }, new WorkflowUser { UserId = "u1", Email = "u1@example.org" });

            Assert.Equal("Bank receipt BR-77 not accepted", notification.Title);
            Assert.Contains("challan CH261124123456", notification.Message);
            Assert.Contains("The amount on the receipt is wrong. Upload a valid bank receipt", notification.Message);
            Assert.Equal(("app-1", true, "u1"), (notification.SubjectId, notification.ToApplicant, Assert.Single(notification.Recipients).UserId));
        }
    }
}
