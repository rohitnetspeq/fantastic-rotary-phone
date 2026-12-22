using ATOGRegistration.Workflow.Models.Enums;

namespace ATOGRegistration.Workflow.Models.Dtos.Migration
{
    /// <summary>How existing records with one legacy status are moved onto the workflow.</summary>
    public static class MigrationModes
    {
        /// <summary>Leave these records on the legacy process.</summary>
        public const string Skip = "skip";

        /// <summary>Place the record at a step (review, applicant action, payment, generation) or finish it at an End step.</summary>
        public const string Place = "place";

        /// <summary>Returned to the applicant; on resubmission it goes to the chosen review step.</summary>
        public const string Applicant = "applicant";
    }

    /// <summary>A legacy status reported by the host, with how many records have it.</summary>
    public class LegacyStatusInfo
    {
        public string Value { get; set; } = string.Empty;
        public string Label { get; set; } = string.Empty;
        public int Count { get; set; }

        /// <summary>Closest workflow status (used to suggest a mapping); null for records never submitted.</summary>
        public WfStatus? Equivalent { get; set; }
    }

    /// <summary>An existing host record that may be migrated.</summary>
    public class LegacyRecord
    {
        public string SubjectId { get; set; } = string.Empty;
        public string? SubjectNumber { get; set; }
        public string Status { get; set; } = string.Empty;

        /// <summary>Officer who last worked on the record, if known (offered as the preferred assignee).</summary>
        public string? LastActorId { get; set; }
    }

    public class LegacyRecordQuery
    {
        public IReadOnlyCollection<string> Statuses { get; set; } = Array.Empty<string>();

        /// <summary>Keyset paging: only records whose SubjectId sorts after this value.</summary>
        public string? AfterSubjectId { get; set; }

        public int Take { get; set; } = 500;
    }

    public class MigrationMapping
    {
        public string Status { get; set; } = string.Empty;
        public string Mode { get; set; } = MigrationModes.Skip;
        public string? NodeId { get; set; }

        /// <summary>Give the task to the officer who last worked on the record when still eligible.</summary>
        public bool KeepLastOfficer { get; set; } = true;
    }

    public class MigrationRequest
    {
        public Guid ServiceId { get; set; }

        /// <summary>
        /// Which of the service's workflows to migrate onto (null: the default). Only records whose district follows
        /// it are migrated; the others are counted as following another workflow.
        /// </summary>
        public string? WorkflowCode { get; set; }
        public List<MigrationMapping> Mappings { get; set; } = new();

        /// <summary>Execute only: continue after this record (from the previous batch's NextAfterSubjectId).</summary>
        public string? AfterSubjectId { get; set; }

        /// <summary>Execute only: records to migrate in this call.</summary>
        public int BatchSize { get; set; } = 50;
    }

    /// <summary>A step records can be placed at.</summary>
    public class MigrationTargetOption
    {
        public string NodeId { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string Type { get; set; } = string.Empty;

        /// <summary>For End steps: the outcome the record finishes with.</summary>
        public WfStatus? Outcome { get; set; }

        /// <summary>Review steps can also be the step an applicant resubmits to.</summary>
        public bool CanReceiveResubmission { get; set; }
    }

    public class MigrationOverviewDto
    {
        public Guid ServiceId { get; set; }
        public string ServiceCode { get; set; } = string.Empty;
        public string ServiceName { get; set; } = string.Empty;
        public bool UseWorkflowEngine { get; set; }
        public Guid DefinitionId { get; set; }
        public string WorkflowCode { get; set; } = string.Empty;
        public string WorkflowName { get; set; } = string.Empty;
        public int WorkflowVersion { get; set; }
        public int AlreadyOnWorkflow { get; set; }
        public List<LegacyStatusInfo> Statuses { get; set; } = new();
        public List<MigrationTargetOption> Targets { get; set; } = new();

        /// <summary>The service's workflows (default first, then those of district overrides); migrate onto each in turn.</summary>
        public List<MigrationWorkflowOption> Workflows { get; set; } = new();
    }

    public class MigrationWorkflowOption
    {
        public string Code { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public bool IsDefault { get; set; }

        /// <summary>Districts following it (empty for the default: every district without an override).</summary>
        public List<long> DistrictIds { get; set; } = new();
    }

    public class MigrationStatusRow
    {
        public string Status { get; set; } = string.Empty;
        public string Label { get; set; } = string.Empty;
        public string Target { get; set; } = string.Empty;
        public int Total { get; set; }
        public int AlreadyOnWorkflow { get; set; }

        /// <summary>Records whose district follows another of the service's workflows.</summary>
        public int OtherWorkflow { get; set; }
        public int ToMigrate { get; set; }
        public int Skipped { get; set; }
        public int Errors { get; set; }
        public int Warnings { get; set; }
    }

    public enum MigrationIssueSeverity
    {
        Error = 0,
        Warning = 1
    }

    public class MigrationIssue
    {
        public MigrationIssueSeverity Severity { get; set; }
        public string? SubjectId { get; set; }
        public string? SubjectNumber { get; set; }
        public string? Status { get; set; }
        public string Message { get; set; } = string.Empty;
    }

    public class MigrationReport
    {
        public List<MigrationStatusRow> Rows { get; set; } = new();

        /// <summary>First issues found (capped); counts below cover all records.</summary>
        public List<MigrationIssue> Issues { get; set; } = new();

        public int ErrorCount { get; set; }
        public int WarningCount { get; set; }
        public int ToMigrate { get; set; }

        /// <summary>The mapping is valid and there is something to migrate. Records with errors fail individually.</summary>
        public bool CanExecute { get; set; }
    }

    public class MigrationBatchResult
    {
        public int Migrated { get; set; }
        public int Failed { get; set; }
        public int AlreadyOnWorkflow { get; set; }

        /// <summary>Skipped: the record's district follows another of the service's workflows.</summary>
        public int OtherWorkflow { get; set; }
        public List<MigrationIssue> Errors { get; set; } = new();

        /// <summary>Pass back as AfterSubjectId to continue.</summary>
        public string? NextAfterSubjectId { get; set; }

        public bool Done { get; set; }
    }

    /// <summary>Places one existing record on the service's workflow (used by the migration and available to hosts).</summary>
    public class ImportSubjectRequest
    {
        public Guid ServiceId { get; set; }
        public string SubjectId { get; set; } = string.Empty;
        public string Mode { get; set; } = MigrationModes.Place;
        public string NodeId { get; set; } = string.Empty;
        public string? PreferredAssigneeId { get; set; }

        /// <summary>Optional: refuse when the application's district follows another workflow than this one.</summary>
        public string? WorkflowCode { get; set; }

        /// <summary>Recorded on the timeline, e.g. "Legacy status: Submitted".</summary>
        public string? Note { get; set; }
    }
}
