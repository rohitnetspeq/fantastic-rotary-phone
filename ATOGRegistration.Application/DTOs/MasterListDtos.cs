using System.ComponentModel.DataAnnotations;

namespace ATOGRegistration.Application.DTOs
{
    /// <summary>A master list (Admin → Masters → Master lists).</summary>
    public class MasterListDto
    {
        public int ListID { get; set; }
        public string Code { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public int? ParentListID { get; set; }

        /// <summary>The fixed master it sits under instead of a list (district, block, gpu, …).</summary>
        public string? ParentMaster { get; set; }

        /// <summary>The name of what it sits under: the parent list or the fixed master.</summary>
        public string? ParentListName { get; set; }
        public int SortOrder { get; set; }
        public bool IsActive { get; set; }
        public int ItemCount { get; set; }

        /// <summary>
        /// A built-in master (district, disability-type, …) kept as a list: its items are its own table's rows, without
        /// codes; they are deactivated, not deleted. Its code and place are fixed.
        /// </summary>
        public string? BuiltIn { get; set; }

        /// <summary>Its managers keep only the items in their jurisdiction.</summary>
        public bool ManagersByJurisdiction { get; set; }

        /// <summary>Roles and users who keep its items besides administrators.</summary>
        public int ManagerCount { get; set; }

        /// <summary>What its items sit under, top first (e.g. District, Office for Location codes): the "Under" filters.</summary>
        public List<MasterLevelDto> Levels { get; set; } = new();
    }

    /// <summary>A level above a list's items: a fixed master (District, Block, …) or another list.</summary>
    public class MasterLevelDto
    {
        public string Code { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public bool IsFixed { get; set; }
    }

    /// <summary>The items of a level above a list (index into <see cref="MasterListDto.Levels"/>), for the Under pickers.</summary>
    public class MasterLevelItemQuery
    {
        public int ListID { get; set; }
        public int Level { get; set; }

        /// <summary>An item of the level above it: only the items under it.</summary>
        public long? ParentItemID { get; set; }
        public string? Search { get; set; }
        public int Take { get; set; } = 30;
    }

    /// <summary>Who keeps a list's items besides administrators.</summary>
    public class MasterListManagersDto
    {
        public int ListID { get; set; }
        public bool ByJurisdiction { get; set; }

        /// <summary>Whether a manager's jurisdiction can limit this list (it or a level above it is a jurisdiction level).</summary>
        public bool CanUseJurisdiction { get; set; }
        public List<string> Roles { get; set; } = new();
        public List<MasterListManagerUserDto> Users { get; set; } = new();
    }

    public class MasterListManagerUserDto
    {
        public string UserId { get; set; } = string.Empty;
        public string DisplayName { get; set; } = string.Empty;
        public string? Email { get; set; }
    }

    public class SaveMasterListManagersDto
    {
        public int ListID { get; set; }
        public bool ByJurisdiction { get; set; }
        public List<string> Roles { get; set; } = new();
        public List<string> UserIds { get; set; } = new();
    }

    /// <summary>The signed-in user, for the lists they keep (Masters → My lists).</summary>
    public class MasterListUser
    {
        public string UserId { get; set; } = string.Empty;
        public IReadOnlyCollection<string> Roles { get; set; } = Array.Empty<string>();
    }

    /// <summary>A fixed master a list may sit under (District, Block, GPU, …).</summary>
    public class MasterParentDto
    {
        public string Code { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string? ParentCode { get; set; }
    }

    public class SaveMasterListDto
    {
        public int? ListID { get; set; }

        [Required, StringLength(50)]
        [RegularExpression("^[a-z][a-z0-9_-]{1,49}$", ErrorMessage = "The code is 2-50 lowercase letters, digits, '-' or '_', starting with a letter.")]
        public string Code { get; set; } = string.Empty;

        [Required, StringLength(100)]
        public string Name { get; set; } = string.Empty;

        public int? ParentListID { get; set; }

        /// <summary>A fixed master (district, block, gpu, …) to sit under instead of a list.</summary>
        [StringLength(50)]
        public string? ParentMaster { get; set; }
        public int SortOrder { get; set; }
        public bool IsActive { get; set; } = true;
    }

    public class MasterListItemDto
    {
        public long ItemID { get; set; }
        public int ListID { get; set; }
        public long? ParentItemID { get; set; }
        public string? ParentName { get; set; }
        public string? Code { get; set; }
        public string Name { get; set; } = string.Empty;
        public int SortOrder { get; set; }
        public bool IsActive { get; set; }

        /// <summary>Extra fields as a JSON object (see utblMstListItem.AttributesJson).</summary>
        public string? AttributesJson { get; set; }
        public DateTime? LastUpdatedOn { get; set; }
        public string? LastUpdatedBy { get; set; }
    }

    public class MasterListItemQuery
    {
        public int ListID { get; set; }
        public long? ParentItemID { get; set; }
        public string? Search { get; set; }
        public bool IncludeInactive { get; set; } = true;

        /// <summary>"active", "inactive" or "all"; empty: <see cref="IncludeInactive"/> decides.</summary>
        public string? Status { get; set; }

        /// <summary>"order" (default), "name", "code" or "updated".</summary>
        public string? Sort { get; set; }
        public bool Descending { get; set; }

        /// <summary>
        /// Only the items under this item of a level above (<see cref="UnderLevel"/>, index into the list's Levels):
        /// e.g. the GPUs of a district, not only of a block.
        /// </summary>
        public int? UnderLevel { get; set; }
        public long? UnderItemID { get; set; }
        public int Page { get; set; } = 1;
        public int PageSize { get; set; } = 50;
    }

    public class MasterListItemPage
    {
        public List<MasterListItemDto> Items { get; set; } = new();
        public int Total { get; set; }
    }

    public class SaveMasterListItemDto
    {
        public long? ItemID { get; set; }
        public int ListID { get; set; }
        public long? ParentItemID { get; set; }

        [StringLength(50)]
        public string? Code { get; set; }

        [Required, StringLength(200)]
        public string Name { get; set; } = string.Empty;

        public int SortOrder { get; set; }
        public bool IsActive { get; set; } = true;

        /// <summary>Extra fields as a JSON object, e.g. {"asksHotel": true}; empty: none.</summary>
        [StringLength(8000)]
        public string? AttributesJson { get; set; }
    }

    /// <summary>Rows pasted from a spreadsheet: Name, Code (optional), Parent (its code or name) per line.</summary>
    public class ImportMasterListItemsDto
    {
        public int ListID { get; set; }
        public string Text { get; set; } = string.Empty;

        /// <summary>Only check the rows: what would be added, updated or skipped; nothing is saved.</summary>
        public bool DryRun { get; set; }
    }

    public class MasterListImportResult
    {
        public int Added { get; set; }
        public int Updated { get; set; }
        public List<string> Errors { get; set; } = new();
    }

    /// <summary>A page of a long list's choices (a searchable dropdown loads them as the user types or scrolls).</summary>
    public class MasterChoicePage
    {
        public List<MasterChoiceDto> Items { get; set; } = new();
        public int Total { get; set; }
    }

    /// <summary>A choice of a form question: { id, name } like the other masters' JSON.</summary>
    public class MasterChoiceDto
    {
        public long Id { get; set; }
        public string Name { get; set; } = string.Empty;
    }
}
