using Microsoft.EntityFrameworkCore;
using ATOGRegistration.Workflow.Data;
using ATOGRegistration.Workflow.Interfaces;
using ATOGRegistration.Workflow.Interfaces.Adapters;
using ATOGRegistration.Workflow.Models.Dtos;
using ATOGRegistration.Workflow.Models.Dtos.Adapters;
using ATOGRegistration.Workflow.Models.Dtos.Directory;
using ATOGRegistration.Workflow.Models.Entities;
using ATOGRegistration.Workflow.Models.Enums;
using System.Text.RegularExpressions;

namespace ATOGRegistration.Workflow.Services.Directory
{
    /// <summary>
    /// The Jurisdictions screen: levels, each a master list of the host (the same lists its forms' choices come from), a
    /// read-only copy of their values synced from the masters, officers' mappings, what each application type offers, and
    /// the transfer dialog's choices. The workflow keeps no lists of its own.
    /// </summary>
    public class WorkflowJurisdictions : IWorkflowJurisdictions
    {
        private static readonly Regex LevelCode = new("^[a-z][a-z0-9_-]{1,49}$", RegexOptions.Compiled);
        private const string PathSeparator = " › ";

        private readonly WorkflowDbContext _db;
        private readonly IWorkflowDirectory _directory;
        private readonly IWorkflowMasterCatalog? _masters;
        private readonly IWorkflowOfficerZoneSource? _officerZones;
        private readonly WorkflowJurisdictionAccess _access;
        private readonly IWorkflowOrganisation _organisation;

        public WorkflowJurisdictions(WorkflowDbContext db, IWorkflowDirectory directory, IEnumerable<IWorkflowMasterCatalog> masters,
            IEnumerable<IWorkflowOfficerZoneSource> officerZones, WorkflowJurisdictionAccess access, IWorkflowOrganisation organisation)
        {
            _db = db;
            _directory = directory;
            _masters = masters.FirstOrDefault();
            _officerZones = officerZones.FirstOrDefault();
            _access = access;
            _organisation = organisation;
        }

        // ------------------------------------------------------------------ masters

        /// <summary>The host's master lists (fixed masters such as District › Block › GPU, and its master lists).</summary>
        private async Task<List<MasterListInfo>> MasterListsAsync(CancellationToken cancellationToken) =>
            _masters == null ? new List<MasterListInfo>() : (await _masters.GetListsAsync(cancellationToken)).ToList();

        /// <summary>A master's items, as the host lists them now.</summary>
        private async Task<IReadOnlyList<MasterItemInfo>> MasterItemsAsync(string masterCode, CancellationToken cancellationToken) =>
            _masters == null ? Array.Empty<MasterItemInfo>() : await _masters.GetItemsAsync(masterCode, cancellationToken);

        public async Task<IReadOnlyList<JurisdictionMasterDto>> ListMastersAsync(CancellationToken cancellationToken = default)
        {
            var lists = await MasterListsAsync(cancellationToken);
            var levelMasters = (await _access.LevelsAsync(cancellationToken)).Select(l => l.MasterCode).ToHashSet(StringComparer.OrdinalIgnoreCase);
            return lists
                .Select(l => new JurisdictionMasterDto
                {
                    Code = l.Code, Name = l.Name, ParentCode = l.ParentCode,
                    ParentName = lists.FirstOrDefault(p => p.Code == l.ParentCode)?.Name,
                    IsLevel = levelMasters.Contains(l.Code),
                    CanAdd = !levelMasters.Contains(l.Code) && (l.ParentCode == null || levelMasters.Contains(l.ParentCode))
                })
                .OrderBy(l => l.Name)
                .ToList();
        }

        // ------------------------------------------------------------------ levels

        public async Task<IReadOnlyList<JurisdictionLevelDto>> ListLevelsAsync(CancellationToken cancellationToken = default)
        {
            var levels = await _db.utblWfJurisdictionLevels.AsNoTracking().ToListAsync(cancellationToken);
            var counts = await _db.utblWfJurisdictionValues.AsNoTracking()
                .GroupBy(v => v.LevelId)
                .Select(g => new { g.Key, Count = g.Count() })
                .ToDictionaryAsync(g => g.Key, g => g.Count, cancellationToken);
            var masters = await MasterListsAsync(cancellationToken);
            var byId = levels.ToDictionary(l => l.Id);

            return levels
                .Select(l => new JurisdictionLevelDto
                {
                    Id = l.Id, Code = l.Code, Name = l.Name, ParentLevelId = l.ParentLevelId, LegacyLevel = l.LegacyLevel,
                    MasterCode = l.MasterCode, MasterName = masters.FirstOrDefault(m => m.Code == l.MasterCode)?.Name,
                    SortOrder = l.SortOrder, IsActive = l.IsActive, ValueCount = counts.GetValueOrDefault(l.Id),
                    Path = string.Join(PathSeparator, LevelChain(l, byId).Select(x => x.Name))
                })
                .OrderBy(l => l.Path, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        /// <summary>The level and the levels above it, top first.</summary>
        private static List<utblWfJurisdictionLevel> LevelChain(utblWfJurisdictionLevel level, IReadOnlyDictionary<int, utblWfJurisdictionLevel> byId)
        {
            var chain = new List<utblWfJurisdictionLevel>();
            for (var current = level; current != null && chain.Count < 20; current = current.ParentLevelId is { } parent ? byId.GetValueOrDefault(parent) : null)
                chain.Insert(0, current);
            return chain;
        }

        public async Task<WorkflowResult<JurisdictionLevelDto>> SaveLevelAsync(SaveJurisdictionLevelRequest request, CancellationToken cancellationToken = default)
        {
            var levels = await _db.utblWfJurisdictionLevels.ToListAsync(cancellationToken);
            var level = request.Id == null ? null : levels.FirstOrDefault(l => l.Id == request.Id);
            if (request.Id != null && level == null)
                return WorkflowResult<JurisdictionLevelDto>.Fail(WorkflowErrorCode.NotFound, "Level not found.");

            var name = (request.Name ?? string.Empty).Trim();
            if (level == null)
            {
                // A new level is a master list, under the level of the master's parent list
                var masterCode = (request.MasterCode ?? string.Empty).Trim();
                var master = (await MasterListsAsync(cancellationToken)).FirstOrDefault(m => string.Equals(m.Code, masterCode, StringComparison.OrdinalIgnoreCase));
                if (master == null)
                    return WorkflowResult<JurisdictionLevelDto>.Fail(WorkflowErrorCode.Validation, "Choose the master list the level's values come from.");
                if (levels.Any(l => string.Equals(l.MasterCode, master.Code, StringComparison.OrdinalIgnoreCase)))
                    return WorkflowResult<JurisdictionLevelDto>.Fail(WorkflowErrorCode.Validation, $"{master.Name} is a level already.");
                int? parentLevelId = null;
                if (master.ParentCode != null)
                {
                    parentLevelId = levels.FirstOrDefault(l => string.Equals(l.MasterCode, master.ParentCode, StringComparison.OrdinalIgnoreCase))?.Id;
                    if (parentLevelId == null)
                        return WorkflowResult<JurisdictionLevelDto>.Fail(WorkflowErrorCode.Validation, $"Add the level of the list above it ({master.ParentCode}) first.");
                }

                var code = string.IsNullOrWhiteSpace(request.Code) ? master.Code : request.Code.Trim().ToLowerInvariant();
                if (!LevelCode.IsMatch(code))
                    return WorkflowResult<JurisdictionLevelDto>.Fail(WorkflowErrorCode.Validation, "The code is 2-50 lowercase letters, digits, '-' or '_', starting with a letter (e.g. range).");
                if (levels.Any(l => l.Code == code))
                    return WorkflowResult<JurisdictionLevelDto>.Fail(WorkflowErrorCode.Validation, $"Another level already has the code \"{code}\".");

                level = new utblWfJurisdictionLevel
                {
                    Code = code, MasterCode = master.Code, ParentLevelId = parentLevelId, CreatedOn = DateTime.UtcNow,
                    Name = name.Length == 0 ? master.Name : name
                };
                _db.utblWfJurisdictionLevels.Add(level);
            }
            else if (name.Length > 0)
            {
                level.Name = name;
            }
            if (level.Name.Length > 100)
                return WorkflowResult<JurisdictionLevelDto>.Fail(WorkflowErrorCode.Validation, "The name is at most 100 characters.");

            level.SortOrder = request.SortOrder;
            level.IsActive = request.IsActive;
            await _db.SaveChangesAsync(cancellationToken);

            // The new level's values at once
            var result = new JurisdictionSyncResult();
            await SyncLevelAsync(level, result, cancellationToken);
            return WorkflowResult<JurisdictionLevelDto>.Ok((await ListLevelsAsync(cancellationToken)).First(l => l.Id == level.Id), "Level saved.");
        }

        public async Task<WorkflowResult> DeleteLevelAsync(int id, CancellationToken cancellationToken = default)
        {
            var level = await _db.utblWfJurisdictionLevels.FirstOrDefaultAsync(l => l.Id == id, cancellationToken);
            if (level == null)
                return WorkflowResult.Fail(WorkflowErrorCode.NotFound, "Level not found.");
            if (level.LegacyLevel != null)
                return WorkflowResult.Fail(WorkflowErrorCode.Validation, "This level is used by existing workflows; deactivate it instead.");
            if (await _db.utblWfJurisdictionLevels.AnyAsync(l => l.ParentLevelId == id, cancellationToken))
                return WorkflowResult.Fail(WorkflowErrorCode.Validation, "Other levels sit under it: delete them first.");
            if (await _db.utblWfInstanceJurisdictions.AnyAsync(j => j.LevelId == id, cancellationToken))
                return WorkflowResult.Fail(WorkflowErrorCode.Validation, "Applications are or were processed at this level: deactivate it instead.");
            if (await _db.utblWfUserJurisdictions.AnyAsync(m => m.Value != null && m.Value.LevelId == id, cancellationToken))
                return WorkflowResult.Fail(WorkflowErrorCode.Validation, "Officers are mapped to its values: remove them first, or deactivate the level.");

            _db.utblWfJurisdictionValues.RemoveRange(await _db.utblWfJurisdictionValues.Where(v => v.LevelId == id).ToListAsync(cancellationToken));
            _db.utblWfJurisdictionLevels.Remove(level);
            await _db.SaveChangesAsync(cancellationToken);
            return WorkflowResult.Ok("Level deleted.");
        }

        // ------------------------------------------------------------------ values (read-only copies of the masters' items)

        public async Task<JurisdictionValuePage> ListValuesAsync(JurisdictionValueQuery query, CancellationToken cancellationToken = default)
        {
            var page = Math.Max(1, query.Page);
            var size = Math.Clamp(query.PageSize, 1, 500);
            var search = query.Search?.Trim();
            var values = _db.utblWfJurisdictionValues.AsNoTracking()
                .Where(v => v.LevelId == query.LevelId)
                .Where(v => query.ParentId == null || v.ParentId == query.ParentId)
                .Where(v => query.IncludeInactive || v.IsActive)
                .Where(v => string.IsNullOrEmpty(search) || v.Name.Contains(search) || (v.Code != null && v.Code.Contains(search)));

            var total = await values.CountAsync(cancellationToken);
            var items = await values
                .OrderBy(v => v.SortOrder).ThenBy(v => v.Name)
                .Skip((page - 1) * size)
                .Take(size)
                .ToListAsync(cancellationToken);

            var ids = items.Select(v => v.Id).ToList();
            var officers = await _db.utblWfUserJurisdictions.AsNoTracking()
                .Where(m => m.ValueId != null && ids.Contains(m.ValueId.Value))
                .GroupBy(m => m.ValueId!.Value)
                .Select(g => new { g.Key, Count = g.Count() })
                .ToDictionaryAsync(g => g.Key, g => g.Count, cancellationToken);
            var paths = await PathsAsync(items.Where(v => v.ParentId != null).Select(v => v.ParentId!.Value), cancellationToken);

            return new JurisdictionValuePage
            {
                Total = total,
                Items = items.Select(v => new JurisdictionValueDto
                {
                    Id = v.Id, LevelId = v.LevelId, ParentId = v.ParentId, Code = v.Code, Name = v.Name, ExternalId = v.ExternalId,
                    SortOrder = v.SortOrder, IsActive = v.IsActive,
                    ParentPath = v.ParentId is { } parent ? paths.GetValueOrDefault(parent) : null,
                    OfficerCount = officers.GetValueOrDefault(v.Id)
                }).ToList()
            };
        }

        /// <summary>Each value with the values above it, top first ("East Territorial › Gangtok").</summary>
        private async Task<Dictionary<long, string>> PathsAsync(IEnumerable<long> valueIds, CancellationToken cancellationToken)
        {
            var known = new Dictionary<long, (string Name, long? ParentId)>();
            var pending = valueIds.Distinct().ToList();
            for (var depth = 0; pending.Count > 0 && depth < 20; depth++)
            {
                var rows = await _db.utblWfJurisdictionValues.AsNoTracking()
                    .Where(v => pending.Contains(v.Id))
                    .Select(v => new { v.Id, v.Name, v.ParentId })
                    .ToListAsync(cancellationToken);
                foreach (var row in rows)
                    known[row.Id] = (row.Name, row.ParentId);
                pending = rows.Where(r => r.ParentId != null && !known.ContainsKey(r.ParentId.Value)).Select(r => r.ParentId!.Value).Distinct().ToList();
            }

            var result = new Dictionary<long, string>();
            foreach (var id in valueIds.Distinct())
            {
                var names = new List<string>();
                for (long? current = id; current != null && known.TryGetValue(current.Value, out var node) && names.Count < 20; current = node.ParentId)
                    names.Insert(0, node.Name);
                result[id] = string.Join(PathSeparator, names);
            }
            return result;
        }

        public async Task<IReadOnlyList<LookupItem>> ChoicesAsync(string levelCode, string? parentValue, CancellationToken cancellationToken = default)
        {
            var level = await _db.utblWfJurisdictionLevels.AsNoTracking().FirstOrDefaultAsync(l => l.Code == levelCode && l.IsActive, cancellationToken);
            if (level == null)
                return Array.Empty<LookupItem>();

            long? parentId = null;
            if (level.ParentLevelId != null && !string.IsNullOrWhiteSpace(parentValue))
            {
                parentId = await _access.FindAsync(level.ParentLevelId.Value, parentValue, cancellationToken);
                if (parentId == null)
                    return Array.Empty<LookupItem>();
            }

            var values = await _db.utblWfJurisdictionValues.AsNoTracking()
                .Where(v => v.LevelId == level.Id && v.IsActive && (parentId == null || v.ParentId == parentId))
                .OrderBy(v => v.SortOrder).ThenBy(v => v.Name)
                .Select(v => new { v.Id, v.ExternalId, v.Name, v.Code })
                .ToListAsync(cancellationToken);
            return values.Select(v => new LookupItem
            {
                Value = v.ExternalId ?? v.Id.ToString(),
                Text = string.IsNullOrEmpty(v.Code) ? v.Name : $"{v.Name} - {v.Code}"
            }).ToList();
        }

        public async Task<IReadOnlyList<LookupItem>> FormChoicesAsync(string levelCode, string? parentLevelCode, string? parentValue, string? formId,
            CancellationToken cancellationToken = default)
        {
            var levels = (await _access.LevelsAsync(cancellationToken)).Where(l => l.IsActive).ToList();
            var level = levels.FirstOrDefault(l => string.Equals(l.Code, levelCode?.Trim(), StringComparison.OrdinalIgnoreCase));
            if (level == null)
                return Array.Empty<LookupItem>();
            var byId = levels.ToDictionary(l => l.Id);

            // The masters' items now (not the synced copies), active ones by id, per level
            var itemsOf = new Dictionary<int, Dictionary<string, MasterItemInfo>>();
            async Task<Dictionary<string, MasterItemInfo>> ItemsAsync(utblWfJurisdictionLevel of)
            {
                if (!itemsOf.TryGetValue(of.Id, out var items))
                    itemsOf[of.Id] = items = (await MasterItemsAsync(of.MasterCode, cancellationToken))
                        .Where(i => i.IsActive && !string.IsNullOrWhiteSpace(i.Id))
                        .GroupBy(i => i.Id)
                        .ToDictionary(g => g.Key, g => g.First());
                return items;
            }

            // An item's item at a level above it (null when the chain breaks)
            async Task<string?> AncestorAsync(utblWfJurisdictionLevel from, MasterItemInfo item, int targetLevelId)
            {
                var current = item;
                for (var at = from; at.Id != targetLevelId; )
                {
                    if (at.ParentLevelId is not { } parentLevelId || !byId.TryGetValue(parentLevelId, out var parentLevel)
                        || current.ParentId == null || !(await ItemsAsync(parentLevel)).TryGetValue(current.ParentId, out var parentItem))
                        return null;
                    current = parentItem;
                    at = parentLevel;
                }
                return current.Id;
            }

            IEnumerable<MasterItemInfo> choices = (await ItemsAsync(level)).Values;

            // Under the answer of the question it depends on: the level above, or one higher up (a level the form skips)
            if (!string.IsNullOrWhiteSpace(parentValue))
            {
                var parentLevel = string.IsNullOrWhiteSpace(parentLevelCode)
                    ? level.ParentLevelId is { } p ? byId.GetValueOrDefault(p) : null
                    : levels.FirstOrDefault(l => string.Equals(l.Code, parentLevelCode.Trim(), StringComparison.OrdinalIgnoreCase));
                if (parentLevel == null || !IsAbove(parentLevel, level, byId))
                    return Array.Empty<LookupItem>();
                var parent = parentValue.Trim();
                var under = new List<MasterItemInfo>();
                foreach (var item in choices)
                {
                    if (await AncestorAsync(level, item, parentLevel.Id) == parent)
                        under.Add(item);
                }
                choices = under;
            }

            // Only what leads to an answer of each level the form asks below it, and to the values the application type
            // offers (e.g. its location codes): no district without an office, no office without an offered location
            if (!string.IsNullOrWhiteSpace(formId))
            {
                var asked = (await _access.FormRoutingAsync(formId, cancellationToken)).Keys
                    .Select(code => levels.FirstOrDefault(l => string.Equals(l.Code, code, StringComparison.OrdinalIgnoreCase)))
                    .OfType<utblWfJurisdictionLevel>()
                    .ToList();
                var offered = await OfferedAnswersAsync(formId, cancellationToken);
                bool IsOffered(utblWfJurisdictionLevel at, string itemId) => !offered.TryGetValue(at.Id, out var ids) || ids.Contains(itemId);

                // A level with offered values counts when the form goes down its hierarchy: it asks that level, or a level
                // under the top one above it (District › Office asks into District › Office › Location)
                bool Relevant(utblWfJurisdictionLevel offeredLevel) =>
                    asked.Any(a => a.Id == offeredLevel.Id || (a.ParentLevelId != null && IsAbove(a, offeredLevel, byId)));
                var below = asked.Where(l => IsAbove(level, l, byId))
                    .Concat(levels.Where(l => offered.ContainsKey(l.Id) && IsAbove(level, l, byId) && Relevant(l)))
                    .DistinctBy(l => l.Id)
                    .ToList();
                var leaves = below.Where(l => !below.Any(o => o.Id != l.Id && IsAbove(l, o, byId))).ToList();
                choices = choices.Where(i => IsOffered(level, i.Id)).ToList();

                foreach (var leaf in leaves)
                {
                    var reached = new HashSet<string>();
                    foreach (var item in (await ItemsAsync(leaf)).Values)
                    {
                        if (await OfferedPathAsync(leaf, item) is { } top)
                            reached.Add(top);
                    }
                    choices = choices.Where(i => reached.Contains(i.Id)).ToList();
                }

                // The item's item at this level when every level on the way up offers it (null when not, or the chain breaks)
                async Task<string?> OfferedPathAsync(utblWfJurisdictionLevel from, MasterItemInfo item)
                {
                    var current = item;
                    for (var at = from; ; )
                    {
                        if (!IsOffered(at, current.Id))
                            return null;
                        if (at.Id == level.Id)
                            return current.Id;
                        if (at.ParentLevelId is not { } parentLevelId || !byId.TryGetValue(parentLevelId, out var parentLevel)
                            || current.ParentId == null || !(await ItemsAsync(parentLevel)).TryGetValue(current.ParentId, out var parentItem))
                            return null;
                        current = parentItem;
                        at = parentLevel;
                    }
                }
            }

            return choices
                .OrderBy(i => i.SortOrder).ThenBy(i => i.Name)
                .Select(i => new LookupItem { Value = i.Id, Text = string.IsNullOrEmpty(i.Code) ? i.Name : $"{i.Name} - {i.Code}" })
                .ToList();
        }

        /// <summary>Whether <paramref name="upper"/> is a level above <paramref name="lower"/> (not the level itself).</summary>
        private static bool IsAbove(utblWfJurisdictionLevel upper, utblWfJurisdictionLevel lower, IReadOnlyDictionary<int, utblWfJurisdictionLevel> byId)
        {
            var steps = 0;
            for (var current = lower.ParentLevelId; current != null && steps++ < 20; current = byId.GetValueOrDefault(current.Value)?.ParentLevelId)
            {
                if (current == upper.Id)
                    return true;
            }
            return false;
        }

        /// <summary>
        /// Per level, the answers (master item ids) of the values the form's application type offers; a level that is not
        /// listed offers every value.
        /// </summary>
        private async Task<Dictionary<int, HashSet<string>>> OfferedAnswersAsync(string formId, CancellationToken cancellationToken) =>
            (await _db.utblWfServiceOfferedValues.AsNoTracking()
                .Where(o => _db.utblWfServices.Any(s => s.Id == o.ServiceId && s.FormId == formId))
                .Select(o => new { o.Value.LevelId, o.Value.ExternalId, o.ValueId })
                .ToListAsync(cancellationToken))
            .GroupBy(o => o.LevelId)
            .ToDictionary(g => g.Key, g => g.Select(o => o.ExternalId ?? o.ValueId.ToString()).ToHashSet());

        // ------------------------------------------------------------------ what an application type offers

        public async Task<ServiceOfferedValuesDto> GetOfferedValuesAsync(Guid serviceId, CancellationToken cancellationToken = default)
        {
            var offered = await _db.utblWfServiceOfferedValues.AsNoTracking()
                .Where(o => o.ServiceId == serviceId)
                .Select(o => o.ValueId)
                .ToListAsync(cancellationToken);
            var values = await _db.utblWfJurisdictionValues.AsNoTracking()
                .Where(v => v.IsActive || offered.Contains(v.Id))
                .Select(v => new { v.Id, v.LevelId, v.ParentId, v.Name, v.Code, v.IsActive, v.SortOrder })
                .ToListAsync(cancellationToken);
            var paths = await PathsAsync(values.Where(v => v.ParentId != null).Select(v => v.ParentId!.Value), cancellationToken);

            var result = new ServiceOfferedValuesDto();
            foreach (var level in (await ListLevelsAsync(cancellationToken)).Where(l => l.IsActive || values.Any(v => v.LevelId == l.Id && offered.Contains(v.Id))))
            {
                result.Levels.Add(new OfferedLevelDto
                {
                    Code = level.Code,
                    Path = level.Path,
                    Values = values.Where(v => v.LevelId == level.Id)
                        .OrderBy(v => v.ParentId is { } parent ? paths.GetValueOrDefault(parent) : string.Empty, StringComparer.OrdinalIgnoreCase)
                        .ThenBy(v => v.SortOrder).ThenBy(v => v.Name)
                        .Select(v => new OfferedValueDto
                        {
                            Id = v.Id,
                            Path = (v.ParentId is { } parent && paths.TryGetValue(parent, out var above) ? above + PathSeparator : string.Empty)
                                + (string.IsNullOrEmpty(v.Code) ? v.Name : $"{v.Name} - {v.Code}"),
                            IsActive = v.IsActive,
                            Offered = offered.Contains(v.Id)
                        })
                        .ToList()
                });
            }
            return result;
        }

        public async Task<WorkflowResult> SaveOfferedValuesAsync(Guid serviceId, SaveOfferedValuesRequest request, CancellationToken cancellationToken = default)
        {
            if (!await _db.utblWfServices.AnyAsync(s => s.Id == serviceId, cancellationToken))
                return WorkflowResult.Fail(WorkflowErrorCode.NotFound, "Application type not found.");
            var wanted = request.ValueIds.Distinct().ToList();
            var known = await _db.utblWfJurisdictionValues.AsNoTracking().Where(v => wanted.Contains(v.Id)).Select(v => v.Id).ToListAsync(cancellationToken);
            if (known.Count != wanted.Count)
                return WorkflowResult.Fail(WorkflowErrorCode.Validation, "A chosen value was not found.");

            var rows = await _db.utblWfServiceOfferedValues.Where(o => o.ServiceId == serviceId).ToListAsync(cancellationToken);
            _db.utblWfServiceOfferedValues.RemoveRange(rows.Where(r => !wanted.Contains(r.ValueId)));
            foreach (var valueId in wanted.Where(v => rows.All(r => r.ValueId != v)))
                _db.utblWfServiceOfferedValues.Add(new utblWfServiceOfferedValue { ServiceId = serviceId, ValueId = valueId });
            await _db.SaveChangesAsync(cancellationToken);
            return WorkflowResult.Ok(wanted.Count == 0 ? "Every value is offered." : $"{wanted.Count} value(s) offered.");
        }

        // ------------------------------------------------------------------ officers

        /// <summary>The mappings matching the query's officer, value, level and search (officer name or place).</summary>
        private async Task<IQueryable<utblWfUserJurisdiction>> FilterMappingsAsync(UserJurisdictionQuery query, CancellationToken cancellationToken)
        {
            var mappings = _db.utblWfUserJurisdictions.AsNoTracking()
                .Where(m => query.UserId == null || m.UserId == query.UserId)
                .Where(m => query.ValueId == null || m.ValueId == query.ValueId)
                .Where(m => query.LevelId == null || (m.Value != null && m.Value.LevelId == query.LevelId));

            // Searching by officer name goes through the directory: the matching users' ids
            var search = query.Search?.Trim();
            if (!string.IsNullOrEmpty(search))
            {
                var userIds = (await _directory.SearchUsersAsync(search, 200, cancellationToken)).Select(u => u.UserId).ToList();
                mappings = mappings.Where(m => m.UserId == search || userIds.Contains(m.UserId) || (m.Value != null && m.Value.Name.Contains(search)));
            }
            return mappings;
        }

        public async Task<UserJurisdictionPage> ListMappingsAsync(UserJurisdictionQuery query, CancellationToken cancellationToken = default)
        {
            var page = Math.Max(1, query.Page);
            var size = Math.Clamp(query.PageSize, 1, 500);
            var mappings = await FilterMappingsAsync(query, cancellationToken);

            var total = await mappings.CountAsync(cancellationToken);
            var ordered = query.ByPlace
                ? mappings.OrderBy(m => m.Value == null ? 0 : 1).ThenBy(m => m.Value!.Level.SortOrder).ThenBy(m => m.Value!.Name).ThenBy(m => m.UserId)
                : mappings.OrderBy(m => m.UserId).ThenBy(m => m.Id);
            var rows = await ordered
                .Skip((page - 1) * size)
                .Take(size)
                .Select(m => new { m.Id, m.UserId, m.ValueId, LevelId = m.Value != null ? (int?)m.Value.LevelId : null, LevelName = m.Value != null ? m.Value.Level.Name : null })
                .ToListAsync(cancellationToken);

            var paths = await PathsAsync(rows.Where(r => r.ValueId != null).Select(r => r.ValueId!.Value), cancellationToken);
            var names = new Dictionary<string, string>();
            foreach (var userId in rows.Select(r => r.UserId).Distinct())
                names[userId] = (await _directory.GetUserAsync(userId, cancellationToken))?.DisplayName ?? userId;

            return new UserJurisdictionPage
            {
                Total = total,
                Items = rows.Select(r => new UserJurisdictionDto
                {
                    MappingId = r.Id, UserId = r.UserId, DisplayName = names[r.UserId], ValueId = r.ValueId ?? 0, LevelId = r.LevelId,
                    LevelName = r.LevelName ?? "Whole state",
                    ValuePath = r.ValueId is { } valueId ? paths.GetValueOrDefault(valueId) ?? string.Empty : "Everywhere"
                }).ToList()
            };
        }

        public async Task<WorkflowResult<int>> MapUsersAsync(MapJurisdictionUsersRequest request, string? actorId, CancellationToken cancellationToken = default)
        {
            var userIds = request.UserIds.Where(u => !string.IsNullOrWhiteSpace(u)).Select(u => u.Trim()).Distinct().ToList();
            if (userIds.Count == 0)
                return WorkflowResult<int>.Fail(WorkflowErrorCode.Validation, "Choose the officers.");
            var valueIds = request.ValueIds.Distinct().Select(v => (long?)v).ToList();
            if (valueIds.Count == 0)
                valueIds.Add(null); // the whole state
            var known = await _db.utblWfJurisdictionValues.AsNoTracking()
                .Where(v => valueIds.Contains(v.Id))
                .Select(v => v.Id)
                .ToListAsync(cancellationToken);
            if (valueIds.Any(v => v != null && !known.Contains(v.Value)))
                return WorkflowResult<int>.Fail(WorkflowErrorCode.NotFound, "A chosen jurisdiction was not found.");

            foreach (var userId in userIds)
            {
                if (await _directory.GetUserAsync(userId, cancellationToken) == null)
                    return WorkflowResult<int>.Fail(WorkflowErrorCode.Validation, $"User '{userId}' was not found.");
            }

            var existing = await _db.utblWfUserJurisdictions
                .Where(m => userIds.Contains(m.UserId))
                .Select(m => new { m.UserId, m.ValueId })
                .ToListAsync(cancellationToken);
            var added = 0;
            foreach (var userId in userIds)
            {
                foreach (var valueId in valueIds.Where(v => !existing.Any(e => e.UserId == userId && e.ValueId == v)))
                {
                    _db.utblWfUserJurisdictions.Add(new utblWfUserJurisdiction { UserId = userId, ValueId = valueId, CreatedById = actorId, CreatedOn = DateTime.UtcNow });
                    added++;
                }
            }
            await _db.SaveChangesAsync(cancellationToken);
            return WorkflowResult<int>.Ok(added, added == 0 ? "They were mapped already." : $"{added} mapping(s) added.");
        }

        public async Task<WorkflowResult> UnmapAsync(long mappingId, CancellationToken cancellationToken = default)
        {
            var mapping = await _db.utblWfUserJurisdictions.FirstOrDefaultAsync(m => m.Id == mappingId, cancellationToken);
            if (mapping == null)
                return WorkflowResult.Fail(WorkflowErrorCode.NotFound, "Mapping not found.");
            _db.utblWfUserJurisdictions.Remove(mapping);
            await _db.SaveChangesAsync(cancellationToken);
            return WorkflowResult.Ok("Removed.");
        }

        public async Task<OfficerJurisdictionsPage> ListOfficersAsync(UserJurisdictionQuery query, CancellationToken cancellationToken = default)
        {
            var page = Math.Max(1, query.Page);
            var size = Math.Clamp(query.PageSize, 1, 200);
            var userIds = await (await FilterMappingsAsync(query, cancellationToken)).Select(m => m.UserId).Distinct().ToListAsync(cancellationToken);

            // Officers are paged by name, which the directory holds
            var users = new List<(string UserId, string DisplayName, string? Email)>();
            foreach (var userId in userIds)
            {
                var user = await _directory.GetUserAsync(userId, cancellationToken);
                users.Add((userId, user?.DisplayName ?? userId, user?.Email));
            }
            var pageUsers = users.OrderBy(u => u.DisplayName, StringComparer.OrdinalIgnoreCase).ThenBy(u => u.UserId)
                .Skip((page - 1) * size).Take(size).ToList();
            var pageIds = pageUsers.Select(u => u.UserId).ToList();

            // Every mapping of the officers shown (not only the matching ones): the row is the officer's whole jurisdiction
            var rows = await _db.utblWfUserJurisdictions.AsNoTracking()
                .Where(m => pageIds.Contains(m.UserId))
                .Select(m => new
                {
                    m.Id, m.UserId, m.ValueId,
                    LevelId = m.Value != null ? (int?)m.Value.LevelId : null,
                    LevelName = m.Value != null ? m.Value.Level.Name : null,
                    LevelOrder = m.Value != null ? m.Value.Level.SortOrder : 0,
                    ValueActive = m.Value != null && m.Value.IsActive
                })
                .ToListAsync(cancellationToken);
            var paths = await PathsAsync(rows.Where(r => r.ValueId != null).Select(r => r.ValueId!.Value), cancellationToken);
            var levelIds = rows.Where(r => r.LevelId != null).Select(r => r.LevelId!.Value).Distinct().ToList();
            var activeCounts = await _db.utblWfJurisdictionValues.AsNoTracking()
                .Where(v => levelIds.Contains(v.LevelId) && v.IsActive)
                .GroupBy(v => v.LevelId)
                .Select(g => new { g.Key, Count = g.Count() })
                .ToDictionaryAsync(g => g.Key, g => g.Count, cancellationToken);

            return new OfficerJurisdictionsPage
            {
                Total = users.Count,
                Items = pageUsers.Select(u =>
                {
                    var mine = rows.Where(r => r.UserId == u.UserId).ToList();
                    return new OfficerJurisdictionsDto
                    {
                        UserId = u.UserId, DisplayName = u.DisplayName, Email = u.Email,
                        WholeState = mine.Any(r => r.ValueId == null),
                        Levels = mine.Where(r => r.LevelId != null)
                            .GroupBy(r => new { LevelId = r.LevelId!.Value, r.LevelName, r.LevelOrder })
                            .OrderBy(g => g.Key.LevelOrder).ThenBy(g => g.Key.LevelName)
                            .Select(g => new OfficerLevelMappingsDto
                            {
                                LevelId = g.Key.LevelId,
                                LevelName = g.Key.LevelName ?? string.Empty,
                                CoversAll = activeCounts.GetValueOrDefault(g.Key.LevelId) is var count and > 0 && g.Count(r => r.ValueActive) >= count,
                                Mappings = g.Select(r => new UserJurisdictionDto
                                {
                                    MappingId = r.Id, UserId = u.UserId, DisplayName = u.DisplayName, ValueId = r.ValueId!.Value,
                                    LevelId = r.LevelId, LevelName = r.LevelName ?? string.Empty,
                                    ValuePath = paths.GetValueOrDefault(r.ValueId!.Value) ?? string.Empty
                                }).OrderBy(m => m.ValuePath, StringComparer.OrdinalIgnoreCase).ToList()
                            }).ToList()
                    };
                }).ToList()
            };
        }

        public async Task<WorkflowResult<int>> SetOfficerAsync(SetOfficerJurisdictionsRequest request, string? actorId, CancellationToken cancellationToken = default)
        {
            var userId = request.UserId?.Trim();
            if (string.IsNullOrEmpty(userId))
                return WorkflowResult<int>.Fail(WorkflowErrorCode.Validation, "Choose the officer.");
            if (await _directory.GetUserAsync(userId, cancellationToken) == null)
                return WorkflowResult<int>.Fail(WorkflowErrorCode.Validation, $"User '{userId}' was not found.");

            var wanted = request.WholeState ? new List<long?> { null } : request.ValueIds.Distinct().Select(v => (long?)v).ToList();
            var valueIds = wanted.Where(v => v != null).Select(v => v!.Value).ToList();
            var known = await _db.utblWfJurisdictionValues.AsNoTracking()
                .Where(v => valueIds.Contains(v.Id))
                .Select(v => v.Id)
                .ToListAsync(cancellationToken);
            if (valueIds.Count != known.Count)
                return WorkflowResult<int>.Fail(WorkflowErrorCode.NotFound, "A chosen jurisdiction was not found.");

            var existing = await _db.utblWfUserJurisdictions.Where(m => m.UserId == userId).ToListAsync(cancellationToken);
            var removed = existing.Where(m => !wanted.Contains(m.ValueId)).ToList();
            var added = wanted.Where(v => !existing.Any(m => m.ValueId == v)).ToList();
            _db.utblWfUserJurisdictions.RemoveRange(removed);
            foreach (var valueId in added)
                _db.utblWfUserJurisdictions.Add(new utblWfUserJurisdiction { UserId = userId, ValueId = valueId, CreatedById = actorId, CreatedOn = DateTime.UtcNow });
            await _db.SaveChangesAsync(cancellationToken);

            var message = added.Count == 0 && removed.Count == 0 ? "No changes."
                : string.Join(", ", new[] { added.Count > 0 ? $"{added.Count} added" : null, removed.Count > 0 ? $"{removed.Count} removed" : null }.Where(s => s != null)) + ".";
            return WorkflowResult<int>.Ok(wanted.Count, message);
        }

        // ------------------------------------------------------------------ sync and copy

        public async Task<WorkflowResult<JurisdictionSyncResult>> SyncAsync(bool copyOfficers, string? actorId, CancellationToken cancellationToken = default)
        {
            var result = new JurisdictionSyncResult();
            var levels = await _db.utblWfJurisdictionLevels.AsNoTracking().ToListAsync(cancellationToken);
            if (_masters == null)
                result.Notes.Add("The host lists no masters: nothing to sync.");

            // Upper levels first: their values are the parents of the next level's
            foreach (var level in levels.OrderBy(l => LevelChain(l, levels.ToDictionary(x => x.Id)).Count))
                await SyncLevelAsync(level, result, cancellationToken);

            if (copyOfficers || !await _db.utblWfUserJurisdictions.AnyAsync(cancellationToken))
                result.MappingsAdded = await CopyOfficersAsync(levels, actorId, result, cancellationToken);

            await BackfillAsync(result, cancellationToken);

            // Departments / sections and designations come from the masters too
            var organisation = await _organisation.SyncFromMastersAsync(cancellationToken);
            result.Notes.AddRange(organisation.Data?.Notes ?? new List<string>());

            return WorkflowResult<JurisdictionSyncResult>.Ok(result,
                $"Values: {result.ValuesAdded} added, {result.ValuesUpdated} updated, {result.ValuesDeactivated} deactivated. Officer mappings added: {result.MappingsAdded}. {organisation.Message}");
        }

        public async Task<int> SyncLevelsAsync(IEnumerable<int> levelIds, CancellationToken cancellationToken = default)
        {
            var levels = await _db.utblWfJurisdictionLevels.AsNoTracking().ToListAsync(cancellationToken);
            var byId = levels.ToDictionary(l => l.Id);

            // Each level with the levels above it (their values are its parents), top first, each once
            var order = new List<utblWfJurisdictionLevel>();
            foreach (var id in levelIds.Distinct())
            {
                if (!byId.TryGetValue(id, out var level))
                    continue;
                foreach (var inChain in LevelChain(level, byId).Where(l => !order.Contains(l)))
                    order.Add(inChain);
            }

            var result = new JurisdictionSyncResult();
            foreach (var level in order.OrderBy(l => LevelChain(l, byId).Count))
                await SyncLevelAsync(level, result, cancellationToken);
            return result.ValuesAdded;
        }

        /// <summary>
        /// Running applications from before jurisdiction levels get their values from their zone ids (district, block,
        /// GPU), and their open officer tasks the step's level, value and path. Idempotent; in batches.
        /// </summary>
        private async Task BackfillAsync(JurisdictionSyncResult result, CancellationToken cancellationToken)
        {
            var instances = await _db.utblWfInstances.AsNoTracking()
                .Where(i => i.CompletedOn == null && !_db.utblWfInstanceJurisdictions.Any(j => j.InstanceId == i.Id))
                .Take(2000)
                .Select(i => new { i.Id, i.DistrictID, i.BlockID, i.GPUID })
                .ToListAsync(cancellationToken);
            var levels = await _access.LevelsAsync(cancellationToken);
            foreach (var instance in instances)
            {
                var zone = new ZoneRef { DistrictID = instance.DistrictID, BlockID = instance.BlockID, GPUID = instance.GPUID };
                var direct = new Dictionary<int, long>();
                foreach (var level in levels.Where(l => l.LegacyLevel != null))
                {
                    if (zone.IdAt(level.LegacyLevel!.Value) is { } id && await _access.FindAsync(level.Id, id.ToString(), cancellationToken) is { } valueId)
                        direct[level.Id] = valueId;
                }
                if (direct.Count > 0)
                    await _access.SetInstanceValuesAsync(instance.Id, await _access.CompleteAsync(direct, cancellationToken), cancellationToken);
            }
            await _db.SaveChangesAsync(cancellationToken);

            var tasks = await _db.utblWfTasks
                .Where(t => (t.Status == WfTaskStatus.Pending || t.Status == WfTaskStatus.Claimed || t.Status == WfTaskStatus.Waiting)
                    && t.ZoneLevel != WfZoneLevel.State && t.JurisdictionLevelId == null)
                .Take(5000)
                .ToListAsync(cancellationToken);
            var valuesOf = new Dictionary<Guid, Dictionary<int, long>>();
            foreach (var task in tasks)
            {
                if (!valuesOf.TryGetValue(task.InstanceId, out var values))
                    valuesOf[task.InstanceId] = values = await _access.InstanceValuesAsync(task.InstanceId, cancellationToken);
                var levelId = await _access.LevelIdAsync(null, task.ZoneLevel, cancellationToken);
                if (levelId is not > 0 || !await _access.UsesMappingsAsync(levelId.Value, cancellationToken))
                    continue; // the level has no values yet: the earlier zone checks stay
                task.JurisdictionLevelId = levelId;
                task.JurisdictionValueId = levelId is > 0 && values.TryGetValue(levelId.Value, out var valueId) ? valueId : null;
                task.JurisdictionPath = await _access.PathAsync(task.JurisdictionValueId, cancellationToken);
            }
            await _db.SaveChangesAsync(cancellationToken);

            var filled = tasks.Count(t => t.JurisdictionLevelId != null);
            if (instances.Count > 0 || filled > 0)
                result.Notes.Add($"Jurisdiction filled in for {instances.Count} running application(s) and {filled} open task(s).");
        }

        /// <summary>External id → value id of a level's active values (the parents of the next level).</summary>
        private async Task<Dictionary<string, long?>> ParentsAsync(int levelId, CancellationToken cancellationToken) =>
            (await _db.utblWfJurisdictionValues.AsNoTracking()
                .Where(v => v.LevelId == levelId && v.IsActive && v.ExternalId != null)
                .Select(v => new { v.ExternalId, v.Id })
                .ToListAsync(cancellationToken))
            .ToDictionary(v => v.ExternalId!, v => (long?)v.Id);

        /// <summary>
        /// One level: its master's items, matched by the master's ids, under the parent level's values; items the master no
        /// longer lists are deactivated (applications and mappings keep pointing at them).
        /// </summary>
        private async Task SyncLevelAsync(utblWfJurisdictionLevel level, JurisdictionSyncResult result, CancellationToken cancellationToken)
        {
            var items = await MasterItemsAsync(level.MasterCode, cancellationToken);
            if (items.Count == 0 && _masters == null)
                return;

            var parents = level.ParentLevelId == null ? null : await ParentsAsync(level.ParentLevelId.Value, cancellationToken);
            var existing = await _db.utblWfJurisdictionValues.Where(v => v.LevelId == level.Id).ToListAsync(cancellationToken);
            var byExternal = existing.Where(v => v.ExternalId != null).ToDictionary(v => v.ExternalId!);
            var seen = new HashSet<string>();

            foreach (var item in items)
            {
                if (string.IsNullOrWhiteSpace(item.Id) || !seen.Add(item.Id))
                    continue;
                long? parentId = null;
                if (parents != null)
                {
                    if (item.ParentId == null || !parents.TryGetValue(item.ParentId, out parentId))
                    {
                        seen.Remove(item.Id); // its parent is not (yet) known: left as it is
                        result.Notes.Add($"{level.Name} \"{item.Name}\": what it sits under ({item.ParentId}) is not a value of the level above.");
                        continue;
                    }
                }

                var name = item.Name.Length > 200 ? item.Name[..200] : item.Name;
                var code = string.IsNullOrWhiteSpace(item.Code) ? null : item.Code.Length > 50 ? item.Code[..50] : item.Code;
                if (!byExternal.TryGetValue(item.Id, out var value))
                {
                    value = new utblWfJurisdictionValue { LevelId = level.Id, ExternalId = item.Id, CreatedOn = DateTime.UtcNow };
                    _db.utblWfJurisdictionValues.Add(value);
                    byExternal[item.Id] = value;
                    result.ValuesAdded++;
                }
                else if (value.Name != name || value.Code != code || value.ParentId != parentId || value.IsActive != item.IsActive)
                {
                    result.ValuesUpdated++;
                }
                value.Name = name;
                value.Code = code;
                value.ParentId = parentId;
                value.SortOrder = item.SortOrder;
                value.IsActive = item.IsActive;
            }

            foreach (var gone in existing.Where(v => v.IsActive && v.ExternalId != null && !seen.Contains(v.ExternalId)))
            {
                gone.IsActive = false;
                result.ValuesDeactivated++;
            }
            await _db.SaveChangesAsync(cancellationToken);
        }

        /// <summary>
        /// The earlier mappings as officer jurisdictions: the host's officer zones and the built-in directory's zones. A
        /// State-level zone becomes "the whole state". Existing mappings are kept.
        /// </summary>
        private async Task<int> CopyOfficersAsync(List<utblWfJurisdictionLevel> levels, string? actorId, JurisdictionSyncResult result, CancellationToken cancellationToken)
        {
            var zones = new List<OfficerZone>();
            if (_officerZones != null)
                zones.AddRange(await _officerZones.GetOfficerZonesAsync(cancellationToken));
            zones.AddRange(await _db.utblWfUserZones.AsNoTracking()
                .Select(z => new OfficerZone { UserId = z.UserId, Level = z.ZoneLevel, DistrictID = z.DistrictID, BlockID = z.BlockID, GPUID = z.GPUID })
                .ToListAsync(cancellationToken));

            var wanted = new HashSet<(string UserId, long? ValueId)>();
            var byLegacy = levels.Where(l => l.LegacyLevel != null).ToDictionary(l => l.LegacyLevel!.Value, l => l.Id);
            var lookups = new Dictionary<int, Dictionary<string, long?>>();
            async Task<long?> ValueAsync(WfZoneLevel level, string externalId)
            {
                if (!byLegacy.TryGetValue(level, out var levelId))
                    return null;
                if (!lookups.TryGetValue(levelId, out var map))
                    lookups[levelId] = map = (await _db.utblWfJurisdictionValues.AsNoTracking()
                        .Where(v => v.LevelId == levelId && v.ExternalId != null)
                        .Select(v => new { v.ExternalId, v.Id })
                        .ToListAsync(cancellationToken))
                        .ToDictionary(v => v.ExternalId!, v => (long?)v.Id);
                return map.GetValueOrDefault(externalId);
            }

            foreach (var zone in zones.Where(z => !string.IsNullOrWhiteSpace(z.UserId)))
            {
                var (level, id) = zone.Level switch
                {
                    WfZoneLevel.State => (WfZoneLevel.State, (long?)null),
                    WfZoneLevel.GPU when zone.GPUID != null => (WfZoneLevel.GPU, zone.GPUID),
                    WfZoneLevel.Block or WfZoneLevel.GPU when zone.BlockID != null => (WfZoneLevel.Block, zone.BlockID),
                    _ => (WfZoneLevel.District, zone.DistrictID)
                };
                if (level == WfZoneLevel.State)
                {
                    wanted.Add((zone.UserId, null));
                    continue;
                }
                var valueId = id == null ? null : await ValueAsync(level, id.Value.ToString());
                if (valueId == null)
                    result.Notes.Add($"Officer {zone.UserId}: {level} {id} is not among the synced values; not copied.");
                else
                    wanted.Add((zone.UserId, valueId));
            }

            var existing = (await _db.utblWfUserJurisdictions.AsNoTracking().Select(m => new { m.UserId, m.ValueId }).ToListAsync(cancellationToken))
                .Select(m => (m.UserId, m.ValueId))
                .ToHashSet();
            var added = 0;
            foreach (var (userId, valueId) in wanted.Where(w => !existing.Contains(w)))
            {
                _db.utblWfUserJurisdictions.Add(new utblWfUserJurisdiction { UserId = userId, ValueId = valueId, CreatedById = actorId, CreatedOn = DateTime.UtcNow });
                added++;
            }
            await _db.SaveChangesAsync(cancellationToken);
            return added;
        }
    }
}
