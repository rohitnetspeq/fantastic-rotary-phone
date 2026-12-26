namespace ATOGRegistration.DynamicDashboard.Contracts.DTOs.DynamicReport
{
    public enum DomainFieldRole
    {
        Dimension = 1,
        Metric = 2,
        Date = 3
    }

    public sealed class DomainFieldNode
    {
        /// <summary>
        /// Expression path understood by DynamicDatasetCompiler:
        /// - Direct/Reference path: "School.SchoolName", "Student.Gender.GenderName"
        /// - SCD2 History path: "School.LocationHistories[Effective].District.DistrictName"
        /// - Built-in constant metric: "$const:1"
        /// </summary>
        public string SourcePath { get; set; } = string.Empty;

        /// <summary>
        /// Suggested default key for the dataset field (e.g., "StudentGenderGenderName" or "DistrictName").
        /// </summary>
        public string SuggestedKey { get; set; } = string.Empty;

        /// <summary>
        /// Human-readable label shown in the Admin Dataset Builder tree.
        /// </summary>
        public string DisplayLabel { get; set; } = string.Empty;

        /// <summary>
        /// Navigation group path for UI tree grouping (e.g., "Student > Gender" or "School > Location Histories").
        /// </summary>
        public string GroupPath { get; set; } = "Base";

        /// <summary>
        /// Normalized data type: "string", "number", "date", "boolean".
        /// </summary>
        public string DataType { get; set; } = "string";

        /// <summary>
        /// Recommended role in reports: Dimension, Metric, or Date.
        /// </summary>
        public DomainFieldRole RecommendedRole { get; set; } = DomainFieldRole.Dimension;

        public bool IsComputed { get; set; }
        public int JoinDepth { get; set; }
    }

    public sealed class DomainRootDescriptor
    {
        public string RootKey { get; set; } = string.Empty;
        public string ModuleName { get; set; } = string.Empty;
        public string EntityName { get; set; } = string.Empty;
        public string DisplayName { get; set; } = string.Empty;
        public string? SchemaName { get; set; }
        public string? TableName { get; set; }
        public Type EntityType { get; set; } = default!;
        public int MaxNavigationDepth { get; set; } = 3;
        public List<DomainFieldNode> AvailableFields { get; set; } = new();
    }
}
