using Microsoft.EntityFrameworkCore;
using Platform.Application.DTOs;
using Platform.Application.Interfaces.Master;
using Platform.Workflow.Data;
using Platform.Workflow.Interfaces.Adapters;

namespace Platform.Infrastructure.Services.Workflow
{
    /// <summary>
    /// The workflow's jurisdictions for master lists: a user's mappings (utblWfUserJurisdictions), whose values are copies
    /// of master items (ExternalId = the item's id, the level's MasterCode = the list or fixed master).
    /// </summary>
    public class MasterJurisdictionSource : IMasterJurisdictionSource
    {
        private readonly WorkflowDbContext _db;
        private readonly IWorkflowDirectory _directory;

        public MasterJurisdictionSource(WorkflowDbContext db, IWorkflowDirectory directory)
        {
            _db = db;
            _directory = directory;
        }

        public async Task<MasterUserJurisdiction> ForUserAsync(string userId, CancellationToken cancellationToken = default)
        {
            var rows = await _db.utblWfUserJurisdictions.AsNoTracking()
                .Where(m => m.UserId == userId)
                .Select(m => new { m.ValueId, MasterCode = m.Value != null ? m.Value.Level.MasterCode : null, ExternalId = m.Value != null ? m.Value.ExternalId : null })
                .ToListAsync(cancellationToken);

            var result = new MasterUserJurisdiction { WholeState = rows.Any(r => r.ValueId == null) };
            foreach (var row in rows.Where(r => r.MasterCode != null))
            {
                if (!long.TryParse(row.ExternalId, out var itemId))
                    continue;
                if (!result.Items.TryGetValue(row.MasterCode!, out var ids))
                    result.Items[row.MasterCode!] = ids = new HashSet<long>();
                ids.Add(itemId);
            }
            return result;
        }

        public async Task<IReadOnlyCollection<string>> LevelCodesAsync(CancellationToken cancellationToken = default) =>
            await _db.utblWfJurisdictionLevels.AsNoTracking().Where(l => l.IsActive).Select(l => l.MasterCode).Distinct().ToListAsync(cancellationToken);

        public async Task<MasterListManagerUserDto?> FindUserAsync(string userId, CancellationToken cancellationToken = default)
        {
            var user = await _directory.GetUserAsync(userId, cancellationToken);
            return user == null ? null : new MasterListManagerUserDto { UserId = user.UserId, DisplayName = user.DisplayName, Email = user.Email };
        }
    }
}
