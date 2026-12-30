using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using ATOGRegistration.Workflow.Data;
using ATOGRegistration.Workflow.Models.Dtos;
using ATOGRegistration.Workflow.Models.Dtos.Graph;
using ATOGRegistration.Workflow.Models.Enums;

namespace ATOGRegistration.Workflow.Services
{
    /// <summary>Parsed workflow graphs by definition id. Published versions are immutable, so they are cached.</summary>
    public class WorkflowDefinitionCache
    {
        private static readonly TimeSpan SlidingExpiration = TimeSpan.FromHours(1);

        private readonly WorkflowDbContext _dbContext;
        private readonly IMemoryCache _cache;

        public WorkflowDefinitionCache(WorkflowDbContext dbContext, IMemoryCache cache)
        {
            _dbContext = dbContext;
            _cache = cache;
        }

        public async Task<CompiledWorkflow> GetAsync(Guid definitionId, CancellationToken cancellationToken = default)
        {
            var key = $"sdmis-workflow:definition:{definitionId}";
            if (_cache.TryGetValue(key, out CompiledWorkflow? cached) && cached != null)
                return cached;

            var definition = await _dbContext.utblWfDefinitions
                .AsNoTracking()
                .Where(d => d.Id == definitionId)
                .Select(d => new { d.Id, d.Code, d.Version, d.Status, d.DefinitionJson })
                .FirstOrDefaultAsync(cancellationToken)
                ?? throw new WorkflowException(WorkflowErrorCode.NotFound, "Workflow definition not found.");

            var graph = WorkflowJson.Deserialize<WorkflowGraph>(definition.DefinitionJson)
                ?? throw new WorkflowException(WorkflowErrorCode.InvalidState, $"Workflow {definition.Code} v{definition.Version} is empty.");

            var compiled = new CompiledWorkflow(definition.Id, definition.Code, definition.Version, graph);

            if (definition.Status != WfDefinitionStatus.Draft)
                _cache.Set(key, compiled, new MemoryCacheEntryOptions { SlidingExpiration = SlidingExpiration });

            return compiled;
        }
    }
}
