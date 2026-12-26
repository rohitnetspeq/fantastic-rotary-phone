namespace ATOGRegistration.Domain.Entities
{
    /// <summary>
    /// A master list kept on Admin → Masters → Master lists (e.g. Forest Division, Range, Beat): its items are the
    /// choices of form questions (/Admin/Masters/GetListItemsJson) and may be jurisdiction levels of the workflow. A list
    /// may sit under another list (Range under Division) or under a fixed master (District, Block, GPU, …): each item
    /// then sits under an item of it.
    /// </summary>
    public class utblMstList
    {
        public int ListID { get; set; }

        /// <summary>Unique key, lowercase (e.g. "forest-range"); forms and the workflow use it.</summary>
        public string Code { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public int? ParentListID { get; set; }

        /// <summary>
        /// The fixed master it sits under instead of a list (district, block, gpu, disability-type, pension-scheme,
        /// service-receiving, caregiver-type); its items then sit under that master's items (ParentMasterItemID).
        /// </summary>
        public string? ParentMaster { get; set; }

        /// <summary>
        /// A built-in master shown and kept as a list (district, block, gpu, disability-type, pension-scheme,
        /// service-receiving, caregiver-type): its items are the rows of that master's own table, so their ids (kept in
        /// applications, answers and dashboards) never change. Its code and place are fixed; its items are deactivated,
        /// not deleted. Null for an ordinary list.
        /// </summary>
        public string? BuiltIn { get; set; }
        public int SortOrder { get; set; }
        public bool IsActive { get; set; } = true;

        /// <summary>
        /// Its managers (utblMstListManagers) keep only the items in their jurisdiction: items mapped to them, or under
        /// a place they are mapped to (Workflows → Jurisdictions → Officers). Off: they keep every item.
        /// </summary>
        public bool ManagersByJurisdiction { get; set; }
        public string LastUpdatedBy { get; set; } = string.Empty;
        public DateTime TransDate { get; set; } = DateTime.Now;

        public virtual utblMstList? ParentList { get; set; }
    }

    /// <summary>
    /// Who besides administrators keeps a list's items (Masters → My lists): a role, or one user. They add, edit,
    /// deactivate and import items; they do not delete items or change the list.
    /// </summary>
    public class utblMstListManager
    {
        public long Id { get; set; }
        public int ListID { get; set; }

        /// <summary>A role name (e.g. "ATOGRegistration Trade Section"); null when <see cref="UserId"/> is set.</summary>
        public string? RoleName { get; set; }

        /// <summary>A user's id (the sign-on subject); null when <see cref="RoleName"/> is set.</summary>
        public string? UserId { get; set; }
        public string CreatedBy { get; set; } = string.Empty;
        public DateTime CreatedOn { get; set; } = DateTime.Now;

        public virtual utblMstList List { get; set; } = null!;
    }

    /// <summary>An item of a master list, e.g. the Range "Gangtok" under the Division "East Territorial".</summary>
    public class utblMstListItem
    {
        public long ItemID { get; set; }
        public int ListID { get; set; }

        /// <summary>The item above it (of the list's parent list); null for a top list.</summary>
        public long? ParentItemID { get; set; }

        /// <summary>The fixed master's item above it (e.g. the district's id) when the list sits under a fixed master.</summary>
        public long? ParentMasterItemID { get; set; }

        /// <summary>Optional short code shown with the name, e.g. GTK.</summary>
        public string? Code { get; set; }
        public string Name { get; set; } = string.Empty;

        /// <summary>
        /// Optional extra fields of the item as a JSON object, e.g. {"asksHotel": true, "documents": [{"code": "fssai",
        /// "name": "FSSAI licence", "required": true}]}: forms read yes/no fields of the chosen items (calculated values),
        /// and document rules read their documents.
        /// </summary>
        public string? AttributesJson { get; set; }

        public int SortOrder { get; set; }
        public bool IsActive { get; set; } = true;
        public string LastUpdatedBy { get; set; } = string.Empty;
        public DateTime TransDate { get; set; } = DateTime.Now;

        public virtual utblMstList List { get; set; } = null!;
        public virtual utblMstListItem? ParentItem { get; set; }
    }
}
