using ATOGRegistration.Workflow.Models.Dtos.Adapters;
using ATOGRegistration.Workflow.Models.Enums;

namespace ATOGRegistration.Workflow.Interfaces.Adapters
{
    /// <summary>
    /// Optional, implemented by the host: names its districts, blocks and GPUs so administrators can pick a user's
    /// zones from lists. Without it the users screen asks for the ids.
    /// </summary>
    public interface IWorkflowZoneCatalog
    {
        /// <summary>Districts (parentId ignored), blocks of a district, or GPUs of a block. Value = id.</summary>
        Task<IReadOnlyList<LookupItem>> GetZonesAsync(WfZoneLevel level, long? parentId, CancellationToken cancellationToken = default);

        Task<string?> GetZoneNameAsync(WfZoneLevel level, long id, CancellationToken cancellationToken = default);
    }
}
