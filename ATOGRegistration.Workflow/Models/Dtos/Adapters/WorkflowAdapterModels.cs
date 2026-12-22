using ATOGRegistration.Workflow.Models.Enums;

namespace ATOGRegistration.Workflow.Models.Dtos.Adapters
{
    /// <summary>What the engine needs to know about a host record (e.g. an application).</summary>
    public class WorkflowSubject
    {
        public string SubjectId { get; set; } = string.Empty;
        public string? SubjectNumber { get; set; }
        public string ApplicantUserId { get; set; } = string.Empty;

        /// <summary>
        /// Who applied: an official on someone's behalf or the citizen. Needed when the application type accepts both;
        /// otherwise the application type's setting is used. Treated as Citizen when both are accepted and it is missing.
        /// </summary>
        public WfApplicantType? ApplicantType { get; set; }

        /// <summary>Submitted form data; used by conditions and the routing map.</summary>
        public string? DataJson { get; set; }

        public long? DistrictID { get; set; }
        public long? BlockID { get; set; }
        public long? GPUID { get; set; }

        /// <summary>Extra host fields for conditions, available as "subject.&lt;name&gt;" (e.g. subject.formName).</summary>
        public Dictionary<string, string?> Properties { get; set; } = new();
    }

    /// <summary>Jurisdiction of a subject, used to scope assignment.</summary>
    public class ZoneRef
    {
        public long? DistrictID { get; set; }
        public long? BlockID { get; set; }
        public long? GPUID { get; set; }

        /// <summary>
        /// The application's jurisdiction values: level id → value id (utblWfJurisdictionLevels / Values), every level
        /// it has, including the ones above its answers. Checked by the workflow itself; host directories ignore it.
        /// </summary>
        public Dictionary<int, long> Values { get; set; } = new();

        public long? IdAt(WfZoneLevel level) => level switch
        {
            WfZoneLevel.District => DistrictID,
            WfZoneLevel.Block => BlockID,
            WfZoneLevel.GPU => GPUID,
            _ => null
        };
    }

    /// <summary>
    /// Who may work on a step. All populated criteria must match:
    /// specific user, any of the roles, the permission key, and a zone mapping at <see cref="ZoneLevel"/>.
    /// </summary>
    public class AssignmentRule
    {
        public string? UserId { get; set; }
        public IReadOnlyList<string> Roles { get; set; } = Array.Empty<string>();
        public string? PermissionKey { get; set; }
        public WfZoneLevel ZoneLevel { get; set; } = WfZoneLevel.State;

        /// <summary>
        /// The jurisdiction level (utblWfJurisdictionLevels.Id) the user must cover the application's value of; wins over
        /// <see cref="ZoneLevel"/>. Checked by the workflow from its officer mappings, so host directories ignore it.
        /// </summary>
        public int? JurisdictionLevelId { get; set; }

        /// <summary>
        /// Units (departments/sections) the user must be posted in; empty = any. Checked by the workflow from its own
        /// postings (utblWfUserPostings), so host directories can ignore it.
        /// </summary>
        public IReadOnlyList<int> OrgUnitIds { get; set; } = Array.Empty<int>();

        /// <summary>Designations the user must hold, in the same posting as the unit; empty = any.</summary>
        public IReadOnlyList<int> DesignationIds { get; set; } = Array.Empty<int>();

        public bool HasPostingRule => OrgUnitIds.Count > 0 || DesignationIds.Count > 0;
    }

    public class WorkflowUser
    {
        public string UserId { get; set; } = string.Empty;
        public string DisplayName { get; set; } = string.Empty;
        public string? Email { get; set; }

        /// <summary>A mobile to text instead of the one on the account (e.g. the applicant's from the form); null: the account's.</summary>
        public string? Phone { get; set; }

        /// <summary>False: email and SMS only to <see cref="Email"/> / <see cref="Phone"/>, never the account's mobile.</summary>
        public bool AccountContact { get; set; } = true;
    }

    public class WorkflowUserAccess
    {
        /// <summary>Jurisdiction values the user is mapped to (each covering everything under it); filled by the workflow.</summary>
        public IReadOnlyList<long> JurisdictionValueIds { get; set; } = Array.Empty<long>();

        /// <summary>Mapped to the whole state: every value of every level.</summary>
        public bool AllJurisdictions { get; set; }

        public IReadOnlyList<string> Roles { get; set; } = Array.Empty<string>();
        public IReadOnlyList<string> Permissions { get; set; } = Array.Empty<string>();
        public IReadOnlyList<long> DistrictIds { get; set; } = Array.Empty<long>();
        public IReadOnlyList<long> BlockIds { get; set; } = Array.Empty<long>();
        public IReadOnlyList<long> GpuIds { get; set; } = Array.Empty<long>();

        /// <summary>The user's postings (unit and/or designation), added by the workflow.</summary>
        public IReadOnlyList<UserPostingRef> Postings { get; set; } = Array.Empty<UserPostingRef>();
    }

    /// <summary>A form's definition; Version is the published version it is (null: a working copy never published).</summary>
    public sealed record FormSchema(string Name, string SchemaJson, int? Version);

    /// <summary>One posting of a user: a unit and/or a designation.</summary>
    public sealed record UserPostingRef(int? OrgUnitId, int? DesignationId);

    public class LookupItem
    {
        public string Value { get; set; } = string.Empty;
        public string Text { get; set; } = string.Empty;
    }

    /// <summary>A field of a host form, offered to the condition builder and field-level return.</summary>
    public class FormFieldInfo
    {
        public string Name { get; set; } = string.Empty;
        public string Title { get; set; } = string.Empty;
        public string Type { get; set; } = string.Empty;
        public IReadOnlyList<LookupItem> Choices { get; set; } = Array.Empty<LookupItem>();

        /// <summary>For text questions: the input type, e.g. date, datetime-local, number (null = plain text).</summary>
        public string? InputType { get; set; }

        /// <summary>
        /// Filled during processing, not when applying (the field, or its panel / page, is marked "Filled later"): a
        /// step must unlock it ("Provide information", or an officer step's editable fields).
        /// </summary>
        public bool FilledLater { get; set; }

        /// <summary>
        /// The jurisdiction level (code) whose values the question offers (form builder "Choices from master →
        /// Jurisdiction: …"): its answer routes the application at that level. Null for other questions.
        /// </summary>
        public string? JurisdictionLevel { get; set; }

        /// <summary>
        /// For lists of rows (dynamic panel, matrix): the questions / columns of each row (empty otherwise). Hosts may
        /// leave it empty.
        /// </summary>
        public IReadOnlyList<FormFieldInfo> Columns { get; set; } = Array.Empty<FormFieldInfo>();

        /// <summary>
        /// For matrices with fixed rows (matrix, matrixdropdown): the rows, whose answers are data.&lt;name&gt;.&lt;row&gt;
        /// (.&lt;column&gt;). Empty otherwise.
        /// </summary>
        public IReadOnlyList<LookupItem> Rows { get; set; } = Array.Empty<LookupItem>();
    }

    /// <summary>Field (column) types a field update can target.</summary>
    public static class SubjectFieldTypes
    {
        public const string Text = "text";
        public const string Integer = "integer";
        public const string Decimal = "decimal";
        public const string Boolean = "boolean";
        public const string Date = "date";
        public const string DateTime = "datetime";
    }

    /// <summary>A field of the host's application record, as offered to the designer's "Set fields".</summary>
    public class SubjectFieldInfo
    {
        public string Name { get; set; } = string.Empty;
        public string Label { get; set; } = string.Empty;

        /// <summary>text | integer | decimal | boolean | date | datetime (see <see cref="SubjectFieldTypes"/>).</summary>
        public string Type { get; set; } = SubjectFieldTypes.Text;

        /// <summary>The database type, for display (e.g. nvarchar(100)).</summary>
        public string? DbType { get; set; }

        public bool IsNullable { get; set; }
        public int? MaxLength { get; set; }

        /// <summary>Auto-generated or managed elsewhere: shown but cannot be set.</summary>
        public bool IsReadOnly { get; set; }
        public string? ReadOnlyReason { get; set; }

        /// <summary>Optional fixed choices (value → text), e.g. for a status code column.</summary>
        public IReadOnlyList<LookupItem> Choices { get; set; } = Array.Empty<LookupItem>();
    }

    /// <summary>A resolved value to write: null, string, bool, number, DateTime or JsonElement.</summary>
    public class SubjectFieldValue
    {
        public string Field { get; set; } = string.Empty;
        public object? Value { get; set; }
    }

    /// <summary>Status change pushed to the host so it can update its own records.</summary>
    public class WorkflowStatusChange
    {
        public string SubjectId { get; set; } = string.Empty;
        public Guid InstanceId { get; set; }
        public WfStatus Status { get; set; }
        public string? StageName { get; set; }
        public bool IsApproved { get; set; }
        public string? ActorId { get; set; }
        public string? Remarks { get; set; }

        /// <summary>The action that caused the change (e.g. "approve", "convert"), so hosts can apply side effects.</summary>
        public string? ActionKey { get; set; }

        /// <summary>
        /// The record was just moved onto the workflow from the legacy process. Hosts usually keep their
        /// "last modified by" details, since the record's status is only being re-stated.
        /// </summary>
        public bool IsMigration { get; set; }

        /// <summary>Custom status chosen by the workflow step or action (null: none; the built-in one is shown).</summary>
        public int? HostStatusCode { get; set; }

        /// <summary>The status shown to users (utblWfStatuses id): the custom one when it applies, else the built-in one.</summary>
        public int StatusId { get; set; }
        public string StatusName { get; set; } = string.Empty;
        public string StatusColor { get; set; } = "secondary";
    }
}
