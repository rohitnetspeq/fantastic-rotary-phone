using Microsoft.EntityFrameworkCore;
using ATOGRegistration.Workflow.Data;
using ATOGRegistration.Workflow.Models.Dtos;
using ATOGRegistration.Workflow.Models.Entities;

namespace ATOGRegistration.Workflow.Services
{
    /// <summary>
    /// Which workflow an application of a service follows: the district's override when there is one, otherwise the
    /// service's default. Used when starting, importing and migrating.
    /// </summary>
    internal static class ServiceWorkflowResolver
    {
        public static async Task<string> GetWorkflowCodeAsync(WorkflowDbContext db, utblWfService service, long? districtId, CancellationToken cancellationToken)
        {
            if (districtId == null)
                return service.WorkflowCode;

            var code = await db.utblWfServiceDistrictWorkflows.AsNoTracking()
                .Where(x => x.ServiceId == service.Id && x.DistrictID == districtId.Value)
                .Select(x => x.WorkflowCode)
                .FirstOrDefaultAsync(cancellationToken);
            return code ?? service.WorkflowCode;
        }

        public static async Task<Guid> GetPublishedDefinitionIdAsync(WorkflowDbContext db, string workflowCode, CancellationToken cancellationToken)
        {
            var definitionId = await db.utblWfDefinitions
                .Where(d => d.Code == workflowCode && d.IsLatestPublished)
                .Select(d => d.Id)
                .FirstOrDefaultAsync(cancellationToken);

            return definitionId != Guid.Empty
                ? definitionId
                : throw new WorkflowException(WorkflowErrorCode.InvalidState, $"Workflow '{workflowCode}' has no published version.");
        }

        /// <summary>The service's workflow codes: the default first, then the district overrides' distinct codes.</summary>
        public static async Task<IReadOnlyList<string>> GetWorkflowCodesAsync(WorkflowDbContext db, utblWfService service, CancellationToken cancellationToken)
        {
            var overrides = await db.utblWfServiceDistrictWorkflows.AsNoTracking()
                .Where(x => x.ServiceId == service.Id && x.WorkflowCode != service.WorkflowCode)
                .Select(x => x.WorkflowCode)
                .Distinct()
                .OrderBy(c => c)
                .ToListAsync(cancellationToken);
            return new[] { service.WorkflowCode }.Concat(overrides).ToList();
        }
    }
}
