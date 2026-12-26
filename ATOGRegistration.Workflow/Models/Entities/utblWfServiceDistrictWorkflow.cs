namespace ATOGRegistration.Workflow.Models.Entities
{
    /// <summary>
    /// A district whose applications of a service follow a different workflow than the service's default
    /// (utblWfService.WorkflowCode). Districts without a row use the default.
    /// </summary>
    public class utblWfServiceDistrictWorkflow
    {
        public int Id { get; set; }
        public Guid ServiceId { get; set; }
        public long DistrictID { get; set; }

        /// <summary>Code of the workflow definition; new instances start on its latest published version.</summary>
        public string WorkflowCode { get; set; } = string.Empty;

        /// <summary>
        /// For applications on this workflow moved to another district by "Change jurisdiction": keep | switch; null =
        /// the service's setting.
        /// </summary>
        public string? OnJurisdictionChange { get; set; }

        public string CreatedById { get; set; } = string.Empty;
        public DateTime CreatedOn { get; set; } = DateTime.UtcNow;

        public virtual utblWfService Service { get; set; } = null!;
    }
}
