namespace ATOGRegistration.Workflow.Models.Enums
{
    public enum WfOutboxStatus : byte
    {
        Pending = 0,
        Processing = 1,
        Done = 2,
        Failed = 3,
        DeadLetter = 4
    }
}
