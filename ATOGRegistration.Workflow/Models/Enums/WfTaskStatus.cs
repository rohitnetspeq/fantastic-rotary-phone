namespace ATOGRegistration.Workflow.Models.Enums
{
    public enum WfTaskStatus : byte
    {
        Pending = 0,
        Claimed = 1,
        /// <summary>Parent task waiting for a consult (mark-to) reply.</summary>
        Waiting = 2,
        Completed = 3,
        Cancelled = 4
    }
}
