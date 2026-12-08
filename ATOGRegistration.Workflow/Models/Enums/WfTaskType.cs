namespace ATOGRegistration.Workflow.Models.Enums
{
    public enum WfTaskType : byte
    {
        Official = 1,
        Applicant = 2,
        /// <summary>Waiting for an event the web application reports (payment, report…); the applicant's when they act.</summary>
        External = 3,
        Generate = 4,
        Consult = 5
    }
}
