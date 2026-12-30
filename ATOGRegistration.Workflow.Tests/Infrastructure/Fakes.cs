using ATOGRegistration.Workflow.Interfaces.Adapters;
using ATOGRegistration.Workflow.Models.Dtos.Adapters;
using ATOGRegistration.Workflow.Models.Dtos.Definitions;
using ATOGRegistration.Workflow.Models.Dtos.Migration;
using ATOGRegistration.Workflow.Models.Dtos.Notifications;
using ATOGRegistration.Workflow.Models.Dtos.Runtime;
using ATOGRegistration.Workflow.Models.Dtos;
using ATOGRegistration.Workflow.Models.Enums;
using ATOGRegistration.Workflow.Services.SubjectFields;
using System.Data.Common;

namespace ATOGRegistration.Workflow.Tests.Infrastructure
{
    public sealed class FakeSubjectProvider : IWorkflowSubjectProvider
    {
        public Dictionary<string, WorkflowSubject> Subjects { get; } = new();
        public List<WorkflowStatusChange> StatusChanges { get; } = new();
        public Dictionary<string, IReadOnlyList<string>> EditableFields { get; } = new();

        public WorkflowSubject Add(string subjectId, string applicantUserId, long blockId = 1, long districtId = 10, string? dataJson = null)
        {
            var subject = new WorkflowSubject
            {
                SubjectId = subjectId,
                SubjectNumber = "APP-" + subjectId,
                ApplicantUserId = applicantUserId,
                DistrictID = districtId,
                BlockID = blockId,
                DataJson = dataJson ?? "{}"
            };
            Subjects[subjectId] = subject;
            return subject;
        }

        public Task<WorkflowSubject?> GetSubjectAsync(string subjectId, CancellationToken cancellationToken = default) =>
            Task.FromResult(Subjects.GetValueOrDefault(subjectId));

        public Task OnStatusChangedAsync(WorkflowStatusChange change, DbTransaction? transaction, CancellationToken cancellationToken = default)
        {
            StatusChanges.Add(change);
            return Task.CompletedTask;
        }

        public Task SetEditableFieldsAsync(string subjectId, IReadOnlyList<string> fieldNames, CancellationToken cancellationToken = default)
        {
            EditableFields[subjectId] = fieldNames;
            return Task.CompletedTask;
        }
    }

    /// <summary>In-memory users with roles, permissions and zone mappings.</summary>
    public sealed class FakeDirectory : IWorkflowDirectory
    {
        private readonly Dictionary<string, FakeUser> _users = new();

        public FakeDirectory AddUser(string userId, string role, WfZoneLevel level = WfZoneLevel.State, long zoneId = 0, params string[] permissions)
        {
            var user = new FakeUser(userId, role, level, zoneId, permissions.ToList());
            _users[userId] = user;
            return this;
        }

        public Task<bool> CanActAsync(string userId, AssignmentRule rule, ZoneRef zone, CancellationToken cancellationToken = default) =>
            Task.FromResult(_users.TryGetValue(userId, out var user) && Matches(user, rule, zone));

        public Task<IReadOnlyList<WorkflowUser>> FindEligibleUsersAsync(AssignmentRule rule, ZoneRef zone, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<WorkflowUser>>(_users.Values
                .Where(u => Matches(u, rule, zone))
                .OrderBy(u => u.UserId)
                .Select(u => new WorkflowUser { UserId = u.UserId, DisplayName = u.UserId })
                .ToList());

        public Task<WorkflowUserAccess> GetUserAccessAsync(string userId, CancellationToken cancellationToken = default)
        {
            if (!_users.TryGetValue(userId, out var user))
                return Task.FromResult(new WorkflowUserAccess());

            return Task.FromResult(new WorkflowUserAccess
            {
                Roles = new[] { user.Role },
                Permissions = user.Permissions,
                DistrictIds = user.Level == WfZoneLevel.District ? new[] { user.ZoneId } : Array.Empty<long>(),
                BlockIds = user.Level == WfZoneLevel.Block ? new[] { user.ZoneId } : Array.Empty<long>(),
                GpuIds = user.Level == WfZoneLevel.GPU ? new[] { user.ZoneId } : Array.Empty<long>()
            });
        }

        public Task<WorkflowUser?> GetUserAsync(string userId, CancellationToken cancellationToken = default) =>
            Task.FromResult(_users.ContainsKey(userId) ? new WorkflowUser { UserId = userId, DisplayName = userId } : null);

        public Task<IReadOnlyList<WorkflowUser>> SearchUsersAsync(string term, int take = 20, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<WorkflowUser>>(_users.Keys.Where(k => k.Contains(term)).Take(take)
                .Select(k => new WorkflowUser { UserId = k, DisplayName = k }).ToList());

        public Task<IReadOnlyList<LookupItem>> GetRolesAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<LookupItem>>(_users.Values.Select(u => u.Role).Distinct()
                .Select(r => new LookupItem { Value = r, Text = r }).ToList());

        public Task<IReadOnlyList<LookupItem>> GetPermissionsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<LookupItem>>(Array.Empty<LookupItem>());

        private static bool Matches(FakeUser user, AssignmentRule rule, ZoneRef zone)
        {
            if (rule.UserId != null && rule.UserId != user.UserId)
                return false;
            if (rule.Roles.Count > 0 && !rule.Roles.Contains(user.Role))
                return false;
            if (rule.PermissionKey != null && !user.Permissions.Contains(rule.PermissionKey))
                return false;
            if (rule.ZoneLevel == WfZoneLevel.State)
                return true;
            return user.Level == rule.ZoneLevel && zone.IdAt(rule.ZoneLevel) == user.ZoneId;
        }

        private sealed record FakeUser(string UserId, string Role, WfZoneLevel Level, long ZoneId, List<string> Permissions);
    }

    public sealed class FakeFormCatalog : IWorkflowFormCatalog
    {
        /// <summary>Report forms and the roles that fill them; a form not listed is an unrestricted report form.</summary>
        public Dictionary<string, IReadOnlyList<string>?> StageFormRoles { get; } = new();

        public Task<IReadOnlyList<LookupItem>> GetFormsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<LookupItem>>(Array.Empty<LookupItem>());

        public Task<IReadOnlyList<string>?> GetStageFormRolesAsync(string formId, CancellationToken cancellationToken = default) =>
            Task.FromResult(StageFormRoles.TryGetValue(formId, out var roles) ? roles : (IReadOnlyList<string>?)Array.Empty<string>());

        /// <summary>The questions of a form (none for a form not listed).</summary>
        public Dictionary<string, List<FormFieldInfo>> Fields { get; } = new();

        public Task<IReadOnlyList<FormFieldInfo>> GetFieldsAsync(string formId, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<FormFieldInfo>>(Fields.TryGetValue(formId, out var fields) ? fields.ToList() : Array.Empty<FormFieldInfo>());
    }

    /// <summary>Legacy records of the host, by status.</summary>
    public sealed class FakeMigrationSource : IWorkflowMigrationSource
    {
        public List<LegacyRecord> Records { get; } = new();

        public static readonly Dictionary<string, WfStatus?> Equivalents = new()
        {
            ["Draft"] = null,
            ["Submitted"] = WfStatus.UnderReview,
            ["Returned"] = WfStatus.ReturnedToApplicant,
            ["Approved"] = WfStatus.Approved
        };

        public void Add(string subjectId, string status, string? lastActorId = null) =>
            Records.Add(new LegacyRecord { SubjectId = subjectId, SubjectNumber = "APP-" + subjectId, Status = status, LastActorId = lastActorId });

        public Task<IReadOnlyList<LegacyStatusInfo>> GetStatusesAsync(ServiceDto service, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<LegacyStatusInfo>>(Records
                .GroupBy(r => r.Status)
                .Select(g => new LegacyStatusInfo { Value = g.Key, Label = g.Key, Count = g.Count(), Equivalent = Equivalents.GetValueOrDefault(g.Key) })
                .ToList());

        public Task<IReadOnlyList<LegacyRecord>> GetRecordsAsync(ServiceDto service, LegacyRecordQuery query, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<LegacyRecord>>(Records
                .Where(r => query.Statuses.Contains(r.Status))
                .Where(r => query.AfterSubjectId == null || string.CompareOrdinal(r.SubjectId, query.AfterSubjectId) > 0)
                .OrderBy(r => r.SubjectId, StringComparer.Ordinal)
                .Take(query.Take)
                .ToList());
    }

    /// <summary>Records notifications; set FailWith to make delivery throw.</summary>
    public sealed class FakeNotifier : IWorkflowNotifier
    {
        public List<WorkflowNotification> Sent { get; } = new();
        public string? FailWith { get; set; }

        public Task SendAsync(WorkflowNotification notification, CancellationToken cancellationToken = default)
        {
            if (FailWith != null)
                throw new InvalidOperationException(FailWith);
            Sent.Add(notification);
            return Task.CompletedTask;
        }
    }

    /// <summary>Application fields: IsPaid, ValidTill, ApprovedBy, Score, Note; ApplicationNumber is auto-generated.</summary>
    public sealed class FakeSubjectFields : IWorkflowSubjectFields
    {
        public List<SubjectFieldInfo> Fields { get; } = new()
        {
            new() { Name = "IsPaid", Label = "Paid", Type = SubjectFieldTypes.Boolean },
            new() { Name = "ValidTill", Label = "Valid till", Type = SubjectFieldTypes.Date, IsNullable = true },
            new() { Name = "ApprovedBy", Label = "Approved by", Type = SubjectFieldTypes.Text, IsNullable = true, MaxLength = 50 },
            new() { Name = "Score", Label = "Score", Type = SubjectFieldTypes.Integer, IsNullable = true },
            new() { Name = "Note", Label = "Note", Type = SubjectFieldTypes.Text, IsNullable = true },
            new() { Name = "ApplicationNumber", Label = "Application number", Type = SubjectFieldTypes.Text, IsReadOnly = true, ReadOnlyReason = "auto-generated" }
        };

        /// <summary>Converted values written per call: subject id → field → value.</summary>
        public List<(string SubjectId, Dictionary<string, object> Values)> Applied { get; } = new();

        public Task<IReadOnlyList<SubjectFieldInfo>> GetFieldsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<SubjectFieldInfo>>(Fields);

        public Task ApplyAsync(string subjectId, IReadOnlyList<SubjectFieldValue> values, DbTransaction? transaction, CancellationToken cancellationToken = default)
        {
            var written = new Dictionary<string, object>();
            foreach (var value in values)
            {
                var field = Fields.FirstOrDefault(f => f.Name == value.Field)
                    ?? throw new WorkflowException(WorkflowErrorCode.Validation, $"The application has no field '{value.Field}'.");
                if (field.IsReadOnly)
                    throw new WorkflowException(WorkflowErrorCode.Validation, $"'{field.Label}' cannot be set: {field.ReadOnlyReason}.");
                written[field.Name] = SqlTableSubjectFields.Convert(field, value.Value);
            }
            Applied.Add((subjectId, written));
            return Task.CompletedTask;
        }
    }

    /// <summary>Form answers ("data.&lt;question&gt;" field updates) written per call: subject id → question → value.</summary>
    public sealed class FakeSubjectAnswers : IWorkflowSubjectAnswers
    {
        public List<(string SubjectId, Dictionary<string, object?> Values)> Applied { get; } = new();

        public Task ApplyAnswersAsync(string subjectId, IReadOnlyList<SubjectFieldValue> values, WorkflowActor actor, DbTransaction? transaction,
            CancellationToken cancellationToken = default)
        {
            Applied.Add((subjectId, values.ToDictionary(v => v.Field, v => v.Value)));
            return Task.CompletedTask;
        }
    }
}
