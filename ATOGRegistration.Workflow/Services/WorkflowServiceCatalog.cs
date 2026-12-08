using Microsoft.EntityFrameworkCore;
using ATOGRegistration.Workflow.Data;
using ATOGRegistration.Workflow.Interfaces;
using ATOGRegistration.Workflow.Models.Constants;
using ATOGRegistration.Workflow.Models.Dtos;
using ATOGRegistration.Workflow.Models.Dtos.Definitions;
using ATOGRegistration.Workflow.Models.Dtos.Runtime;
using ATOGRegistration.Workflow.Models.Entities;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace ATOGRegistration.Workflow.Services
{
    public class WorkflowServiceCatalog : IWorkflowServiceCatalog
    {
        private static readonly Regex CodePattern = new("^[A-Za-z0-9_-]{2,50}$", RegexOptions.Compiled);

        private readonly WorkflowDbContext _db;

        public WorkflowServiceCatalog(WorkflowDbContext db)
        {
            _db = db;
        }

        public async Task<IReadOnlyList<ServiceDto>> ListAsync(CancellationToken cancellationToken = default)
        {
            var services = await _db.utblWfServices
                .AsNoTracking()
                .Include(s => s.DistrictWorkflows)
                .OrderBy(s => s.Name)
                .ToListAsync(cancellationToken);
            return services.Select(ToDto).ToList();
        }

        public async Task<WorkflowResult<ServiceDto>> GetAsync(Guid id, CancellationToken cancellationToken = default)
        {
            var service = await _db.utblWfServices.AsNoTracking().Include(s => s.DistrictWorkflows).FirstOrDefaultAsync(s => s.Id == id, cancellationToken);
            return service == null
                ? WorkflowResult<ServiceDto>.Fail(WorkflowErrorCode.NotFound, "Application type not found.")
                : WorkflowResult<ServiceDto>.Ok(ToDto(service));
        }

        public async Task<ServiceDto?> FindForFormAsync(string? formId, CancellationToken cancellationToken = default)
        {
            var services = await _db.utblWfServices
                .AsNoTracking()
                .Include(s => s.DistrictWorkflows)
                .Where(s => s.IsActive && (s.FormId == formId || s.FormId == null))
                .ToListAsync(cancellationToken);

            var service = services.FirstOrDefault(s => s.FormId != null && s.FormId == formId)
                ?? services.FirstOrDefault(s => s.FormId == null);

            return service == null ? null : ToDto(service);
        }

        public async Task<WorkflowResult<ServiceDto>> CreateAsync(SaveServiceRequest request, WorkflowActor actor, CancellationToken cancellationToken = default)
        {
            var error = await ValidateAsync(request, null, cancellationToken);
            if (error != null)
                return WorkflowResult<ServiceDto>.Fail(WorkflowErrorCode.Validation, error);

            var service = new utblWfService
            {
                CreatedById = actor.UserId ?? string.Empty,
                CreatedOn = DateTime.UtcNow
            };
            Apply(service, request, actor);
            _db.utblWfServices.Add(service);
            await _db.SaveChangesAsync(cancellationToken);

            return WorkflowResult<ServiceDto>.Ok(ToDto(service), "Application type created.");
        }

        public async Task<WorkflowResult<ServiceDto>> UpdateAsync(Guid id, SaveServiceRequest request, WorkflowActor actor, CancellationToken cancellationToken = default)
        {
            var service = await _db.utblWfServices.Include(s => s.DistrictWorkflows).FirstOrDefaultAsync(s => s.Id == id, cancellationToken);
            if (service == null)
                return WorkflowResult<ServiceDto>.Fail(WorkflowErrorCode.NotFound, "Application type not found.");

            var error = await ValidateAsync(request, id, cancellationToken);
            if (error != null)
                return WorkflowResult<ServiceDto>.Fail(WorkflowErrorCode.Validation, error);

            Apply(service, request, actor);
            service.LastModifiedById = actor.UserId;
            service.LastModifiedOn = DateTime.UtcNow;
            await _db.SaveChangesAsync(cancellationToken);

            return WorkflowResult<ServiceDto>.Ok(ToDto(service), "Application type updated.");
        }

        private async Task<string?> ValidateAsync(SaveServiceRequest request, Guid? id, CancellationToken cancellationToken)
        {
            if (!CodePattern.IsMatch(request.Code ?? string.Empty))
                return "Code must be 2-50 letters, digits, '-' or '_'.";
            if (string.IsNullOrWhiteSpace(request.Name))
                return "Name is required.";
            if (string.IsNullOrWhiteSpace(request.WorkflowCode))
                return "Select the workflow this application type uses.";
            if (!Enum.IsDefined(request.ApplicantType))
                return "Choose who applies: officials, citizens or both.";
            if (await _db.utblWfServices.AnyAsync(s => s.Code == request.Code && s.Id != id, cancellationToken))
                return $"An application type with code '{request.Code}' already exists.";
            if (!await _db.utblWfDefinitions.AnyAsync(d => d.Code == request.WorkflowCode, cancellationToken))
                return $"Workflow '{request.WorkflowCode}' does not exist.";

            if (!JurisdictionChangeModes.IsKnown(request.OnJurisdictionChange)
                || request.DistrictWorkflows?.Any(d => !JurisdictionChangeModes.IsKnown(d.OnJurisdictionChange)) == true)
                return "When a district changes, choose keep (stay in the current workflow) or switch (move to the new district's workflow).";

            if (request.DistrictWorkflows != null)
            {
                if (request.DistrictWorkflows.Any(d => d.DistrictID <= 0 || string.IsNullOrWhiteSpace(d.WorkflowCode)))
                    return "Choose a district and a workflow on every district row.";
                if (request.DistrictWorkflows.GroupBy(d => d.DistrictID).Any(g => g.Count() > 1))
                    return "Each district can follow only one workflow.";

                var codes = request.DistrictWorkflows.Select(d => d.WorkflowCode.Trim()).Distinct().ToList();
                var existing = await _db.utblWfDefinitions.Where(d => codes.Contains(d.Code)).Select(d => d.Code).Distinct().ToListAsync(cancellationToken);
                var missing = codes.FirstOrDefault(c => !existing.Contains(c, StringComparer.OrdinalIgnoreCase));
                if (missing != null)
                    return $"Workflow '{missing}' does not exist.";
            }

            if (!string.IsNullOrWhiteSpace(request.RoutingMapJson))
            {
                try
                {
                    JsonDocument.Parse(request.RoutingMapJson).Dispose();
                }
                catch (JsonException)
                {
                    return "The routing map must be valid JSON, e.g. {\"district\":\"data.district\"}.";
                }
            }

            return null;
        }

        private static void Apply(utblWfService service, SaveServiceRequest request, WorkflowActor actor)
        {
            service.Code = request.Code.Trim();
            service.Name = request.Name.Trim();
            service.Description = request.Description;
            service.FormId = string.IsNullOrWhiteSpace(request.FormId) ? null : request.FormId;
            service.WorkflowCode = request.WorkflowCode.Trim();
            service.ApplicantType = request.ApplicantType;
            service.RoutingMapJson = string.IsNullOrWhiteSpace(request.RoutingMapJson) ? null : request.RoutingMapJson;
            service.UseWorkflowEngine = request.UseWorkflowEngine;
            service.IsActive = request.IsActive;
            service.OnJurisdictionChange = request.OnJurisdictionChange;

            if (request.DistrictWorkflows == null)
                return;

            // Overrides equal to the default are dropped: the default already covers them
            var wanted = request.DistrictWorkflows
                .Where(d => !string.Equals(d.WorkflowCode.Trim(), service.WorkflowCode, StringComparison.OrdinalIgnoreCase))
                .ToDictionary(d => d.DistrictID, d => (Code: d.WorkflowCode.Trim(), d.OnJurisdictionChange));

            foreach (var row in service.DistrictWorkflows.Where(r => !wanted.ContainsKey(r.DistrictID)).ToList())
                service.DistrictWorkflows.Remove(row);

            foreach (var (districtId, (code, onChange)) in wanted)
            {
                var row = service.DistrictWorkflows.FirstOrDefault(r => r.DistrictID == districtId);
                if (row == null)
                    service.DistrictWorkflows.Add(new utblWfServiceDistrictWorkflow
                    {
                        DistrictID = districtId,
                        WorkflowCode = code,
                        OnJurisdictionChange = onChange,
                        CreatedById = actor.UserId ?? string.Empty,
                        CreatedOn = DateTime.UtcNow
                    });
                else
                {
                    row.WorkflowCode = code;
                    row.OnJurisdictionChange = onChange;
                }
            }
        }

        private static ServiceDto ToDto(utblWfService s) => new()
        {
            Id = s.Id,
            Code = s.Code,
            Name = s.Name,
            Description = s.Description,
            FormId = s.FormId,
            WorkflowCode = s.WorkflowCode,
            ApplicantType = s.ApplicantType,
            RoutingMapJson = s.RoutingMapJson,
            UseWorkflowEngine = s.UseWorkflowEngine,
            IsActive = s.IsActive,
            OnJurisdictionChange = s.OnJurisdictionChange,
            DistrictWorkflows = s.DistrictWorkflows
                .OrderBy(d => d.DistrictID)
                .Select(d => new ServiceDistrictWorkflowDto { DistrictID = d.DistrictID, WorkflowCode = d.WorkflowCode, OnJurisdictionChange = d.OnJurisdictionChange })
                .ToList()
        };
    }
}
