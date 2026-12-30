using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using ATOGRegistration.Workflow.Data;
using ATOGRegistration.Workflow.Interfaces.Adapters;
using ATOGRegistration.Workflow.Models.Dtos;
using ATOGRegistration.Workflow.Models.Dtos.Adapters;
using System.Data;
using System.Data.Common;
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace ATOGRegistration.Workflow.Services.SubjectFields
{
    /// <summary>
    /// The host's application table (configuration section "Workflow:SubjectTable"). Its columns are read from SQL
    /// Server; auto-generated ones and the ones listed in Locked cannot be set.
    /// </summary>
    public class SubjectTableOptions
    {
        public const string SectionName = "Workflow:SubjectTable";

        /// <summary>e.g. dbo.utblFormBuilderApplications</summary>
        public string Table { get; set; } = string.Empty;

        /// <summary>Column holding the record id (the workflow's SubjectId).</summary>
        public string KeyColumn { get; set; } = "Id";

        /// <summary>Columns managed elsewhere (status, audit fields…) → reason shown to designers.</summary>
        public Dictionary<string, string> Locked { get; set; } = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>Friendlier labels; the column name otherwise.</summary>
        public Dictionary<string, string> Labels { get; set; } = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>Fixed choices per column (stored value → text), e.g. a status code.</summary>
        public Dictionary<string, Dictionary<string, string>> Choices { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Lists and sets columns of one SQL Server table through the workflow's connection and transaction.</summary>
    public class SqlTableSubjectFields : IWorkflowSubjectFields
    {
        private static readonly Regex Identifier = new("^[A-Za-z_][A-Za-z0-9_]*$", RegexOptions.Compiled);
        private static readonly Regex GeneratedDefault = new(@"newid|newsequentialid|getdate|getutcdate|sysdatetime|sysutcdatetime|sysdatetimeoffset|current_timestamp|next\s+value\s+for",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly TimeSpan CacheDuration = TimeSpan.FromMinutes(10);

        private readonly WorkflowDbContext _db;
        private readonly IMemoryCache _cache;
        private readonly SubjectTableOptions _options;

        public SqlTableSubjectFields(WorkflowDbContext db, IMemoryCache cache, IOptions<SubjectTableOptions> options)
        {
            _db = db;
            _cache = cache;
            _options = options.Value;
        }

        public async Task<IReadOnlyList<SubjectFieldInfo>> GetFieldsAsync(CancellationToken cancellationToken = default)
        {
            var key = "workflow:subject-fields:" + _options.Table;
            if (_cache.TryGetValue(key, out IReadOnlyList<SubjectFieldInfo>? cached) && cached != null)
                return cached;

            var (schema, table) = SplitTable();
            var connection = _db.Database.GetDbConnection();
            var opened = connection.State != ConnectionState.Open;
            if (opened)
                await connection.OpenAsync(cancellationToken);

            var fields = new List<SubjectFieldInfo>();
            try
            {
                await using var command = connection.CreateCommand();
                command.Transaction = _db.Database.CurrentTransaction?.GetDbTransaction();
                command.CommandText = """
                    SELECT c.name, t.name, c.max_length, c.precision, c.scale, c.is_nullable, c.is_identity, c.is_computed,
                           dc.definition,
                           CAST(CASE WHEN EXISTS (
                               SELECT 1 FROM sys.index_columns ic
                               JOIN sys.indexes i ON i.object_id = ic.object_id AND i.index_id = ic.index_id AND i.is_primary_key = 1
                               WHERE ic.object_id = c.object_id AND ic.column_id = c.column_id) THEN 1 ELSE 0 END AS bit)
                    FROM sys.columns c
                    JOIN sys.types t ON t.user_type_id = c.user_type_id
                    LEFT JOIN sys.default_constraints dc ON dc.object_id = c.default_object_id
                    WHERE c.object_id = OBJECT_ID(@table)
                    ORDER BY c.column_id
                    """;
                AddParameter(command, "@table", $"[{schema}].[{table}]");

                await using var reader = await command.ExecuteReaderAsync(cancellationToken);
                while (await reader.ReadAsync(cancellationToken))
                {
                    fields.Add(Describe(
                        name: reader.GetString(0),
                        dbType: reader.GetString(1),
                        maxLength: reader.GetInt16(2),
                        precision: reader.GetByte(3),
                        scale: reader.GetByte(4),
                        isNullable: reader.GetBoolean(5),
                        isIdentity: reader.GetBoolean(6),
                        isComputed: reader.GetBoolean(7),
                        defaultDefinition: reader.IsDBNull(8) ? null : reader.GetString(8),
                        isKey: reader.GetBoolean(9)));
                }
            }
            finally
            {
                if (opened)
                    await connection.CloseAsync();
            }

            if (fields.Count == 0)
                throw new InvalidOperationException($"Table '{_options.Table}' ({SubjectTableOptions.SectionName}:Table) was not found or has no columns.");

            _cache.Set(key, (IReadOnlyList<SubjectFieldInfo>)fields, CacheDuration);
            return fields;
        }

        public async Task ApplyAsync(string subjectId, IReadOnlyList<SubjectFieldValue> values, DbTransaction? transaction, CancellationToken cancellationToken = default)
        {
            if (values.Count == 0)
                return;

            var fields = (await GetFieldsAsync(cancellationToken)).ToDictionary(f => f.Name, StringComparer.OrdinalIgnoreCase);
            var (schema, table) = SplitTable();
            var connection = transaction?.Connection ?? _db.Database.GetDbConnection();
            var opened = connection.State != ConnectionState.Open;
            if (opened)
                await connection.OpenAsync(cancellationToken);

            try
            {
                await using var command = connection.CreateCommand();
                command.Transaction = transaction ?? _db.Database.CurrentTransaction?.GetDbTransaction();

                var sets = new List<string>();
                var index = 0;
                foreach (var value in values)
                {
                    if (!fields.TryGetValue(value.Field, out var field))
                        throw new WorkflowException(WorkflowErrorCode.Validation, $"The application has no field '{value.Field}'.");
                    if (field.IsReadOnly)
                        throw new WorkflowException(WorkflowErrorCode.Validation, $"'{field.Label}' cannot be set: {field.ReadOnlyReason}.");

                    var parameter = $"@p{index++}";
                    sets.Add($"[{field.Name}] = {parameter}");
                    AddParameter(command, parameter, Convert(field, value.Value));
                }

                command.CommandText = $"UPDATE [{schema}].[{table}] SET {string.Join(", ", sets)} WHERE [{Name(_options.KeyColumn)}] = @key";
                AddParameter(command, "@key", subjectId);

                if (await command.ExecuteNonQueryAsync(cancellationToken) == 0)
                    throw new WorkflowException(WorkflowErrorCode.NotFound, "The application record to update was not found.");
            }
            finally
            {
                if (opened)
                    await connection.CloseAsync();
            }
        }

        // ------------------------------------------------------------------ helpers

        private SubjectFieldInfo Describe(string name, string dbType, short maxLength, byte precision, byte scale, bool isNullable,
            bool isIdentity, bool isComputed, string? defaultDefinition, bool isKey)
        {
            var type = MapType(dbType);
            var length = dbType is "nvarchar" or "nchar" ? (maxLength < 0 ? (int?)null : maxLength / 2)
                : dbType is "varchar" or "char" ? (maxLength < 0 ? null : maxLength)
                : null;

            string? reason =
                isKey || string.Equals(name, _options.KeyColumn, StringComparison.OrdinalIgnoreCase) ? "record key" :
                isIdentity ? "auto-generated (identity)" :
                isComputed ? "auto-generated (computed column)" :
                dbType is "timestamp" or "rowversion" ? "auto-generated (row version)" :
                defaultDefinition != null && GeneratedDefault.IsMatch(defaultDefinition) ? $"auto-generated by the database {defaultDefinition}" :
                _options.Locked.TryGetValue(name, out var locked) ? locked :
                type == null ? $"type {dbType} is not supported" :
                null;

            return new SubjectFieldInfo
            {
                Name = name,
                Label = _options.Labels.TryGetValue(name, out var label) ? label : name,
                Type = type ?? SubjectFieldTypes.Text,
                DbType = dbType switch
                {
                    "nvarchar" or "nchar" or "varchar" or "char" => $"{dbType}({(length == null ? "max" : length.ToString())})",
                    "decimal" or "numeric" => $"{dbType}({precision},{scale})",
                    _ => dbType
                },
                IsNullable = isNullable,
                MaxLength = length,
                IsReadOnly = reason != null,
                ReadOnlyReason = reason,
                Choices = _options.Choices.TryGetValue(name, out var choices)
                    ? choices.Select(c => new LookupItem { Value = c.Key, Text = c.Value }).ToList()
                    : Array.Empty<LookupItem>()
            };
        }

        private static string? MapType(string dbType) => dbType switch
        {
            "bit" => SubjectFieldTypes.Boolean,
            "tinyint" or "smallint" or "int" or "bigint" => SubjectFieldTypes.Integer,
            "decimal" or "numeric" or "money" or "smallmoney" or "float" or "real" => SubjectFieldTypes.Decimal,
            "date" => SubjectFieldTypes.Date,
            "datetime" or "datetime2" or "smalldatetime" or "datetimeoffset" => SubjectFieldTypes.DateTime,
            "char" or "varchar" or "nchar" or "nvarchar" or "text" or "ntext" or "uniqueidentifier" => SubjectFieldTypes.Text,
            _ => null
        };

        /// <summary>The value as the column's type; throws a user-facing error when it does not fit.</summary>
        public static object Convert(SubjectFieldInfo field, object? value)
        {
            if (value is JsonElement json)
                value = json.ValueKind switch
                {
                    JsonValueKind.Null or JsonValueKind.Undefined => null,
                    JsonValueKind.String => json.GetString(),
                    JsonValueKind.True => true,
                    JsonValueKind.False => false,
                    JsonValueKind.Number => json.GetRawText(),
                    _ => json.GetRawText()
                };
            if (value is string s && string.IsNullOrWhiteSpace(s) && field.Type != SubjectFieldTypes.Text)
                value = null;

            if (value == null)
                return field.IsNullable ? DBNull.Value : throw Invalid(field, "a value (it cannot be empty)");

            var text = System.Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty;
            switch (field.Type)
            {
                case SubjectFieldTypes.Boolean:
                    if (value is bool b)
                        return b;
                    return text.Trim().ToLowerInvariant() switch
                    {
                        "true" or "1" or "yes" => true,
                        "false" or "0" or "no" => false,
                        _ => throw Invalid(field, "yes or no")
                    };
                case SubjectFieldTypes.Integer:
                    return long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var l) ? l : throw Invalid(field, "a whole number");
                case SubjectFieldTypes.Decimal:
                    return decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out var d) ? d : throw Invalid(field, "a number");
                case SubjectFieldTypes.Date:
                    return value is DateTime date ? date.Date
                        : DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.None, out var pd) ? pd.Date : throw Invalid(field, "a date");
                case SubjectFieldTypes.DateTime:
                    return value is DateTime dt ? dt
                        : DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var pdt) ? pdt : throw Invalid(field, "a date and time");
                default:
                    if (field.MaxLength != null && text.Length > field.MaxLength)
                        throw Invalid(field, $"at most {field.MaxLength} characters");
                    return text;
            }
        }

        private static WorkflowException Invalid(SubjectFieldInfo field, string expected) =>
            new(WorkflowErrorCode.Validation, $"'{field.Label}' needs {expected}.");

        private (string Schema, string Table) SplitTable()
        {
            var parts = (_options.Table ?? string.Empty).Replace("[", string.Empty).Replace("]", string.Empty).Split('.');
            return parts.Length == 2 ? (Name(parts[0]), Name(parts[1])) : ("dbo", Name(parts[0]));
        }

        private static string Name(string value) =>
            Identifier.IsMatch(value) ? value : throw new InvalidOperationException($"'{value}' is not a valid table or column name ({SubjectTableOptions.SectionName}).");

        private static void AddParameter(DbCommand command, string name, object value)
        {
            var parameter = command.CreateParameter();
            parameter.ParameterName = name;
            parameter.Value = value;
            command.Parameters.Add(parameter);
        }
    }
}
