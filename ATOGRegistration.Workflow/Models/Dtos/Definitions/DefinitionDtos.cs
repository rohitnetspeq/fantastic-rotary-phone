using ATOGRegistration.Workflow.Models.Enums;

namespace ATOGRegistration.Workflow.Models.Dtos.Definitions
{
    public class DefinitionSummaryDto
    {
        public Guid Id { get; set; }
        public string Code { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string? Description { get; set; }
        public int Version { get; set; }
        public WfDefinitionStatus Status { get; set; }
        public bool IsLatestPublished { get; set; }
        public DateTime CreatedOn { get; set; }
        public DateTime? LastModifiedOn { get; set; }
        public DateTime? PublishedOn { get; set; }

        /// <summary>At least one application has run on this version (in the workflow list: on any version of the code). Used versions cannot be deleted.</summary>
        public bool IsInUse { get; set; }

        /// <summary>In the workflow list: applications still on older versions than the latest published one.</summary>
        public int OutdatedInstances { get; set; }
    }

    public class DefinitionDetailDto : DefinitionSummaryDto
    {
        public string DefinitionJson { get; set; } = string.Empty;
        public string? LayoutJson { get; set; }
        public string RowVersion { get; set; } = string.Empty;
    }

    public class CreateDefinitionRequest
    {
        public string Code { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string? Description { get; set; }
        public string? DefinitionJson { get; set; }
        public string? LayoutJson { get; set; }
    }

    public class SaveDefinitionRequest
    {
        public string Name { get; set; } = string.Empty;
        public string? Description { get; set; }
        public string DefinitionJson { get; set; } = string.Empty;
        public string? LayoutJson { get; set; }

        /// <summary>Base64 row version from the last load; protects against overwriting someone else's edit.</summary>
        public string? RowVersion { get; set; }
    }

    public class ValidateDefinitionRequest
    {
        public string DefinitionJson { get; set; } = string.Empty;
    }

    public enum ValidationSeverity
    {
        Error = 0,
        Warning = 1
    }

    public class ValidationIssue
    {
        public ValidationSeverity Severity { get; set; }
        public string? NodeId { get; set; }
        public string Message { get; set; } = string.Empty;

        public static ValidationIssue Error(string message, string? nodeId = null) =>
            new() { Severity = ValidationSeverity.Error, Message = message, NodeId = nodeId };

        public static ValidationIssue Warning(string message, string? nodeId = null) =>
            new() { Severity = ValidationSeverity.Warning, Message = message, NodeId = nodeId };
    }

    public class ValidationResultDto
    {
        public bool IsValid => Issues.All(i => i.Severity != ValidationSeverity.Error);
        public List<ValidationIssue> Issues { get; set; } = new();
    }

    /// <summary>Palette entry for the canvas, produced by each node handler.</summary>
    public class NodeDescriptor
    {
        public string Type { get; set; } = string.Empty;
        public string Label { get; set; } = string.Empty;
        public string Category { get; set; } = string.Empty;
        public string Icon { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public bool IsTrigger { get; set; }
        public bool IsTerminal { get; set; }

        /// <summary>Outputs that always exist regardless of configuration (e.g. "paid", "expired").</summary>
        public List<string> StaticOutputs { get; set; } = new();
    }

    public class ServiceDto
    {
        public Guid Id { get; set; }
        public string Code { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string? Description { get; set; }
        public string? FormId { get; set; }
        public string WorkflowCode { get; set; } = string.Empty;
        public WfApplicantType ApplicantType { get; set; }
        public string? RoutingMapJson { get; set; }
        public bool UseWorkflowEngine { get; set; }
        public bool IsActive { get; set; }

        /// <summary>keep | switch: see utblWfService.OnJurisdictionChange (null = keep).</summary>
        public string? OnJurisdictionChange { get; set; }

        /// <summary>Districts that follow another workflow than <see cref="WorkflowCode"/>.</summary>
        public List<ServiceDistrictWorkflowDto> DistrictWorkflows { get; set; } = new();
    }

    public class ServiceDistrictWorkflowDto
    {
        public long DistrictID { get; set; }
        public string WorkflowCode { get; set; } = string.Empty;

        /// <summary>keep | switch for applications on this workflow moved to another district; null = the service's.</summary>
        public string? OnJurisdictionChange { get; set; }
    }

    public class SaveServiceRequest
    {
        public string Code { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string? Description { get; set; }
        public string? FormId { get; set; }
        public string WorkflowCode { get; set; } = string.Empty;
        public WfApplicantType ApplicantType { get; set; } = WfApplicantType.Official;
        public string? RoutingMapJson { get; set; }
        public bool UseWorkflowEngine { get; set; }
        public bool IsActive { get; set; } = true;

        /// <summary>keep | switch (null = keep): see utblWfService.OnJurisdictionChange.</summary>
        public string? OnJurisdictionChange { get; set; }

        /// <summary>Replaces the district overrides; null leaves them as they are.</summary>
        public List<ServiceDistrictWorkflowDto>? DistrictWorkflows { get; set; }
    }
}
