using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using ATOGRegistration.Workflow.Data;
using ATOGRegistration.Workflow.Interfaces;
using ATOGRegistration.Workflow.Models.Constants;
using ATOGRegistration.Workflow.Models.Dtos;
using ATOGRegistration.Workflow.Models.Dtos.Statuses;
using ATOGRegistration.Workflow.Models.Entities;
using ATOGRegistration.Workflow.Models.Enums;
using System.Text.RegularExpressions;

namespace ATOGRegistration.Workflow.Services
{
    public class WorkflowStatusCatalog : IWorkflowStatusCatalog
    {
        private const string CacheKey = "workflow:statuses";
        private static readonly TimeSpan CacheDuration = TimeSpan.FromMinutes(5);

        private readonly WorkflowDbContext _db;
        private readonly IMemoryCache _cache;

        public WorkflowStatusCatalog(WorkflowDbContext db, IMemoryCache cache)
        {
            _db = db;
            _cache = cache;
        }

        public async Task<IReadOnlyList<WorkflowStatusDto>> ListAsync(Guid? serviceId = null, bool activeOnly = false, CancellationToken cancellationToken = default)
        {
            var all = await LoadAsync(cancellationToken);
            return all
                .Where(s => serviceId == null || s.ServiceId == null || s.ServiceId == serviceId)
                .Where(s => !activeOnly || s.IsActive)
                .ToList();
        }

        public async Task<WorkflowResult<WorkflowStatusDto>> GetAsync(int id, CancellationToken cancellationToken = default)
        {
            var status = (await LoadAsync(cancellationToken)).FirstOrDefault(s => s.Id == id);
            return status == null
                ? WorkflowResult<WorkflowStatusDto>.Fail(WorkflowErrorCode.NotFound, "Status not found.")
                : WorkflowResult<WorkflowStatusDto>.Ok(status);
        }

        public async Task<WorkflowResult<WorkflowStatusDto>> SaveAsync(SaveWorkflowStatusRequest request, string? userId, CancellationToken cancellationToken = default)
        {
            var name = (request.Name ?? string.Empty).Trim();
            if (name.Length == 0)
                return Invalid("Name is required.");
            if (name.Length > 100)
                return Invalid("Name cannot be longer than 100 characters.");
            if (!WorkflowStatusDefaults.Colors.Contains(request.Color))
                return Invalid("Choose one of the listed colours.");

            utblWfStatus? entity = null;
            if (request.Id.HasValue)
            {
                entity = await _db.utblWfStatuses.FirstOrDefaultAsync(s => s.Id == request.Id.Value, cancellationToken);
                if (entity == null)
                    return WorkflowResult<WorkflowStatusDto>.Fail(WorkflowErrorCode.NotFound, "Status not found.");
            }

            // Built-in statuses are shared and stay tied to their workflow status
            var serviceId = entity?.IsSystem == true ? null : request.ServiceId;
            var category = entity?.IsSystem == true ? entity.Category : request.Category;

            if (!Enum.IsDefined(category))
                return Invalid("Choose the workflow status this status is shown for.");
            if (serviceId != null && !await _db.utblWfServices.AnyAsync(s => s.Id == serviceId, cancellationToken))
                return Invalid("The selected application type was not found.");
            if (await _db.utblWfStatuses.AnyAsync(s => s.Name == name && s.ServiceId == serviceId && s.Id != (request.Id ?? -1), cancellationToken))
                return Invalid(serviceId == null
                    ? $"A shared status named '{name}' already exists."
                    : $"This application type already has a status named '{name}'.");

            if (entity == null)
            {
                entity = new utblWfStatus { CreatedById = userId, CreatedOn = DateTime.UtcNow };
                _db.utblWfStatuses.Add(entity);
            }
            else if (!entity.IsSystem && (entity.Category != category || entity.ServiceId != serviceId))
            {
                // Moving a status in use would change what existing applications show
                if (await IsUsedAsync(entity.Id, cancellationToken))
                    return Invalid("This status is in use, so its workflow status and application type cannot be changed.");
            }

            if (entity.IsSystem && !request.IsActive)
                return Invalid("Built-in statuses cannot be deactivated. You can rename or recolour them.");

            entity.ServiceId = serviceId;
            entity.Category = category;
            entity.Name = name;
            entity.Color = request.Color;
            entity.SortOrder = request.SortOrder;
            entity.IsActive = entity.IsSystem || request.IsActive;
            if (entity.Id != 0)
            {
                entity.LastModifiedById = userId;
                entity.LastModifiedOn = DateTime.UtcNow;
            }

            await _db.SaveChangesAsync(cancellationToken);
            _cache.Remove(CacheKey);

            var saved = (await LoadAsync(cancellationToken)).First(s => s.Id == entity.Id);
            return WorkflowResult<WorkflowStatusDto>.Ok(saved, "Status saved.");
        }

        public async Task<WorkflowResult> DeleteAsync(int id, CancellationToken cancellationToken = default)
        {
            var entity = await _db.utblWfStatuses.FirstOrDefaultAsync(s => s.Id == id, cancellationToken);
            if (entity == null)
                return WorkflowResult.Fail(WorkflowErrorCode.NotFound, "Status not found.");
            if (entity.IsSystem)
                return WorkflowResult.Fail(WorkflowErrorCode.Validation, "Built-in statuses cannot be deleted. You can rename or recolour them.");
            if (await IsUsedAsync(id, cancellationToken))
                return WorkflowResult.Fail(WorkflowErrorCode.Validation,
                    "This status is used by applications or workflows. Deactivate it instead, or remove it from the workflows first.");

            _db.utblWfStatuses.Remove(entity);
            await _db.SaveChangesAsync(cancellationToken);
            _cache.Remove(CacheKey);
            return WorkflowResult.Ok("Status deleted.");
        }

        public async Task<WorkflowStatusDisplay> ResolveAsync(WfStatus status, int? customId, Guid? serviceId, CancellationToken cancellationToken = default)
        {
            var all = await LoadAsync(cancellationToken);
            var custom = customId == null ? null : all.FirstOrDefault(s => s.Id == customId
                && s.IsActive && s.Category == status && (s.ServiceId == null || s.ServiceId == serviceId));
            var shown = custom ?? all.FirstOrDefault(s => s.Id == (int)status);

            return shown == null
                ? new WorkflowStatusDisplay { Id = (int)status, Name = WorkflowStatusDefaults.Name(status), Color = WorkflowStatusDefaults.Color(status) }
                : new WorkflowStatusDisplay { Id = shown.Id, Name = shown.Name, Color = shown.Color };
        }

        public async Task<WorkflowStatusDisplay?> FindAsync(int id, CancellationToken cancellationToken = default)
        {
            var status = (await LoadAsync(cancellationToken)).FirstOrDefault(s => s.Id == id);
            return status == null ? null : new WorkflowStatusDisplay { Id = status.Id, Name = status.Name, Color = status.Color };
        }

        // ------------------------------------------------------------------ helpers

        private static WorkflowResult<WorkflowStatusDto> Invalid(string message) =>
            WorkflowResult<WorkflowStatusDto>.Fail(WorkflowErrorCode.Validation, message);

        /// <summary>Shown by an application, or chosen in any workflow version ("statusCode": id in its JSON).</summary>
        private async Task<bool> IsUsedAsync(int id, CancellationToken cancellationToken)
        {
            if (await _db.utblWfInstances.AnyAsync(i => i.StatusId == id, cancellationToken))
                return true;

            var pattern = new Regex($"\"statusCode\"\\s*:\\s*{id}(?![0-9])");
            var definitions = await _db.utblWfDefinitions.AsNoTracking()
                .Where(d => d.DefinitionJson.Contains("statusCode"))
                .Select(d => d.DefinitionJson)
                .ToListAsync(cancellationToken);
            return definitions.Any(json => pattern.IsMatch(json));
        }

        private async Task<IReadOnlyList<WorkflowStatusDto>> LoadAsync(CancellationToken cancellationToken)
        {
            if (_cache.TryGetValue(CacheKey, out IReadOnlyList<WorkflowStatusDto>? cached) && cached != null)
                return cached;

            var rows = await _db.utblWfStatuses.AsNoTracking()
                .Select(s => new { Status = s, ServiceName = s.Service != null ? s.Service.Name : null })
                .ToListAsync(cancellationToken);

            var result = rows
                .Select(r => new WorkflowStatusDto
                {
                    Id = r.Status.Id,
                    ServiceId = r.Status.ServiceId,
                    ServiceName = r.ServiceName,
                    Name = r.Status.Name,
                    Category = r.Status.Category,
                    CategoryName = WorkflowStatusDefaults.Name(r.Status.Category),
                    Color = r.Status.Color,
                    SortOrder = r.Status.SortOrder,
                    IsSystem = r.Status.IsSystem,
                    IsActive = r.Status.IsActive
                })
                .OrderBy(s => s.SortOrder).ThenBy(s => s.Name)
                .ToList();

            _cache.Set(CacheKey, (IReadOnlyList<WorkflowStatusDto>)result, CacheDuration);
            return result;
        }
    }
}
