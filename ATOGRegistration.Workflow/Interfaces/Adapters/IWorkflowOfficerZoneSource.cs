using ATOGRegistration.Workflow.Models.Enums;

namespace ATOGRegistration.Workflow.Interfaces.Adapters
{
    /// <summary>
    /// Optional, implemented by the host: the district / block / GPU each officer is mapped to in the host's own records,
    /// copied once into the workflow's officer jurisdictions (and again on "Copy from the host"; existing ones are kept).
    /// </summary>
    public interface IWorkflowOfficerZoneSource
    {
        Task<IReadOnlyList<OfficerZone>> GetOfficerZonesAsync(CancellationToken cancellationToken = default);
    }

    /// <summary>An officer's zone in the host: the most specific id set for the level (GPU, else block, else district).</summary>
    public sealed class OfficerZone
    {
        public string UserId { get; init; } = string.Empty;
        public WfZoneLevel Level { get; init; }
        public long? DistrictID { get; init; }
        public long? BlockID { get; init; }
        public long? GPUID { get; init; }
    }
}
