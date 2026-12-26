namespace ATOGRegistration.DynamicDashboard.Contracts.DTOs.DynamicReport
{
    public sealed class DomainRootSummaryDto
    {
        public string RootKey { get; set; } = string.Empty;
        public string ModuleName { get; set; } = string.Empty;
        public string EntityName { get; set; } = string.Empty;
        public string DisplayName { get; set; } = string.Empty;
        public string? SchemaName { get; set; }
        public string? TableName { get; set; }
        public int FieldCount { get; set; }
    }

    public sealed class DomainRootFieldsDto
    {
        public string RootKey { get; set; } = string.Empty;
        public string ModuleName { get; set; } = string.Empty;
        public string EntityName { get; set; } = string.Empty;
        public string DisplayName { get; set; } = string.Empty;
        public string? SchemaName { get; set; }
        public string? TableName { get; set; }
        public List<DomainFieldNode> AvailableFields { get; set; } = new();
    }

    public sealed class JsonSchemaSampleRowDto
    {
        public string RowToken { get; set; } = string.Empty;
        public string Label { get; set; } = string.Empty;
    }

    public sealed class JsonSchemaDiscoveredFieldDto
    {
        public string Name { get; set; } = string.Empty;
        public string Label { get; set; } = string.Empty;
        public string JsonPath { get; set; } = string.Empty;
        public string DataType { get; set; } = "string";
        public string Role { get; set; } = "Dimension";
    }

    public sealed class JsonSchemaDiscoveryRequestDto
    {
        public string RootKey { get; set; } = string.Empty;
        public string SourcePath { get; set; } = string.Empty;
        public string RowToken { get; set; } = string.Empty;
    }

    public sealed class ActiveDatasetDescriptorDto
    {
        public long? DatasetDefinitionID { get; set; }
        public string DatasetKey { get; set; } = string.Empty;
        public string DisplayName { get; set; } = string.Empty;
        public string? Description { get; set; }
        public string DomainRootKey { get; set; } = string.Empty;
        public List<DatasetFieldSummaryDto> AvailableDimensions { get; set; } = new();
        public List<DatasetFieldSummaryDto> AvailableMetrics { get; set; } = new();
    }

    public sealed class DatasetFieldSummaryDto
    {
        public string Key { get; set; } = string.Empty;
        public string Label { get; set; } = string.Empty;
        public string DataType { get; set; } = "string";
        public string Role { get; set; } = "Dimension";
    }
}
