namespace ATOGRegistration.Domain.Enums
{
    public enum ApplicationStatus
    {
        Draft = 0,
        Submitted = 1,
        Returned = 2,
        Approved = 4,
        Rejected = 5,
        Withdrawn = 6,

        /// <summary>
        /// The applicant finished the form and is paying the fee collected at submission (Admin → Payments → Fee stages);
        /// it is not submitted yet and no workflow runs. Like a draft, only its creator sees it. Not 3 (once "Under review"
        /// in older data).
        /// </summary>
        PaymentPending = 10
    }

    public static class ApplicationStatuses
    {
        /// <summary>Not submitted yet: a draft, or a finished form whose fee is being paid.</summary>
        public static bool IsUnsubmitted(ApplicationStatus status) =>
            status is ApplicationStatus.Draft or ApplicationStatus.PaymentPending;
    }
}
