using ATOGRegistration.Workflow.Models.Enums;

namespace ATOGRegistration.Workflow.Models.Dtos.Directory
{
    /// <summary>A jurisdiction level (see utblWfJurisdictionLevel).</summary>
    public class JurisdictionLevelDto
    {
        public int Id { get; set; }
        public string Code { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public int? ParentLevelId { get; set; }

        /// <summary>The level with the levels above it, e.g. "District › Office › Location".</summary>
        public string Path { get; set; } = string.Empty;
        public WfZoneLevel? LegacyLevel { get; set; }

        /// <summary>The master list its values come from, and that list's name.</summary>
        public string MasterCode { get; set; } = string.Empty;
        public string? MasterName { get; set; }
        public int SortOrder { get; set; }
        public bool IsActive { get; set; }
        public int ValueCount { get; set; }
    }

    /// <summary>
    /// A level is a master list: its parent level follows the master's parent list (which must be a level already). The
    /// code is what routing maps and conditions use (default: the master's code).
    /// </summary>
    public class SaveJurisdictionLevelRequest
    {
        public int? Id { get; set; }
        public string MasterCode { get; set; } = string.Empty;
        public string Code { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public int SortOrder { get; set; }
        public bool IsActive { get; set; } = true;
    }

    /// <summary>A master list that can be a level (the host's masters and the built-in processing locations).</summary>
    public class JurisdictionMasterDto
    {
        public string Code { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string? ParentCode { get; set; }
        public string? ParentName { get; set; }

        /// <summary>Already a level.</summary>
        public bool IsLevel { get; set; }

        /// <summary>Its parent list is a level (or it has none): it can be added.</summary>
        public bool CanAdd { get; set; }
    }

    public class JurisdictionValueDto
    {
        public long Id { get; set; }
        public int LevelId { get; set; }
        public long? ParentId { get; set; }

        /// <summary>The values above it, e.g. "East Territorial › Gangtok".</summary>
        public string? ParentPath { get; set; }
        public string? Code { get; set; }
        public string Name { get; set; } = string.Empty;
        public string? ExternalId { get; set; }
        public int SortOrder { get; set; }
        public bool IsActive { get; set; }

        public int OfficerCount { get; set; }
    }

    public class JurisdictionValueQuery
    {
        public int LevelId { get; set; }
        public long? ParentId { get; set; }
        public string? Search { get; set; }
        public bool IncludeInactive { get; set; } = true;
        public int Page { get; set; } = 1;
        public int PageSize { get; set; } = 50;
    }

    public class JurisdictionValuePage
    {
        public List<JurisdictionValueDto> Items { get; set; } = new();
        public int Total { get; set; }
    }


    /// <summary>An officer's jurisdiction: a value covering everything under it.</summary>
    public class UserJurisdictionDto
    {
        public long MappingId { get; set; }
        public string UserId { get; set; } = string.Empty;
        public string DisplayName { get; set; } = string.Empty;
        public long ValueId { get; set; }
        public int? LevelId { get; set; }
        public string LevelName { get; set; } = string.Empty;

        /// <summary>The value with the values above it, e.g. "East Territorial › Gangtok".</summary>
        public string ValuePath { get; set; } = string.Empty;
    }

    public class UserJurisdictionQuery
    {
        public string? UserId { get; set; }
        public long? ValueId { get; set; }
        public int? LevelId { get; set; }
        public string? Search { get; set; }

        /// <summary>Sort by level and place instead of by officer.</summary>
        public bool ByPlace { get; set; }
        public int Page { get; set; } = 1;
        public int PageSize { get; set; } = 50;
    }

    public class UserJurisdictionPage
    {
        public List<UserJurisdictionDto> Items { get; set; } = new();
        public int Total { get; set; }
    }

    public class MapJurisdictionUsersRequest
    {
        public List<long> ValueIds { get; set; } = new();
        public List<string> UserIds { get; set; } = new();
    }

    /// <summary>An officer with all their mappings (the Officers tab lists one row per officer).</summary>
    public class OfficerJurisdictionsDto
    {
        public string UserId { get; set; } = string.Empty;
        public string DisplayName { get; set; } = string.Empty;
        public string? Email { get; set; }

        /// <summary>Mapped to the whole state (every level and value).</summary>
        public bool WholeState { get; set; }

        /// <summary>The mappings per level, in level order.</summary>
        public List<OfficerLevelMappingsDto> Levels { get; set; } = new();
    }

    public class OfficerLevelMappingsDto
    {
        public int LevelId { get; set; }
        public string LevelName { get; set; } = string.Empty;

        /// <summary>The officer is mapped to every active value of the level.</summary>
        public bool CoversAll { get; set; }

        public List<UserJurisdictionDto> Mappings { get; set; } = new();
    }

    public class OfficerJurisdictionsPage
    {
        public List<OfficerJurisdictionsDto> Items { get; set; } = new();

        /// <summary>Officers matching (not mappings).</summary>
        public int Total { get; set; }
    }

    /// <summary>
    /// Replaces one officer's mappings with these values (or the whole state): values not listed are removed, new ones
    /// added. No values and not the whole state removes every mapping of the officer.
    /// </summary>
    public class SetOfficerJurisdictionsRequest
    {
        public string UserId { get; set; } = string.Empty;
        public List<long> ValueIds { get; set; } = new();
        public bool WholeState { get; set; }
    }

    /// <summary>What a sync / copy did.</summary>
    public class JurisdictionSyncResult
    {
        public int ValuesAdded { get; set; }
        public int ValuesUpdated { get; set; }
        public int ValuesDeactivated { get; set; }
        public int MappingsAdded { get; set; }
        public List<string> Notes { get; set; } = new();
    }

    /// <summary>
    /// What an application type offers its applicants: per level, the values ticked (none: every active value) and the
    /// level's active values to tick from.
    /// </summary>
    public class ServiceOfferedValuesDto
    {
        public List<OfferedLevelDto> Levels { get; set; } = new();
    }

    public class OfferedLevelDto
    {
        public string Code { get; set; } = string.Empty;

        /// <summary>The level with the levels above it, e.g. "District › Office › Location code".</summary>
        public string Path { get; set; } = string.Empty;

        /// <summary>The level's active values (and any inactive one still ticked).</summary>
        public List<OfferedValueDto> Values { get; set; } = new();
    }

    public class OfferedValueDto
    {
        public long Id { get; set; }

        /// <summary>The value with the values above it, e.g. "Namchi › BAC Office › BAC Martam - BAC_MAR".</summary>
        public string Path { get; set; } = string.Empty;
        public bool IsActive { get; set; }
        public bool Offered { get; set; }
    }

    /// <summary>The values an application type offers (any levels); empty offers every value of every level.</summary>
    public class SaveOfferedValuesRequest
    {
        public List<long> ValueIds { get; set; } = new();
    }
}
