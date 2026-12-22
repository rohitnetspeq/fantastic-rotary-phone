namespace ATOGRegistration.Workflow.Interfaces.Adapters
{
    /// <summary>
    /// Optional, implemented by the host: its master lists (districts, blocks, GPUs and any list kept on its Masters
    /// screen, e.g. Forest Division › Range › Beat), the same lists its forms take their choices from. Jurisdiction
    /// levels are masters; the workflow keeps a read-only copy of their items (synced), never lists of its own.
    /// The processing-location offices and locations are built-in masters ("processing-office", "processing-location").
    /// </summary>
    public interface IWorkflowMasterCatalog
    {
        Task<IReadOnlyList<MasterListInfo>> GetListsAsync(CancellationToken cancellationToken = default);

        /// <summary>Every item of the list, active or not, with its parent item (an item of the parent list).</summary>
        Task<IReadOnlyList<MasterItemInfo>> GetItemsAsync(string listCode, CancellationToken cancellationToken = default);
    }

    public sealed class MasterListInfo
    {
        /// <summary>Unique key, e.g. "district", "forest-range".</summary>
        public string Code { get; init; } = string.Empty;
        public string Name { get; init; } = string.Empty;

        /// <summary>The list above it (its items are the parents), e.g. "district" for "block"; null for a top list.</summary>
        public string? ParentCode { get; init; }
    }

    public sealed class MasterItemInfo
    {
        /// <summary>The item's id in the host, as the form's answer holds it (e.g. "10").</summary>
        public string Id { get; init; } = string.Empty;
        public string Name { get; init; } = string.Empty;
        public string? Code { get; init; }
        public string? ParentId { get; init; }
        public bool IsActive { get; init; } = true;
        public int SortOrder { get; init; }

        /// <summary>The item's extra fields as a JSON object (e.g. {"level": 8} for a designation), if any.</summary>
        public string? AttributesJson { get; init; }
    }
}
