namespace ATOGRegistration.Workflow.Models.Enums
{
    /// <summary>
    /// Generic lifecycle status of an application inside a workflow. Pushed to the host via
    /// IWorkflowSubjectProvider.OnStatusChangedAsync so the host can keep its own status column in sync.
    /// </summary>
    public enum WfStatus : byte
    {
        Submitted = 1,
        UnderReview = 2,
        ReturnedToApplicant = 3,
        Approved = 4,
        ApprovedPaymentPending = 5,
        PaymentCompleted = 6,
        GenerationPending = 7,
        Completed = 8,
        Rejected = 9,
        Withdrawn = 10,
        Cancelled = 11,

        /// <summary>An officer pulled the application from the pool at a step that requires pulling.</summary>
        InProgress = 12,

        /// <summary>
        /// An officer put the application on hold: like a return to the applicant, who makes the requested changes and
        /// resubmits; it then goes back to the officer who held it.
        /// </summary>
        OnHold = 13,

        /// <summary>
        /// The application waits at an Applicant Action step that is part of the process (e.g. provide the sale deed, pay
        /// registration fees), not a correction: reports do not count it as returned.
        /// </summary>
        PendingWithApplicant = 14
    }
}
