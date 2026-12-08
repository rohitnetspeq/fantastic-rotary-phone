using ATOGRegistration.Workflow.Models.Enums;

namespace ATOGRegistration.Workflow.Models.Entities
{
    /// <summary>
    /// A service (e.g. Disability Certificate, Trade Licence) binds a host form to a workflow code.
    /// Onboarding a new service is a new row here plus a published workflow definition.
    /// </summary>
    public class utblWfService
    {
        public Guid Id { get; set; } = Guid.NewGuid();
        public string Code { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string? Description { get; set; }

        /// <summary>Host form identifier (form builder definition id).</summary>
        public string? FormId { get; set; }

        /// <summary>
        /// Code of the default workflow definition; new instances start on its latest published version. Districts can
        /// follow another workflow (<see cref="DistrictWorkflows"/>).
        /// </summary>
        public string WorkflowCode { get; set; } = string.Empty;

        public WfApplicantType ApplicantType { get; set; } = WfApplicantType.Official;

        /// <summary>
        /// Optional JSON paths telling the engine where District/Block/GPU, and the processing location's office and
        /// location ("office", "location"), live in the form data.
        /// </summary>
        public string? RoutingMapJson { get; set; }

        /// <summary>
        /// When a "Change jurisdiction" action moves an application to a district that follows another workflow:
        /// keep (default; it carries on in its current workflow) or switch (see <see cref="Constants.JurisdictionChangeModes"/>).
        /// Applies to the default workflow; district workflows may set their own.
        /// </summary>
        public string? OnJurisdictionChange { get; set; }

        /// <summary>Feature flag: when false the host keeps using its legacy action handling for this service.</summary>
        public bool UseWorkflowEngine { get; set; }

        public bool IsActive { get; set; } = true;

        public string CreatedById { get; set; } = string.Empty;
        public DateTime CreatedOn { get; set; } = DateTime.UtcNow;
        public string? LastModifiedById { get; set; }
        public DateTime? LastModifiedOn { get; set; }

        public virtual ICollection<utblWfInstance> Instances { get; set; } = new List<utblWfInstance>();
        public virtual ICollection<utblWfServiceDistrictWorkflow> DistrictWorkflows { get; set; } = new List<utblWfServiceDistrictWorkflow>();
    }
}
