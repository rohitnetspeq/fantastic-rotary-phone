using Microsoft.EntityFrameworkCore;
using ATOGRegistration.Workflow.Data;
using ATOGRegistration.Workflow.Interfaces;
using ATOGRegistration.Workflow.Models.Constants;
using ATOGRegistration.Workflow.Models.Dtos;
using ATOGRegistration.Workflow.Models.Dtos.Definitions;
using ATOGRegistration.Workflow.Models.Dtos.Graph;
using ATOGRegistration.Workflow.Models.Dtos.Runtime;
using ATOGRegistration.Workflow.Models.Entities;
using ATOGRegistration.Workflow.Models.Enums;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace ATOGRegistration.Workflow.Services
{
    public class WorkflowDefinitionService : IWorkflowDefinitionService
    {
        private static readonly Regex CodePattern = new("^[A-Za-z0-9_-]{2,50}$", RegexOptions.Compiled);

        private readonly WorkflowDbContext _db;
        private readonly WorkflowDefinitionValidator _validator;
        private readonly WorkflowNodeHandlerRegistry _handlers;

        public WorkflowDefinitionService(WorkflowDbContext db, WorkflowDefinitionValidator validator, WorkflowNodeHandlerRegistry handlers)
        {
            _db = db;
            _validator = validator;
            _handlers = handlers;
        }

        public async Task<IReadOnlyList<DefinitionSummaryDto>> ListAsync(CancellationToken cancellationToken = default)
        {
            var all = await SummaryQuery().ToListAsync(cancellationToken);
            var outdated = await _db.utblWfInstances
                .Where(i => !i.Definition.IsLatestPublished
                    && _db.utblWfDefinitions.Any(d => d.Code == i.Definition.Code && d.IsLatestPublished))
                .GroupBy(i => i.Definition.Code)
                .Select(g => new { Code = g.Key, Count = g.Count() })
                .ToDictionaryAsync(x => x.Code, x => x.Count, cancellationToken);

            return all
                .GroupBy(d => d.Code)
                .Select(g =>
                {
                    var latest = g.OrderByDescending(d => d.Version).First();
                    latest.IsInUse = g.Any(d => d.IsInUse);
                    latest.OutdatedInstances = outdated.GetValueOrDefault(g.Key);
                    return latest;
                })
                .OrderBy(d => d.Name)
                .ToList();
        }

        public async Task<IReadOnlyList<DefinitionSummaryDto>> GetVersionsAsync(string code, CancellationToken cancellationToken = default)
        {
            return await SummaryQuery()
                .Where(d => d.Code == code)
                .OrderByDescending(d => d.Version)
                .ToListAsync(cancellationToken);
        }

        public async Task<WorkflowResult<DefinitionDetailDto>> GetAsync(Guid id, CancellationToken cancellationToken = default)
        {
            var definition = await _db.utblWfDefinitions.AsNoTracking().FirstOrDefaultAsync(d => d.Id == id, cancellationToken);
            if (definition == null)
                return WorkflowResult<DefinitionDetailDto>.Fail(WorkflowErrorCode.NotFound, "Workflow not found.");

            var detail = ToDetail(definition);
            detail.IsInUse = await _db.utblWfInstances.AnyAsync(i => i.DefinitionId == id, cancellationToken);
            return WorkflowResult<DefinitionDetailDto>.Ok(detail);
        }

        public async Task<WorkflowResult<DefinitionDetailDto>> CreateAsync(CreateDefinitionRequest request, WorkflowActor actor, CancellationToken cancellationToken = default)
        {
            if (!CodePattern.IsMatch(request.Code ?? string.Empty))
                return WorkflowResult<DefinitionDetailDto>.Fail(WorkflowErrorCode.Validation, "Code must be 2-50 letters, digits, '-' or '_'.");
            if (string.IsNullOrWhiteSpace(request.Name))
                return WorkflowResult<DefinitionDetailDto>.Fail(WorkflowErrorCode.Validation, "Name is required.");
            if (await _db.utblWfDefinitions.AnyAsync(d => d.Code == request.Code, cancellationToken))
                return WorkflowResult<DefinitionDetailDto>.Fail(WorkflowErrorCode.Conflict, $"A workflow with code '{request.Code}' already exists.");

            var definitionJson = string.IsNullOrWhiteSpace(request.DefinitionJson) ? StarterGraph(request.Code!) : request.DefinitionJson;
            if (!TryParse(definitionJson, out var parseError))
                return WorkflowResult<DefinitionDetailDto>.Fail(WorkflowErrorCode.Validation, parseError);

            var definition = new utblWfDefinition
            {
                Code = request.Code!,
                Name = request.Name.Trim(),
                Description = request.Description,
                Version = 1,
                Status = WfDefinitionStatus.Draft,
                DefinitionJson = definitionJson,
                LayoutJson = request.LayoutJson,
                CreatedById = actor.UserId ?? string.Empty,
                CreatedOn = DateTime.UtcNow
            };
            _db.utblWfDefinitions.Add(definition);
            await _db.SaveChangesAsync(cancellationToken);

            return WorkflowResult<DefinitionDetailDto>.Ok(ToDetail(definition), "Workflow created.");
        }

        public async Task<WorkflowResult<DefinitionDetailDto>> SaveDraftAsync(Guid id, SaveDefinitionRequest request, WorkflowActor actor, CancellationToken cancellationToken = default)
        {
            var definition = await _db.utblWfDefinitions.FirstOrDefaultAsync(d => d.Id == id, cancellationToken);
            if (definition == null)
                return WorkflowResult<DefinitionDetailDto>.Fail(WorkflowErrorCode.NotFound, "Workflow not found.");
            if (definition.Status != WfDefinitionStatus.Draft)
                return WorkflowResult<DefinitionDetailDto>.Fail(WorkflowErrorCode.InvalidState, "Published versions cannot be edited. Create a new version instead.");
            if (string.IsNullOrWhiteSpace(request.Name))
                return WorkflowResult<DefinitionDetailDto>.Fail(WorkflowErrorCode.Validation, "Name is required.");
            if (!TryParse(request.DefinitionJson, out var parseError))
                return WorkflowResult<DefinitionDetailDto>.Fail(WorkflowErrorCode.Validation, parseError);

            if (!string.IsNullOrEmpty(request.RowVersion))
                _db.Entry(definition).Property(d => d.RowVersion).OriginalValue = Convert.FromBase64String(request.RowVersion);

            definition.Name = request.Name.Trim();
            definition.Description = request.Description;
            definition.DefinitionJson = request.DefinitionJson;
            definition.LayoutJson = request.LayoutJson;
            definition.LastModifiedById = actor.UserId;
            definition.LastModifiedOn = DateTime.UtcNow;

            try
            {
                await _db.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateConcurrencyException)
            {
                return WorkflowResult<DefinitionDetailDto>.Fail(WorkflowErrorCode.Conflict, "Someone else saved this workflow after you opened it. Reload to see their changes.");
            }

            return WorkflowResult<DefinitionDetailDto>.Ok(ToDetail(definition), "Draft saved.");
        }

        public async Task<WorkflowResult<DefinitionDetailDto>> CreateNewVersionAsync(string code, WorkflowActor actor, CancellationToken cancellationToken = default)
        {
            var versions = await _db.utblWfDefinitions
                .Where(d => d.Code == code)
                .OrderByDescending(d => d.Version)
                .ToListAsync(cancellationToken);

            if (versions.Count == 0)
                return WorkflowResult<DefinitionDetailDto>.Fail(WorkflowErrorCode.NotFound, "Workflow not found.");

            var existingDraft = versions.FirstOrDefault(d => d.Status == WfDefinitionStatus.Draft);
            if (existingDraft != null)
                return WorkflowResult<DefinitionDetailDto>.Ok(ToDetail(existingDraft), "A draft version already exists.");

            var latest = versions[0];
            var draft = new utblWfDefinition
            {
                Code = latest.Code,
                Name = latest.Name,
                Description = latest.Description,
                Version = latest.Version + 1,
                Status = WfDefinitionStatus.Draft,
                SchemaVersion = latest.SchemaVersion,
                DefinitionJson = latest.DefinitionJson,
                LayoutJson = latest.LayoutJson,
                CreatedById = actor.UserId ?? string.Empty,
                CreatedOn = DateTime.UtcNow
            };
            _db.utblWfDefinitions.Add(draft);
            await _db.SaveChangesAsync(cancellationToken);

            return WorkflowResult<DefinitionDetailDto>.Ok(ToDetail(draft), $"Version {draft.Version} created as a draft.");
        }

        public async Task<WorkflowResult<DefinitionDetailDto>> PublishAsync(Guid id, WorkflowActor actor, CancellationToken cancellationToken = default)
        {
            var definition = await _db.utblWfDefinitions.FirstOrDefaultAsync(d => d.Id == id, cancellationToken);
            if (definition == null)
                return WorkflowResult<DefinitionDetailDto>.Fail(WorkflowErrorCode.NotFound, "Workflow not found.");
            if (definition.Status != WfDefinitionStatus.Draft)
                return WorkflowResult<DefinitionDetailDto>.Fail(WorkflowErrorCode.InvalidState, "Only drafts can be published.");

            var validation = _validator.Validate(definition.DefinitionJson);
            if (!validation.IsValid)
            {
                var errors = validation.Issues.Where(i => i.Severity == ValidationSeverity.Error).Select(i => i.Message);
                return WorkflowResult<DefinitionDetailDto>.Fail(WorkflowErrorCode.Validation, "Fix these problems before publishing: " + string.Join(" ", errors));
            }

            await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken);

            // Clear the previous "latest" first so the filtered unique index never sees two
            var previous = await _db.utblWfDefinitions
                .Where(d => d.Code == definition.Code && d.IsLatestPublished)
                .ToListAsync(cancellationToken);
            foreach (var old in previous)
                old.IsLatestPublished = false;
            await _db.SaveChangesAsync(cancellationToken);

            definition.Status = WfDefinitionStatus.Published;
            definition.IsLatestPublished = true;
            definition.PublishedById = actor.UserId;
            definition.PublishedOn = DateTime.UtcNow;
            await _db.SaveChangesAsync(cancellationToken);

            await transaction.CommitAsync(cancellationToken);

            return WorkflowResult<DefinitionDetailDto>.Ok(ToDetail(definition),
                $"Version {definition.Version} published. New applications will use it; applications already in progress stay on their version.");
        }

        public async Task<WorkflowResult> DeleteVersionAsync(Guid id, CancellationToken cancellationToken = default)
        {
            var definition = await _db.utblWfDefinitions.FirstOrDefaultAsync(d => d.Id == id, cancellationToken);
            if (definition == null)
                return WorkflowResult.Fail(WorkflowErrorCode.NotFound, "Workflow not found.");

            var used = await _db.utblWfInstances.CountAsync(i => i.DefinitionId == id, cancellationToken);
            if (used > 0)
                return WorkflowResult.Fail(WorkflowErrorCode.InvalidState,
                    $"Version {definition.Version} cannot be deleted: {used} application(s) have used it.");

            var others = await _db.utblWfDefinitions
                .Where(d => d.Code == definition.Code && d.Id != id)
                .OrderByDescending(d => d.Version)
                .ToListAsync(cancellationToken);
            var fallback = definition.IsLatestPublished
                ? others.FirstOrDefault(d => d.Status == WfDefinitionStatus.Published)
                : null;

            // Never leave a service without a published version to start new applications on
            if (definition.IsLatestPublished && fallback == null)
            {
                var blocker = await ServiceBlockerAsync(definition.Code, cancellationToken);
                if (blocker != null)
                    return WorkflowResult.Fail(WorkflowErrorCode.InvalidState, blocker);
            }

            await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken);

            _db.utblWfDefinitions.Remove(definition);
            await _db.SaveChangesAsync(cancellationToken);

            // Removed first so the filtered unique index never sees two "latest" rows
            if (fallback != null)
            {
                fallback.IsLatestPublished = true;
                await _db.SaveChangesAsync(cancellationToken);
            }

            await transaction.CommitAsync(cancellationToken);

            return WorkflowResult.Ok(fallback != null
                ? $"Version {definition.Version} deleted. New applications will use version {fallback.Version}."
                : $"Version {definition.Version} deleted.");
        }

        public async Task<WorkflowResult> DeleteAsync(string code, CancellationToken cancellationToken = default)
        {
            var versions = await _db.utblWfDefinitions.Where(d => d.Code == code).ToListAsync(cancellationToken);
            if (versions.Count == 0)
                return WorkflowResult.Fail(WorkflowErrorCode.NotFound, "Workflow not found.");

            var used = await _db.utblWfInstances.CountAsync(i => i.Definition.Code == code, cancellationToken);
            if (used > 0)
                return WorkflowResult.Fail(WorkflowErrorCode.InvalidState,
                    $"This workflow cannot be deleted: {used} application(s) have used it.");

            var blocker = await ServiceBlockerAsync(code, cancellationToken);
            if (blocker != null)
                return WorkflowResult.Fail(WorkflowErrorCode.InvalidState, blocker);

            _db.utblWfDefinitions.RemoveRange(versions);
            await _db.SaveChangesAsync(cancellationToken);

            return WorkflowResult.Ok($"Workflow '{versions[0].Name}' deleted.");
        }

        public ValidationResultDto Validate(string definitionJson) => _validator.Validate(definitionJson);

        public IReadOnlyList<NodeDescriptor> GetNodeTypes() =>
            _handlers.All.Select(h => h.Describe()).OrderBy(d => d.Category).ThenBy(d => d.Label).ToList();

        // ------------------------------------------------------------------ helpers

        /// <summary>Why the workflow cannot lose its published version, or null when no service points at it.</summary>
        private async Task<string?> ServiceBlockerAsync(string code, CancellationToken cancellationToken)
        {
            var services = await _db.utblWfServices.AsNoTracking()
                .Where(s => s.WorkflowCode == code || s.DistrictWorkflows.Any(d => d.WorkflowCode == code))
                .Select(s => s.Name)
                .ToListAsync(cancellationToken);
            return services.Count == 0
                ? null
                : $"The application type(s) {string.Join(", ", services)} use this workflow (by default or for a district). Point them at another workflow first.";
        }

        private IQueryable<DefinitionSummaryDto> SummaryQuery() =>
            _db.utblWfDefinitions.AsNoTracking().Select(d => new DefinitionSummaryDto
            {
                Id = d.Id,
                Code = d.Code,
                Name = d.Name,
                Description = d.Description,
                Version = d.Version,
                Status = d.Status,
                IsLatestPublished = d.IsLatestPublished,
                CreatedOn = d.CreatedOn,
                LastModifiedOn = d.LastModifiedOn,
                PublishedOn = d.PublishedOn,
                IsInUse = d.Instances.Any()
            });

        private static DefinitionDetailDto ToDetail(utblWfDefinition d) => new()
        {
            Id = d.Id,
            Code = d.Code,
            Name = d.Name,
            Description = d.Description,
            Version = d.Version,
            Status = d.Status,
            IsLatestPublished = d.IsLatestPublished,
            CreatedOn = d.CreatedOn,
            LastModifiedOn = d.LastModifiedOn,
            PublishedOn = d.PublishedOn,
            DefinitionJson = d.DefinitionJson,
            LayoutJson = d.LayoutJson,
            RowVersion = Convert.ToBase64String(d.RowVersion)
        };

        private static bool TryParse(string? json, out string error)
        {
            error = string.Empty;
            try
            {
                if (WorkflowJson.Deserialize<WorkflowGraph>(json) != null)
                    return true;
                error = "The workflow is empty.";
            }
            catch (JsonException ex)
            {
                error = $"The workflow JSON is invalid: {ex.Message}";
            }
            return false;
        }

        /// <summary>A new workflow starts as Submitted → End(Approved) so the canvas is never empty.</summary>
        private static string StarterGraph(string code) => WorkflowJson.Serialize(new WorkflowGraph
        {
            Code = code,
            Nodes =
            {
                new WorkflowNode { Id = "trigger", Type = NodeTypes.ApplicationSubmitted, Name = "Application Submitted" },
                new WorkflowNode
                {
                    Id = "approved",
                    Type = NodeTypes.End,
                    Name = "Approved",
                    Params = JsonSerializer.SerializeToElement(new EndParams { Outcome = WfStatus.Approved }, WorkflowJson.Options)
                }
            },
            Connections = { new WorkflowConnection { From = "trigger", Output = OutputKeys.Next, To = "approved" } }
        });
    }
}
