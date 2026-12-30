using Microsoft.EntityFrameworkCore;
using ATOGRegistration.Infrastructure.Data;
using ATOGRegistration.Infrastructure.Services.Master;
using ATOGRegistration.Workflow.Interfaces.Adapters;
using ATOGRegistration.Workflow.Models.Dtos.Adapters;
using ATOGRegistration.Workflow.Models.Enums;

namespace ATOGRegistration.Infrastructure.Services.Workflow
{
    /// <summary>SDMIS districts, blocks and GPUs for the workflow's users screen.</summary>
    public class WorkflowZoneCatalog : IWorkflowZoneCatalog
    {
        private readonly ApplicationDbContext _dbContext;

        public WorkflowZoneCatalog(ApplicationDbContext dbContext)
        {
            _dbContext = dbContext;
        }

        public async Task<IReadOnlyList<LookupItem>> GetZonesAsync(WfZoneLevel level, long? parentId, CancellationToken cancellationToken = default)
        {
            return level switch
            {
                WfZoneLevel.District => await _dbContext.utblMstDistricts.AsNoTracking()
                    .Where(d => d.IsActive)
                    .OrderBy(d => d.DistrictName)
                    .Select(d => new LookupItem { Value = d.DistrictID.ToString(), Text = d.DistrictName })
                    .ToListAsync(cancellationToken),
                WfZoneLevel.Block => await _dbContext.utblMstBlocks.AsNoTracking()
                    .Where(b => b.IsActive && (parentId == null || b.DistrictID == parentId))
                    .OrderBy(b => b.BlockName)
                    .Select(b => new LookupItem { Value = b.BlockID.ToString(), Text = b.BlockName })
                    .ToListAsync(cancellationToken),
                WfZoneLevel.GPU => await _dbContext.utblMstGPUs.AsNoTracking()
                    .Where(g => g.IsActive && (parentId == null || g.BlockID == parentId))
                    .OrderBy(g => g.GPUName)
                    .Select(g => new LookupItem { Value = g.GPUID.ToString(), Text = g.GPUName })
                    .ToListAsync(cancellationToken),
                _ => Array.Empty<LookupItem>()
            };
        }

        public Task<string?> GetZoneNameAsync(WfZoneLevel level, long id, CancellationToken cancellationToken = default)
        {
            return level switch
            {
                WfZoneLevel.District => _dbContext.utblMstDistricts.Where(d => d.DistrictID == id).Select(d => (string?)d.DistrictName).FirstOrDefaultAsync(cancellationToken),
                WfZoneLevel.Block => _dbContext.utblMstBlocks.Where(b => b.BlockID == id).Select(b => (string?)b.BlockName).FirstOrDefaultAsync(cancellationToken),
                WfZoneLevel.GPU => _dbContext.utblMstGPUs.Where(g => g.GPUID == id).Select(g => (string?)g.GPUName).FirstOrDefaultAsync(cancellationToken),
                _ => Task.FromResult<string?>(null)
            };
        }
    }

    /// <summary>
    /// SDMIS's masters for the workflow's jurisdiction levels: districts › blocks › GPUs and every master list of Admin →
    /// Masters → Master lists (e.g. Forest Division › Range › Beat) — the same lists the forms take their choices from.
    /// </summary>
    public class WorkflowMasterCatalog : IWorkflowMasterCatalog
    {
        private readonly ApplicationDbContext _dbContext;

        public WorkflowMasterCatalog(ApplicationDbContext dbContext)
        {
            _dbContext = dbContext;
        }

        public async Task<IReadOnlyList<MasterListInfo>> GetListsAsync(CancellationToken cancellationToken = default)
        {
            // The fixed masters (District › Block › GPU, …), then the master lists: under a list or a fixed master
            var lists = await _dbContext.utblMstLists.AsNoTracking().Where(l => l.IsActive).ToListAsync(cancellationToken);
            // A built-in master is listed once, under the name it has on Masters → Master lists
            var result = FixedMasters.All.Select(m => new MasterListInfo
            {
                Code = m.Code, Name = lists.FirstOrDefault(l => l.BuiltIn == m.Code)?.Name ?? m.Name, ParentCode = m.ParentCode
            }).ToList();
            result.AddRange(lists.Where(l => l.BuiltIn == null).Select(l => new MasterListInfo
            {
                Code = l.Code,
                Name = l.Name,
                ParentCode = l.ParentMaster ?? lists.FirstOrDefault(p => p.ListID == l.ParentListID)?.Code
            }));
            return result;
        }

        public async Task<IReadOnlyList<MasterItemInfo>> GetItemsAsync(string listCode, CancellationToken cancellationToken = default)
        {
            if (FixedMasters.Find(listCode) is { } fixedMaster)
                return (await FixedMasters.ItemsAsync(_dbContext, fixedMaster.Code, cancellationToken: cancellationToken))
                    .Select(i => new MasterItemInfo { Id = i.Id.ToString(), Name = i.Name, ParentId = i.ParentId?.ToString(), IsActive = i.IsActive })
                    .ToList();

            // A list's items sit under an item of its parent list, or of the fixed master it sits under
            return await _dbContext.utblMstListItems.AsNoTracking()
                .Where(i => i.List.Code == listCode)
                .OrderBy(i => i.SortOrder).ThenBy(i => i.Name)
                .Select(i => new MasterItemInfo
                {
                    Id = i.ItemID.ToString(), Name = i.Name, Code = i.Code,
                    ParentId = i.ParentMasterItemID != null ? i.ParentMasterItemID.ToString()
                        : i.ParentItemID == null ? null : i.ParentItemID.ToString(),
                    IsActive = i.IsActive && i.List.IsActive, SortOrder = i.SortOrder, AttributesJson = i.AttributesJson
                })
                .ToListAsync(cancellationToken);
        }
    }
}
