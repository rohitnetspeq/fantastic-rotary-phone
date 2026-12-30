using ATOGRegistration.Application.DTOs;
using ATOGRegistration.Shared.Models;

namespace ATOGRegistration.Application.Interfaces.Master
{
    /// <summary>
    /// Master lists (Admin → Masters → Master lists): lists, optionally under a parent list or a fixed master (District,
    /// Block, GPU, …), and their items. A list item's ParentItemID is the id of the item above, of either kind. Their items
    /// are the choices of form questions and may be the workflow's jurisdiction levels (read through its adapter).
    /// </summary>
    public interface IMasterListService
    {
        Task<IReadOnlyList<MasterListDto>> GetListsAsync(CancellationToken cancellationToken = default);
        Task<Result<MasterListDto>> SaveListAsync(SaveMasterListDto request, string userId, CancellationToken cancellationToken = default);

        /// <summary>Only a list without items and without lists under it.</summary>
        Task<Result> DeleteListAsync(int listId, CancellationToken cancellationToken = default);

        /// <summary>
        /// A page of a list's items. With <paramref name="manager"/> (Masters → My lists): only a list they keep, and
        /// only the items in their jurisdiction when the list says so; administrators pass null.
        /// </summary>
        Task<MasterListItemPage> GetItemsAsync(MasterListItemQuery query, CancellationToken cancellationToken = default, MasterListUser? manager = null);

        /// <summary>The items as CSV (Name, Code, Under, Active, Last updated), with the query's filters and sort.</summary>
        Task<string> ExportItemsAsync(MasterListItemQuery query, CancellationToken cancellationToken = default, MasterListUser? manager = null);

        /// <summary>
        /// Adds or edits an item. A <paramref name="manager"/> keeps the item's order and extra fields (administrators
        /// set them) and only items in their jurisdiction when the list says so.
        /// </summary>
        Task<Result<MasterListItemDto>> SaveItemAsync(SaveMasterListItemDto request, string userId, CancellationToken cancellationToken = default, MasterListUser? manager = null);

        /// <summary>Only an item with nothing under it; deactivate it otherwise (answers keep pointing at it).</summary>
        Task<Result> DeleteItemAsync(long itemId, CancellationToken cancellationToken = default, int? listId = null);
        Task<Result<MasterListImportResult>> ImportItemsAsync(ImportMasterListItemsDto request, string userId, CancellationToken cancellationToken = default, MasterListUser? manager = null);

        /// <summary>The items of a level above a list (the Under pickers), searched, under an item of the level above.</summary>
        Task<IReadOnlyList<MasterListItemDto>> GetLevelItemsAsync(MasterLevelItemQuery query, CancellationToken cancellationToken = default, MasterListUser? manager = null);

        /// <summary>The active lists the user keeps (a manager by role or by name), with their item counts in scope.</summary>
        Task<IReadOnlyList<MasterListDto>> GetManagedListsAsync(MasterListUser user, CancellationToken cancellationToken = default);

        Task<MasterListManagersDto?> GetManagersAsync(int listId, CancellationToken cancellationToken = default);

        /// <summary>Replaces a list's managers (roles and users) and whether their jurisdiction limits them.</summary>
        Task<Result<MasterListManagersDto>> SaveManagersAsync(SaveMasterListManagersDto request, string userId, CancellationToken cancellationToken = default);

        /// <summary>
        /// A page of a question's choices for a long list (searchable dropdown): like
        /// <see cref="GetChoicesAsync(string, IReadOnlyCollection{long}, IReadOnlyDictionary{string, IReadOnlyCollection{string}}, CancellationToken)"/>,
        /// with the name or code containing <paramref name="search"/>.
        /// </summary>
        /// <summary>The names of a list's items (also inactive ones), for answers already given (a searchable dropdown shows them).</summary>
        Task<IReadOnlyList<MasterChoiceDto>> GetChoiceNamesAsync(string listCode, IReadOnlyCollection<long> itemIds, CancellationToken cancellationToken = default);

        Task<MasterChoicePage> GetChoicePageAsync(string listCode, IReadOnlyCollection<long> parentItemIds,
            IReadOnlyDictionary<string, IReadOnlyCollection<string>> attributeFilters, string? search, int skip, int take,
            CancellationToken cancellationToken = default);

        /// <summary>Active items of a list (under a parent item when given): a form question's choices.</summary>
        Task<IReadOnlyList<MasterChoiceDto>> GetChoicesAsync(string listCode, long? parentItemId, CancellationToken cancellationToken = default);

        /// <summary>
        /// A question's choices depending on several answers: items under any of <paramref name="parentItemIds"/> (e.g.
        /// every item ticked in a multi-select; empty: no parent filter), whose extra fields match every filter
        /// (field → the answers it may have; an item field holding a list matches when any value is in it).
        /// </summary>
        Task<IReadOnlyList<MasterChoiceDto>> GetChoicesAsync(string listCode, IReadOnlyCollection<long> parentItemIds,
            IReadOnlyDictionary<string, IReadOnlyCollection<string>> attributeFilters, CancellationToken cancellationToken = default);

        /// <summary>The fixed masters a list may sit under.</summary>
        IReadOnlyList<MasterParentDto> GetFixedMasters();

        /// <summary>A fixed master's active items (with the name of the item above, e.g. a block's district).</summary>
        Task<IReadOnlyList<MasterListItemDto>> GetFixedMasterItemsAsync(string code, CancellationToken cancellationToken = default);
    }
}
