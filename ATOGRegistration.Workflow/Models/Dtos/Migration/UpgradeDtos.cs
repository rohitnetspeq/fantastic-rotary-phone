using ATOGRegistration.Workflow.Models.Enums;

namespace ATOGRegistration.Workflow.Models.Dtos.Migration
{
    /// <summary>Applications still on older versions of a workflow, and the latest published version they can move to.</summary>
    public class VersionUpgradeOverviewDto
    {
        public string Code { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public Guid TargetDefinitionId { get; set; }
        public int TargetVersion { get; set; }
        public int Total { get; set; }
        public List<VersionUpgradeGroupDto> Groups { get; set; } = new();

        /// <summary>Steps of the target version applications can be put at.</summary>
        public List<MigrationTargetOption> Targets { get; set; } = new();
    }

    /// <summary>Applications on one older version at one step (finished or in progress).</summary>
    public class VersionUpgradeGroupDto
    {
        public Guid FromDefinitionId { get; set; }
        public int FromVersion { get; set; }
        public string NodeId { get; set; } = string.Empty;
        public string NodeName { get; set; } = string.Empty;
        public string NodeType { get; set; } = string.Empty;
        public bool IsFinished { get; set; }
        public WfStatus Status { get; set; }
        public int Count { get; set; }

        /// <summary>The same step in the target version when it still fits; null when one must be chosen.</summary>
        public string? SuggestedNodeId { get; set; }
    }

    public class VersionUpgradeMapping
    {
        public Guid FromDefinitionId { get; set; }
        public string NodeId { get; set; } = string.Empty;
        public bool IsFinished { get; set; }
        public string TargetNodeId { get; set; } = string.Empty;
    }

    public class VersionUpgradeRequest
    {
        public string Code { get; set; } = string.Empty;
        public List<VersionUpgradeMapping> Mappings { get; set; } = new();

        /// <summary>Applications to move in this call; 0 only checks the mappings.</summary>
        public int BatchSize { get; set; } = 50;
    }

    public class VersionUpgradeResult
    {
        public int Upgraded { get; set; }
        public int Failed { get; set; }

        /// <summary>Applications still on older versions after this call.</summary>
        public int Remaining { get; set; }
        public List<string> Issues { get; set; } = new();
    }

    /// <summary>Moves one application to another version of its workflow, at the given step.</summary>
    public class UpgradeInstanceRequest
    {
        public Guid InstanceId { get; set; }
        public Guid TargetDefinitionId { get; set; }
        public string TargetNodeId { get; set; } = string.Empty;
    }
}
