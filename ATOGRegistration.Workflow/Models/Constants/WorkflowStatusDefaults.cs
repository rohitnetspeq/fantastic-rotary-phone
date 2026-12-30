using ATOGRegistration.Workflow.Models.Enums;

namespace ATOGRegistration.Workflow.Models.Constants
{
    /// <summary>Default name and badge colour of each workflow status (the built-in rows of utblWfStatuses).</summary>
    public static class WorkflowStatusDefaults
    {
        /// <summary>Custom statuses start here; lower ids are the built-in rows (id = WfStatus value).</summary>
        public const int FirstCustomId = 100;

        public static readonly string[] Colors = { "secondary", "primary", "info", "success", "warning", "danger", "dark", "purple" };

        public static string Name(WfStatus status) => status switch
        {
            WfStatus.Submitted => "Submitted",
            WfStatus.UnderReview => "Under review",
            WfStatus.ReturnedToApplicant => "Returned for correction",
            WfStatus.Approved => "Approved",
            WfStatus.ApprovedPaymentPending => "Approved – payment pending",
            WfStatus.PaymentCompleted => "Payment completed",
            WfStatus.GenerationPending => "Approved – certificate pending",
            WfStatus.Completed => "Completed",
            WfStatus.Rejected => "Rejected",
            WfStatus.Withdrawn => "Withdrawn",
            WfStatus.Cancelled => "Cancelled",
            WfStatus.InProgress => "In progress",
            WfStatus.OnHold => "On hold",
            WfStatus.PendingWithApplicant => "Pending with applicant",
            _ => status.ToString()
        };

        public static string Color(WfStatus status) => status switch
        {
            WfStatus.Submitted or WfStatus.ApprovedPaymentPending or WfStatus.PendingWithApplicant => "warning",
            WfStatus.UnderReview or WfStatus.GenerationPending => "info",
            WfStatus.InProgress or WfStatus.PaymentCompleted => "primary",
            WfStatus.Approved or WfStatus.Completed => "success",
            WfStatus.ReturnedToApplicant or WfStatus.Rejected => "danger",
            WfStatus.Withdrawn or WfStatus.Cancelled => "dark",
            WfStatus.OnHold => "purple",
            _ => "secondary"
        };
    }
}
