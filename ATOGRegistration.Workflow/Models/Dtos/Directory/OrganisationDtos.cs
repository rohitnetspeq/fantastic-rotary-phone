using System.ComponentModel.DataAnnotations;

namespace ATOGRegistration.Workflow.Models.Dtos.Directory
{
    public class OrgUnitDto
    {
        public int Id { get; set; }
        public string Code { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string? Kind { get; set; }
        public int? ParentId { get; set; }

        /// <summary>Names from the top unit down, e.g. "Finance › Accounts".</summary>
        public string Path { get; set; } = string.Empty;

        /// <summary>0 for a top unit, 1 for a unit under it, …</summary>
        public int Depth { get; set; }
        public int SortOrder { get; set; }
        public bool IsActive { get; set; }
        public int UserCount { get; set; }
    }

    public class DesignationDto
    {
        public int Id { get; set; }
        public string Code { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public int? Level { get; set; }
        public int SortOrder { get; set; }
        public bool IsActive { get; set; }
        public int UserCount { get; set; }
    }

    /// <summary>What a copy of departments / sections and designations from the master lists did.</summary>
    public class OrganisationSyncResult
    {
        /// <summary>The master lists the departments / sections come from, top list first (e.g. Department, Section).</summary>
        public List<string> UnitLists { get; set; } = new();
        public string? DesignationList { get; set; }

        public int UnitsAdded { get; set; }
        public int UnitsUpdated { get; set; }
        public int UnitsDeactivated { get; set; }
        public int DesignationsAdded { get; set; }
        public int DesignationsUpdated { get; set; }
        public int DesignationsDeactivated { get; set; }
        public List<string> Notes { get; set; } = new();
    }

    public class UserPostingDto
    {
        public int? OrgUnitId { get; set; }
        public int? DesignationId { get; set; }
        public bool IsPrimary { get; set; }

        /// <summary>Display only.</summary>
        public string? OrgUnitName { get; set; }
        public string? DesignationName { get; set; }
    }

    public class SaveUserPostingsRequest
    {
        /// <summary>Replaces the user's postings. Each needs a unit, a designation or both; the first primary wins.</summary>
        public List<UserPostingDto> Postings { get; set; } = new();
    }

    public class PostedUserQuery
    {
        public string? Search { get; set; }

        /// <summary>Posted in this unit or a unit under it.</summary>
        public int? OrgUnitId { get; set; }
        public int? DesignationId { get; set; }

        /// <summary>Only users with no posting yet.</summary>
        public bool Unmapped { get; set; }

        public int PageNumber { get; set; } = 1;
        public int PageSize { get; set; } = 25;
    }

    /// <summary>
    /// Quick mapping: sets the department / section and/or designation of the selected users' primary posting
    /// (their other postings stay). A null value with its Change flag set clears that part.
    /// </summary>
    public class SetPrimaryPostingsRequest
    {
        public List<string> UserIds { get; set; } = new();
        public bool ChangeUnit { get; set; }
        public int? OrgUnitId { get; set; }
        public bool ChangeDesignation { get; set; }
        public int? DesignationId { get; set; }
    }

    public class PostedUserDto
    {
        public string UserId { get; set; } = string.Empty;
        public string DisplayName { get; set; } = string.Empty;
        public string? Email { get; set; }
        public List<UserPostingDto> Postings { get; set; } = new();
    }
}
