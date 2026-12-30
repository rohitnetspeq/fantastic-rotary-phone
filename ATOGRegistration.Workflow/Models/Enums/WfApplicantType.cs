namespace ATOGRegistration.Workflow.Models.Enums
{
    /// <summary>
    /// Who submits applications of an application type (utblWfServices): an official on behalf of someone, the citizen,
    /// or both. Each application (utblWfInstances) records who actually applied: Official or Citizen, never Both.
    /// </summary>
    public enum WfApplicantType : byte
    {
        Official = 1,
        Citizen = 2,

        /// <summary>Officials and citizens both apply; the host reports who applied (WorkflowSubject.ApplicantType).</summary>
        Both = 3
    }
}
