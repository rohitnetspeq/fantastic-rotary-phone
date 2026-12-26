using Microsoft.EntityFrameworkCore;
using ATOGRegistration.Workflow.Data;
using ATOGRegistration.Workflow.Interfaces;
using ATOGRegistration.Workflow.Interfaces.Adapters;
using ATOGRegistration.Workflow.Models.Constants;
using ATOGRegistration.Workflow.Models.Dtos;
using ATOGRegistration.Workflow.Models.Dtos.Adapters;
using ATOGRegistration.Workflow.Models.Dtos.Definitions;
using ATOGRegistration.Workflow.Models.Dtos.Graph;
using ATOGRegistration.Workflow.Models.Dtos.Migration;
using ATOGRegistration.Workflow.Models.Dtos.Runtime;
using ATOGRegistration.Workflow.Models.Enums;

using ATOGRegistration.Workflow.Services.Directory;

namespace ATOGRegistration.Workflow.Services
{
    /// <summary>
    /// Moves a service's existing records (listed by the host's IWorkflowMigrationSource) onto its published workflow.
    /// Every legacy status is mapped to a step; a dry run reports problems; execution runs in small resumable batches.
    /// </summary>
    public class WorkflowMigrationService : IWorkflowMigrationService
    {
        private const int PageSize = 500;
        private const int MaxReportedIssues = 200;
        private const int MaxBatchSize = 500;

        private readonly WorkflowDbContext _db;
        private readonly IWorkflowEngine _engine;
        private readonly IWorkflowServiceCatalog _services;
        private readonly WorkflowDefinitionCache _definitions;
        private readonly IWorkflowSubjectProvider _subjects;
        private readonly PostingAwareDirectory _directory;
        private readonly IWorkflowMigrationSource? _source;

        public WorkflowMigrationService(
            WorkflowDbContext db,
            IWorkflowEngine engine,
            IWorkflowServiceCatalog services,
            WorkflowDefinitionCache definitions,
            IWorkflowSubjectProvider subjects,
            PostingAwareDirectory directory,
            IEnumerable<IWorkflowMigrationSource> sources)
        {
            _db = db;
            _engine = engine;
            _services = services;
            _definitions = definitions;
            _subjects = subjects;
            _directory = directory;
            _source = sources.LastOrDefault();
        }

        public async Task<WorkflowResult<MigrationOverviewDto>> GetOverviewAsync(Guid serviceId, string? workflowCode = null, CancellationToken cancellationToken = default)
        {
            try
            {
                var (service, workflow) = await LoadAsync(serviceId, workflowCode, cancellationToken);
                var definition = await _db.utblWfDefinitions.AsNoTracking()
                    .Where(d => d.Id == workflow.DefinitionId)
                    .Select(d => new { d.Name, d.Version })
                    .FirstAsync(cancellationToken);

                return WorkflowResult<MigrationOverviewDto>.Ok(new MigrationOverviewDto
                {
                    ServiceId = service.Id,
                    ServiceCode = service.Code,
                    ServiceName = service.Name,
                    UseWorkflowEngine = service.UseWorkflowEngine,
                    DefinitionId = workflow.DefinitionId,
                    WorkflowCode = workflow.Code,
                    WorkflowName = definition.Name,
                    WorkflowVersion = definition.Version,
                    AlreadyOnWorkflow = await _db.utblWfInstances.CountAsync(i => i.ServiceId == service.Id, cancellationToken),
                    Statuses = (await _source!.GetStatusesAsync(service, cancellationToken)).ToList(),
                    Targets = GetTargets(workflow),
                    Workflows = await GetWorkflowOptionsAsync(service, cancellationToken)
                });
            }
            catch (WorkflowException ex)
            {
                return WorkflowResult<MigrationOverviewDto>.Fail(ex.Code, ex.Message);
            }
        }

        public async Task<WorkflowResult<MigrationReport>> DryRunAsync(MigrationRequest request, CancellationToken cancellationToken = default)
        {
            try
            {
                var (service, workflow) = await LoadAsync(request.ServiceId, request.WorkflowCode, cancellationToken);
                var statuses = await _source!.GetStatusesAsync(service, cancellationToken);
                var report = new MigrationReport();
                var mappings = ValidateMappings(workflow, request.Mappings, report);

                var rows = statuses.ToDictionary(s => s.Value, s => new MigrationStatusRow
                {
                    Status = s.Value,
                    Label = s.Label,
                    Total = s.Count,
                    Target = DescribeTarget(workflow, mappings.GetValueOrDefault(s.Value))
                });
                report.Rows = rows.Values.ToList();

                var eligibleCounts = new Dictionary<string, int>();
                string? after = null;
                while (true)
                {
                    var page = await _source.GetRecordsAsync(service, new LegacyRecordQuery
                    {
                        Statuses = rows.Keys.ToList(),
                        AfterSubjectId = after,
                        Take = PageSize
                    }, cancellationToken);
                    if (page.Count == 0)
                        break;

                    var onWorkflow = await GetSubjectsOnWorkflowAsync(page, cancellationToken);
                    foreach (var record in page)
                    {
                        if (!rows.TryGetValue(record.Status, out var row))
                            continue;

                        if (onWorkflow.Contains(record.SubjectId))
                        {
                            row.AlreadyOnWorkflow++;
                            continue;
                        }

                        if (!await FollowsWorkflowAsync(service, workflow.Code, record.SubjectId, cancellationToken))
                        {
                            row.OtherWorkflow++;
                            continue;
                        }

                        if (!mappings.TryGetValue(record.Status, out var mapping) || mapping.Mode == MigrationModes.Skip)
                        {
                            row.Skipped++;
                            continue;
                        }

                        row.ToMigrate++;
                        foreach (var issue in await CheckRecordAsync(service, workflow, mapping, record, eligibleCounts, cancellationToken))
                        {
                            if (issue.Severity == MigrationIssueSeverity.Error) row.Errors++; else row.Warnings++;
                            AddIssue(report, issue);
                        }
                    }

                    after = page[^1].SubjectId;
                    if (page.Count < PageSize)
                        break;
                }

                report.ToMigrate = report.Rows.Sum(r => r.ToMigrate);
                report.CanExecute = report.ToMigrate > 0 && report.Issues.All(i => i.SubjectId != null || i.Severity != MigrationIssueSeverity.Error);
                return WorkflowResult<MigrationReport>.Ok(report);
            }
            catch (WorkflowException ex)
            {
                return WorkflowResult<MigrationReport>.Fail(ex.Code, ex.Message);
            }
        }

        public async Task<WorkflowResult<MigrationBatchResult>> ExecuteBatchAsync(MigrationRequest request, WorkflowActor actor, CancellationToken cancellationToken = default)
        {
            try
            {
                var (service, workflow) = await LoadAsync(request.ServiceId, request.WorkflowCode, cancellationToken);
                var mappingReport = new MigrationReport();
                var mappings = ValidateMappings(workflow, request.Mappings, mappingReport);
                if (mappingReport.ErrorCount > 0)
                    throw new WorkflowException(WorkflowErrorCode.Validation, mappingReport.Issues.First(i => i.Severity == MigrationIssueSeverity.Error).Message);

                var migrating = mappings.Values.Where(m => m.Mode != MigrationModes.Skip).ToList();
                if (migrating.Count == 0)
                    throw new WorkflowException(WorkflowErrorCode.Validation, "Map at least one status to a step.");

                var batchSize = Math.Clamp(request.BatchSize, 1, MaxBatchSize);
                var result = new MigrationBatchResult { NextAfterSubjectId = request.AfterSubjectId };

                while (result.Migrated + result.Failed < batchSize)
                {
                    var page = await _source!.GetRecordsAsync(service, new LegacyRecordQuery
                    {
                        Statuses = migrating.Select(m => m.Status).ToList(),
                        AfterSubjectId = result.NextAfterSubjectId,
                        Take = PageSize
                    }, cancellationToken);

                    if (page.Count == 0)
                    {
                        result.Done = true;
                        break;
                    }

                    var onWorkflow = await GetSubjectsOnWorkflowAsync(page, cancellationToken);
                    foreach (var record in page)
                    {
                        if (result.Migrated + result.Failed >= batchSize)
                            break;

                        result.NextAfterSubjectId = record.SubjectId;
                        if (onWorkflow.Contains(record.SubjectId))
                        {
                            result.AlreadyOnWorkflow++;
                            continue;
                        }

                        if (!await FollowsWorkflowAsync(service, workflow.Code, record.SubjectId, cancellationToken))
                        {
                            result.OtherWorkflow++;
                            continue;
                        }

                        var mapping = mappings[record.Status];
                        var imported = await _engine.ImportAsync(new ImportSubjectRequest
                        {
                            ServiceId = service.Id,
                            SubjectId = record.SubjectId,
                            Mode = mapping.Mode,
                            NodeId = mapping.NodeId!,
                            PreferredAssigneeId = mapping.KeepLastOfficer ? record.LastActorId : null,
                            WorkflowCode = workflow.Code,
                            Note = $"Legacy status: {record.Status}"
                        }, actor, cancellationToken);

                        if (imported.Success)
                        {
                            result.Migrated++;
                        }
                        else if (imported.ErrorCode == WorkflowErrorCode.Conflict)
                        {
                            result.AlreadyOnWorkflow++; // started meanwhile (e.g. resubmitted)
                        }
                        else
                        {
                            result.Failed++;
                            result.Errors.Add(new MigrationIssue
                            {
                                Severity = MigrationIssueSeverity.Error,
                                SubjectId = record.SubjectId,
                                SubjectNumber = record.SubjectNumber,
                                Status = record.Status,
                                Message = imported.Message ?? "The record could not be migrated."
                            });
                        }
                    }

                    if (page.Count < PageSize && result.NextAfterSubjectId == page[^1].SubjectId)
                    {
                        result.Done = true;
                        break;
                    }
                }

                return WorkflowResult<MigrationBatchResult>.Ok(result);
            }
            catch (WorkflowException ex)
            {
                return WorkflowResult<MigrationBatchResult>.Fail(ex.Code, ex.Message);
            }
        }

        // ------------------------------------------------------------------ helpers

        private async Task<(ServiceDto Service, CompiledWorkflow Workflow)> LoadAsync(Guid serviceId, string? workflowCode, CancellationToken cancellationToken)
        {
            if (_source == null)
                throw new WorkflowException(WorkflowErrorCode.InvalidState, "This application does not list its existing records for migration.");

            var result = await _services.GetAsync(serviceId, cancellationToken);
            if (!result.Success)
                throw new WorkflowException(result.ErrorCode, result.Message ?? "Application type not found.");

            var service = result.Data!;
            var code = string.IsNullOrWhiteSpace(workflowCode) ? service.WorkflowCode : workflowCode.Trim();
            if (!string.Equals(code, service.WorkflowCode, StringComparison.OrdinalIgnoreCase)
                && !service.DistrictWorkflows.Any(d => string.Equals(d.WorkflowCode, code, StringComparison.OrdinalIgnoreCase)))
                throw new WorkflowException(WorkflowErrorCode.Validation, $"'{service.Name}' does not use workflow '{code}'.");

            var definitionId = await _db.utblWfDefinitions.AsNoTracking()
                .Where(d => d.Code == code && d.IsLatestPublished)
                .Select(d => d.Id)
                .FirstOrDefaultAsync(cancellationToken);
            if (definitionId == Guid.Empty)
                throw new WorkflowException(WorkflowErrorCode.InvalidState, $"Publish workflow '{code}' before migrating records.");

            return (service, await _definitions.GetAsync(definitionId, cancellationToken));
        }

        /// <summary>Whether the record's district follows this workflow (always, when the service has no district overrides).</summary>
        private async Task<bool> FollowsWorkflowAsync(ServiceDto service, string workflowCode, string subjectId, CancellationToken cancellationToken)
        {
            if (service.DistrictWorkflows.Count == 0)
                return true;

            var subject = await _subjects.GetSubjectAsync(subjectId, cancellationToken);
            if (subject == null)
                return true; // reported by the record check / the import itself

            var zone = await _directory.Jurisdictions.ResolveZoneAsync(subject,
                await _directory.Jurisdictions.RoutingMapAsync(service.FormId, service.RoutingMapJson, cancellationToken), cancellationToken);
            var districtId = zone.DistrictID;
            var code = service.DistrictWorkflows.FirstOrDefault(d => d.DistrictID == districtId)?.WorkflowCode ?? service.WorkflowCode;
            return string.Equals(code, workflowCode, StringComparison.OrdinalIgnoreCase);
        }

        private async Task<List<MigrationWorkflowOption>> GetWorkflowOptionsAsync(ServiceDto service, CancellationToken cancellationToken)
        {
            var codes = new[] { service.WorkflowCode }
                .Concat(service.DistrictWorkflows.Select(d => d.WorkflowCode))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
            var definitions = await _db.utblWfDefinitions.AsNoTracking()
                .Where(d => codes.Contains(d.Code))
                .Select(d => new { d.Code, d.Name, d.Version })
                .ToListAsync(cancellationToken);

            return codes.Select(code => new MigrationWorkflowOption
            {
                Code = code,
                Name = definitions.Where(d => string.Equals(d.Code, code, StringComparison.OrdinalIgnoreCase))
                    .OrderByDescending(d => d.Version).Select(d => d.Name).FirstOrDefault() ?? code,
                IsDefault = string.Equals(code, service.WorkflowCode, StringComparison.OrdinalIgnoreCase),
                DistrictIds = service.DistrictWorkflows
                    .Where(d => string.Equals(d.WorkflowCode, code, StringComparison.OrdinalIgnoreCase))
                    .Select(d => d.DistrictID)
                    .ToList()
            }).ToList();
        }

        // ------------------------------------------------------------------ version upgrade

        public async Task<WorkflowResult<VersionUpgradeOverviewDto>> GetUpgradeOverviewAsync(string code, CancellationToken cancellationToken = default)
        {
            try
            {
                var target = await LatestPublishedAsync(code, cancellationToken);
                var groups = await OutdatedGroupsAsync(target, cancellationToken);
                var name = await _db.utblWfDefinitions.AsNoTracking()
                    .Where(d => d.Id == target.DefinitionId).Select(d => d.Name).FirstAsync(cancellationToken);

                return WorkflowResult<VersionUpgradeOverviewDto>.Ok(new VersionUpgradeOverviewDto
                {
                    Code = code,
                    Name = name,
                    TargetDefinitionId = target.DefinitionId,
                    TargetVersion = target.Version,
                    Total = groups.Sum(g => g.Count),
                    Groups = groups,
                    Targets = GetTargets(target)
                });
            }
            catch (WorkflowException ex)
            {
                return WorkflowResult<VersionUpgradeOverviewDto>.Fail(ex.Code, ex.Message);
            }
        }

        public async Task<WorkflowResult<VersionUpgradeResult>> UpgradeBatchAsync(VersionUpgradeRequest request, WorkflowActor actor, CancellationToken cancellationToken = default)
        {
            try
            {
                var target = await LatestPublishedAsync(request.Code, cancellationToken);
                var groups = await OutdatedGroupsAsync(target, cancellationToken);
                var result = new VersionUpgradeResult();

                // Every group needs a valid target before anything moves
                var targets = new Dictionary<(Guid, string, bool), string>();
                foreach (var group in groups)
                {
                    var label = $"v{group.FromVersion} · {group.NodeName}{(group.IsFinished ? " (finished)" : string.Empty)}";
                    var mapping = request.Mappings.FirstOrDefault(m => m.FromDefinitionId == group.FromDefinitionId
                        && m.NodeId == group.NodeId && m.IsFinished == group.IsFinished);
                    var node = target.FindNode(mapping?.TargetNodeId);
                    var error = node == null
                        ? $"{label}: choose a step in version {target.Version}."
                        : WorkflowEngine.CheckUpgradeTarget(node, group.IsFinished) is { } issue ? $"{label}: {issue}" : null;

                    if (error != null)
                        result.Issues.Add(error);
                    else
                        targets[(group.FromDefinitionId, group.NodeId, group.IsFinished)] = node!.Id;
                }

                if (result.Issues.Count > 0)
                    return WorkflowResult<VersionUpgradeResult>.Fail(WorkflowErrorCode.Validation, string.Join(" ", result.Issues));

                var batchSize = Math.Clamp(request.BatchSize, 0, MaxBatchSize);
                if (batchSize > 0)
                {
                    var batch = await OutdatedInstances(target)
                        .OrderBy(i => i.Id)
                        .Select(i => new { i.Id, i.DefinitionId, i.CurrentNodeId, Finished = i.CompletedOn != null, i.SubjectNumber })
                        .Take(batchSize)
                        .ToListAsync(cancellationToken);

                    foreach (var instance in batch)
                    {
                        var moved = await _engine.UpgradeVersionAsync(new UpgradeInstanceRequest
                        {
                            InstanceId = instance.Id,
                            TargetDefinitionId = target.DefinitionId,
                            TargetNodeId = targets[(instance.DefinitionId, instance.CurrentNodeId, instance.Finished)]
                        }, actor, cancellationToken);

                        if (moved.Success)
                        {
                            result.Upgraded++;
                        }
                        else
                        {
                            result.Failed++;
                            if (result.Issues.Count < MaxReportedIssues)
                                result.Issues.Add($"{instance.SubjectNumber ?? instance.Id.ToString()}: {moved.Message}");
                        }
                    }
                }

                result.Remaining = await OutdatedInstances(target).CountAsync(cancellationToken);
                return WorkflowResult<VersionUpgradeResult>.Ok(result);
            }
            catch (WorkflowException ex)
            {
                return WorkflowResult<VersionUpgradeResult>.Fail(ex.Code, ex.Message);
            }
        }

        private async Task<CompiledWorkflow> LatestPublishedAsync(string code, CancellationToken cancellationToken)
        {
            var id = await _db.utblWfDefinitions.AsNoTracking()
                .Where(d => d.Code == code && d.IsLatestPublished)
                .Select(d => (Guid?)d.Id)
                .FirstOrDefaultAsync(cancellationToken)
                ?? throw new WorkflowException(WorkflowErrorCode.NotFound, "This workflow has no published version to move applications to.");
            return await _definitions.GetAsync(id, cancellationToken);
        }

        /// <summary>Instances of the workflow that are not on the target version (failed moves stay and can be retried).</summary>
        private IQueryable<Models.Entities.utblWfInstance> OutdatedInstances(CompiledWorkflow target) =>
            _db.utblWfInstances.Where(i => i.Definition.Code == target.Code && i.DefinitionId != target.DefinitionId);

        private async Task<List<VersionUpgradeGroupDto>> OutdatedGroupsAsync(CompiledWorkflow target, CancellationToken cancellationToken)
        {
            var rows = await OutdatedInstances(target)
                .GroupBy(i => new { i.DefinitionId, i.Definition.Version, i.CurrentNodeId, Finished = i.CompletedOn != null, i.Status })
                .Select(g => new { g.Key.DefinitionId, g.Key.Version, g.Key.CurrentNodeId, g.Key.Finished, g.Key.Status, Count = g.Count() })
                .ToListAsync(cancellationToken);

            var groups = new List<VersionUpgradeGroupDto>();
            foreach (var row in rows.GroupBy(r => new { r.DefinitionId, r.Version, r.CurrentNodeId, r.Finished }))
            {
                var from = await _definitions.GetAsync(row.Key.DefinitionId, cancellationToken);
                var node = from.FindNode(row.Key.CurrentNodeId);
                var same = target.FindNode(row.Key.CurrentNodeId);
                groups.Add(new VersionUpgradeGroupDto
                {
                    FromDefinitionId = row.Key.DefinitionId,
                    FromVersion = row.Key.Version,
                    NodeId = row.Key.CurrentNodeId,
                    NodeName = node?.Name ?? row.Key.CurrentNodeId,
                    NodeType = node?.Type ?? string.Empty,
                    IsFinished = row.Key.Finished,
                    Status = row.OrderByDescending(r => r.Count).First().Status,
                    Count = row.Sum(r => r.Count),
                    SuggestedNodeId = same != null && WorkflowEngine.CheckUpgradeTarget(same, row.Key.Finished) == null ? same.Id : null
                });
            }
            return groups.OrderBy(g => g.FromVersion).ThenBy(g => g.IsFinished).ThenBy(g => g.NodeName).ToList();
        }

        private static List<MigrationTargetOption> GetTargets(CompiledWorkflow workflow) =>
            workflow.Graph.Nodes
                .Where(n => WorkflowEngine.CheckImportTarget(n, MigrationModes.Place) == null)
                .Select(n => new MigrationTargetOption
                {
                    NodeId = n.Id,
                    Name = n.Name,
                    Type = n.Type,
                    Outcome = n.Type == NodeTypes.End ? WorkflowJson.ReadParams<EndParams>(n.Params).Outcome : null,
                    CanReceiveResubmission = WorkflowEngine.CheckImportTarget(n, MigrationModes.Applicant) == null
                })
                .ToList();

        /// <summary>Usable mappings by status; problems with the mapping itself are added to the report without a subject.</summary>
        private static Dictionary<string, MigrationMapping> ValidateMappings(CompiledWorkflow workflow, IEnumerable<MigrationMapping> mappings, MigrationReport report)
        {
            var valid = new Dictionary<string, MigrationMapping>();
            foreach (var mapping in mappings.Where(m => !string.IsNullOrEmpty(m.Status)))
            {
                if (mapping.Mode == MigrationModes.Skip)
                {
                    valid[mapping.Status] = mapping;
                    continue;
                }

                var node = workflow.FindNode(mapping.NodeId);
                var error = node == null
                    ? $"Status '{mapping.Status}': choose a step."
                    : WorkflowEngine.CheckImportTarget(node, mapping.Mode);

                if (error == null && node!.Type is NodeTypes.Review or NodeTypes.GenerateDocument
                    && ReadAssignment(node).By == AssignBy.PreviousActor)
                {
                    error = $"'{node.Name}' is assigned to the previous officer of another step, which migrated records do not have. Choose another step or change the assignment.";
                }

                if (error != null)
                    AddIssue(report, new MigrationIssue { Severity = MigrationIssueSeverity.Error, Status = mapping.Status, Message = error });
                else
                    valid[mapping.Status] = mapping;
            }
            return valid;
        }

        private async Task<List<MigrationIssue>> CheckRecordAsync(ServiceDto service, CompiledWorkflow workflow, MigrationMapping mapping,
            LegacyRecord record, Dictionary<string, int> eligibleCounts, CancellationToken cancellationToken)
        {
            var issues = new List<MigrationIssue>();
            void Add(MigrationIssueSeverity severity, string message) => issues.Add(new MigrationIssue
            {
                Severity = severity,
                SubjectId = record.SubjectId,
                SubjectNumber = record.SubjectNumber,
                Status = record.Status,
                Message = message
            });

            var subject = await _subjects.GetSubjectAsync(record.SubjectId, cancellationToken);
            if (subject == null)
            {
                Add(MigrationIssueSeverity.Error, "The application could not be loaded.");
                return issues;
            }

            var node = workflow.GetNode(mapping.NodeId!);
            if (string.IsNullOrEmpty(subject.ApplicantUserId) && (mapping.Mode == MigrationModes.Applicant || node.Type == NodeTypes.ApplicantAction
                || (node.Type == NodeTypes.WaitForEvent && WorkflowJson.ReadParams<WaitForEventParams>(node.Params).ApplicantActs)))
                Add(MigrationIssueSeverity.Error, "The application has no applicant user.");

            if (mapping.Mode == MigrationModes.Place && node.Type is NodeTypes.Review or NodeTypes.GenerateDocument)
            {
                var assign = ReadAssignment(node);
                if (assign.By == AssignBy.User)
                    return issues;

                var jurisdictions = _directory.Jurisdictions;
                var zone = await jurisdictions.ResolveZoneAsync(subject,
                    await jurisdictions.RoutingMapAsync(service.FormId, service.RoutingMapJson, cancellationToken), cancellationToken);
                var rule = await jurisdictions.AtLevelAsync(new AssignmentRule
                {
                    Roles = assign.Roles,
                    PermissionKey = string.IsNullOrWhiteSpace(assign.Permission) ? null : assign.Permission,
                    ZoneLevel = assign.ZoneLevel
                }, assign.JurisdictionLevel, cancellationToken);

                // The step's level (any master list, or the zone level of older workflows) and the application's value there
                var levelName = assign.JurisdictionLevel ?? assign.ZoneLevel.ToString();
                long? valueId = null;
                if (await jurisdictions.LevelIdAsync(rule, cancellationToken) is { } levelId)
                {
                    valueId = levelId > 0 ? await jurisdictions.ValueAtAsync(zone, levelId, cancellationToken) : null;
                    if (valueId == null && (rule.JurisdictionLevelId != null || zone.IdAt(assign.ZoneLevel) == null))
                    {
                        Add(MigrationIssueSeverity.Warning, $"No {levelName} on the application, so no officer will match '{node.Name}'; it will wait in the pool.");
                        return issues;
                    }
                }

                var key = $"{node.Id}|{valueId?.ToString() ?? zone.IdAt(assign.ZoneLevel)?.ToString()}";
                if (!eligibleCounts.TryGetValue(key, out var count))
                {
                    count = (await _directory.FindEligibleUsersAsync(rule, zone, cancellationToken)).Count;
                    eligibleCounts[key] = count;
                }

                if (count == 0)
                    Add(MigrationIssueSeverity.Warning, $"No officer is currently eligible for '{node.Name}' in this {levelName}; it will wait in the pool.");
            }

            return issues;
        }

        private static AssignmentParams ReadAssignment(WorkflowNode node) => node.Type == NodeTypes.GenerateDocument
            ? WorkflowJson.ReadParams<GenerateDocumentParams>(node.Params).Assign
            : WorkflowJson.ReadParams<ReviewParams>(node.Params).Assign;

        private static string DescribeTarget(CompiledWorkflow workflow, MigrationMapping? mapping)
        {
            if (mapping == null || mapping.Mode == MigrationModes.Skip)
                return "Stays on the current process";

            var name = workflow.FindNode(mapping.NodeId)?.Name ?? mapping.NodeId;
            return mapping.Mode == MigrationModes.Applicant
                ? $"Returned to applicant, resubmits to {name}"
                : name ?? string.Empty;
        }

        private async Task<HashSet<string>> GetSubjectsOnWorkflowAsync(IReadOnlyList<LegacyRecord> page, CancellationToken cancellationToken)
        {
            var ids = page.Select(r => r.SubjectId).ToList();
            var existing = await _db.utblWfInstances.AsNoTracking()
                .Where(i => ids.Contains(i.SubjectId))
                .Select(i => i.SubjectId)
                .Distinct()
                .ToListAsync(cancellationToken);
            return existing.ToHashSet();
        }

        private static void AddIssue(MigrationReport report, MigrationIssue issue)
        {
            if (issue.Severity == MigrationIssueSeverity.Error) report.ErrorCount++; else report.WarningCount++;
            if (report.Issues.Count < MaxReportedIssues)
                report.Issues.Add(issue);
        }
    }
}
