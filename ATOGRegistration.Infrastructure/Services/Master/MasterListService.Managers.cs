using Microsoft.EntityFrameworkCore;
using ATOGRegistration.Application.DTOs;
using ATOGRegistration.Domain.Entities;
using ATOGRegistration.Shared.Models;
using System.Text;

namespace ATOGRegistration.Infrastructure.Services.Master
{
    /// <summary>
    /// Masters → My lists: who keeps a list besides administrators (roles or users), and their jurisdiction limiting the
    /// items they see and keep; the levels above a list (the Under filters); CSV export; paged choices for long lists.
    /// </summary>
    public partial class MasterListService
    {
        private const int ExportLimit = 50_000;

        /// <summary>A level above a list's items: a fixed master or another list.</summary>
        private sealed record MasterLevel(string Code, string Name, bool IsFixed, int? ListID);

        /// <summary>
        /// What a manager limited by jurisdiction may keep: the items of each level above (top first), the items of the
        /// level just above (what a new item may sit under) and the list's own items.
        /// </summary>
        private sealed class ManagerScope
        {
            public List<MasterLevel> Levels { get; init; } = new();
            public List<HashSet<long>> LevelItems { get; } = new();
            public HashSet<long> Parents => LevelItems.Count == 0 ? new HashSet<long>() : LevelItems[^1];
            public HashSet<long> Items { get; } = new();
        }

        private static MasterListDto ToDto(utblMstList l, List<utblMstList> lists, int itemCount, int managerCount) => new()
        {
            ListID = l.ListID, Code = l.Code, Name = l.Name, ParentListID = l.ParentListID, ParentMaster = l.ParentMaster,
            ParentListName = FixedMasters.Find(l.ParentMaster)?.Name ?? lists.FirstOrDefault(p => p.ListID == l.ParentListID)?.Name,
            SortOrder = l.SortOrder, IsActive = l.IsActive, ItemCount = itemCount, BuiltIn = l.BuiltIn,
            ManagersByJurisdiction = l.ManagersByJurisdiction, ManagerCount = managerCount,
            Levels = LevelsAbove(l, lists).Select(v => new MasterLevelDto { Code = v.Code, Name = v.Name, IsFixed = v.IsFixed }).ToList()
        };

        /// <summary>The levels above a list's items, top first: Location codes → District, Office (processing offices).</summary>
        private static List<MasterLevel> LevelsAbove(utblMstList list, List<utblMstList> lists)
        {
            var chain = new List<MasterLevel>();
            var current = list;
            for (var depth = 0; depth < 12 && current != null; depth++)
            {
                if (FixedMasters.Find(current.ParentMaster) is { } fixedMaster)
                {
                    for (var m = fixedMaster; m != null; m = FixedMasters.Find(m.ParentCode))
                        chain.Add(new MasterLevel(m.Code, m.Name, true, null));
                    break;
                }
                current = current.ParentListID == null ? null : lists.FirstOrDefault(l => l.ListID == current.ParentListID);
                if (current != null)
                    chain.Add(new MasterLevel(current.Code, current.Name, false, current.ListID));
            }
            chain.Reverse();
            return chain;
        }

        /// <summary>A level's items (translated to SQL): a fixed master's, or a list's ("Name - Code").</summary>
        private IQueryable<FixedMasters.Item> LevelQuery(MasterLevel level) =>
            level.IsFixed
                ? FixedMasters.Query(_db, level.Code)
                : _db.utblMstListItems.AsNoTracking()
                    .Where(i => i.ListID == level.ListID)
                    .Select(i => new FixedMasters.Item
                    {
                        Id = i.ItemID, Name = i.Code == null ? i.Name : i.Name + " - " + i.Code,
                        ParentId = i.ParentMasterItemID ?? i.ParentItemID, IsActive = i.IsActive
                    });

        private async Task<HashSet<long>> ChildIdsAsync(MasterLevel level, HashSet<long> parentIds, CancellationToken cancellationToken)
        {
            var parents = parentIds.ToList();
            return (await LevelQuery(level).Where(i => i.ParentId != null && parents.Contains(i.ParentId.Value)).Select(i => i.Id).ToListAsync(cancellationToken)).ToHashSet();
        }

        private IQueryable<utblMstListManager> ManagerRows(MasterListUser user)
        {
            var roles = user.Roles.Where(r => !string.IsNullOrWhiteSpace(r)).ToList();
            return _db.utblMstListManagers.AsNoTracking()
                .Where(m => (m.UserId != null && m.UserId == user.UserId) || (m.RoleName != null && roles.Contains(m.RoleName)));
        }

        /// <summary>The list when it is active and the user keeps it.</summary>
        private async Task<utblMstList?> ManagedListAsync(int listId, MasterListUser user, CancellationToken cancellationToken)
        {
            if (string.IsNullOrEmpty(user.UserId) || !await ManagerRows(user).AnyAsync(m => m.ListID == listId, cancellationToken))
                return null;
            return await _db.utblMstLists.AsNoTracking().FirstOrDefaultAsync(l => l.ListID == listId && l.IsActive, cancellationToken);
        }

        /// <summary>
        /// What a manager may keep when the list is limited by jurisdiction; null: every item (not limited, or the
        /// manager covers the whole state). Each level's items are the ones mapped to them plus the ones under the level
        /// above; the list's items the same.
        /// </summary>
        private async Task<ManagerScope?> ScopeAsync(utblMstList list, MasterListUser manager, CancellationToken cancellationToken, List<utblMstList>? lists = null)
        {
            if (!list.ManagersByJurisdiction || _jurisdiction == null)
                return null;
            var jurisdiction = await _jurisdiction.ForUserAsync(manager.UserId, cancellationToken);
            if (jurisdiction.WholeState)
                return null;

            lists ??= await _db.utblMstLists.AsNoTracking().ToListAsync(cancellationToken);
            var scope = new ManagerScope { Levels = LevelsAbove(list, lists) };
            var above = new HashSet<long>();
            foreach (var level in scope.Levels)
            {
                var allowed = new HashSet<long>(jurisdiction.Items.GetValueOrDefault(level.Code) ?? new HashSet<long>());
                if (above.Count > 0)
                    allowed.UnionWith(await ChildIdsAsync(level, above, cancellationToken));
                scope.LevelItems.Add(allowed);
                above = allowed;
            }

            var self = Self(list);
            var own = (jurisdiction.Items.GetValueOrDefault(self.Code) ?? new HashSet<long>()).ToList();
            if (own.Count > 0)
                scope.Items.UnionWith(await LevelQuery(self).Where(i => own.Contains(i.Id)).Select(i => i.Id).ToListAsync(cancellationToken));
            if (above.Count > 0)
                scope.Items.UnionWith(await ChildIdsAsync(self, above, cancellationToken));
            return scope;
        }

        /// <summary>A list's items with the query's filters (not sorted or paged); null when the list is not there for the user.</summary>
        private async Task<IQueryable<FixedMasters.Row>?> ItemsQueryAsync(MasterListItemQuery query, MasterListUser? manager, CancellationToken cancellationToken)
        {
            var lists = await _db.utblMstLists.AsNoTracking().ToListAsync(cancellationToken);
            var list = lists.FirstOrDefault(l => l.ListID == query.ListID);
            if (list == null || (manager != null && await ManagedListAsync(list.ListID, manager, cancellationToken) == null))
                return null;

            var search = query.Search?.Trim();
            var status = (string.IsNullOrWhiteSpace(query.Status) ? (query.IncludeInactive ? "all" : "active") : query.Status.Trim()).ToLowerInvariant();
            var items = RowsOf(list)
                .Where(i => query.ParentItemID == null || i.ParentId == query.ParentItemID)
                .Where(i => status != "active" || i.IsActive)
                .Where(i => status != "inactive" || !i.IsActive)
                .Where(i => string.IsNullOrEmpty(search) || i.Name.Contains(search) || (i.Code != null && i.Code.Contains(search)));

            // Under an item of any level above: down level by level to the items just above the list's
            var levels = LevelsAbove(list, lists);
            if (query.UnderLevel is { } under && query.UnderItemID is { } underId && under >= 0 && under < levels.Count)
            {
                var ids = new HashSet<long> { underId };
                for (var k = under + 1; k < levels.Count && ids.Count > 0; k++)
                    ids = await ChildIdsAsync(levels[k], ids, cancellationToken);
                var parents = ids.ToList();
                items = items.Where(i => i.ParentId != null && parents.Contains(i.ParentId.Value));
            }

            if (manager != null && await ScopeAsync(list, manager, cancellationToken, lists) is { } scope)
            {
                var allowed = scope.Items.ToList();
                items = items.Where(i => allowed.Contains(i.Id));
            }
            return items;
        }

        /// <summary>The list's own items as a level (a built-in master's table, or the list).</summary>
        private static MasterLevel Self(utblMstList list) =>
            list.BuiltIn != null ? new MasterLevel(list.BuiltIn, list.Name, true, null) : new MasterLevel(list.Code, list.Name, false, list.ListID);

        public async Task<string> ExportItemsAsync(MasterListItemQuery query, CancellationToken cancellationToken = default, MasterListUser? manager = null)
        {
            var items = await ItemsQueryAsync(query, manager, cancellationToken);
            var csv = new StringBuilder("Name,Code,Under,Active,Last updated\r\n");
            if (items == null)
                return csv.ToString();
            var rows = (await Sorted(items, query).Take(ExportLimit).ToListAsync(cancellationToken)).Select(r => ToItemDto(r, query.ListID)).ToList();
            await FillFixedParentNamesAsync(query.ListID, rows, cancellationToken);
            foreach (var row in rows)
            {
                csv.Append(Cell(row.Name)).Append(',').Append(Cell(row.Code)).Append(',').Append(Cell(row.ParentName)).Append(',')
                    .Append(row.IsActive ? "Yes" : "No").Append(',').Append(row.LastUpdatedOn?.ToString("yyyy-MM-dd HH:mm")).Append("\r\n");
            }
            return csv.ToString();
        }

        /// <summary>A CSV cell, quoted when needed; a leading = + - @ is escaped so a spreadsheet does not run it.</summary>
        private static string Cell(string? value)
        {
            if (string.IsNullOrEmpty(value))
                return string.Empty;
            if ("=+-@".Contains(value[0]))
                value = "'" + value;
            return value.IndexOfAny(new[] { ',', '"', '\r', '\n' }) >= 0 ? "\"" + value.Replace("\"", "\"\"") + "\"" : value;
        }

        public async Task<IReadOnlyList<MasterListItemDto>> GetLevelItemsAsync(MasterLevelItemQuery query, CancellationToken cancellationToken = default, MasterListUser? manager = null)
        {
            var lists = await _db.utblMstLists.AsNoTracking().ToListAsync(cancellationToken);
            var list = lists.FirstOrDefault(l => l.ListID == query.ListID);
            if (list == null || (manager != null && await ManagedListAsync(list.ListID, manager, cancellationToken) == null))
                return Array.Empty<MasterListItemDto>();
            var levels = LevelsAbove(list, lists);
            if (query.Level < 0 || query.Level >= levels.Count)
                return Array.Empty<MasterListItemDto>();

            var search = query.Search?.Trim();
            var items = LevelQuery(levels[query.Level]).Where(i => i.IsActive);
            if (query.ParentItemID is { } parentId && query.Level > 0)
                items = items.Where(i => i.ParentId == parentId);
            if (!string.IsNullOrEmpty(search))
                items = items.Where(i => i.Name.Contains(search));
            if (manager != null && await ScopeAsync(list, manager, cancellationToken, lists) is { } scope)
            {
                var allowed = scope.LevelItems[query.Level].ToList();
                items = items.Where(i => allowed.Contains(i.Id));
            }

            var rows = await items.OrderBy(i => i.Name).Take(Math.Clamp(query.Take, 1, 100)).ToListAsync(cancellationToken);
            return rows.Select(i => new MasterListItemDto { ItemID = i.Id, Name = i.Name, ParentItemID = i.ParentId, IsActive = i.IsActive }).ToList();
        }

        // ------------------------------------------------------------------ managers

        public async Task<IReadOnlyList<MasterListDto>> GetManagedListsAsync(MasterListUser user, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrEmpty(user.UserId))
                return Array.Empty<MasterListDto>();
            var ids = await ManagerRows(user).Select(m => m.ListID).Distinct().ToListAsync(cancellationToken);
            if (ids.Count == 0)
                return Array.Empty<MasterListDto>();
            var lists = await _db.utblMstLists.AsNoTracking().ToListAsync(cancellationToken);
            var counts = await _db.utblMstListItems.AsNoTracking()
                .Where(i => ids.Contains(i.ListID))
                .GroupBy(i => i.ListID)
                .Select(g => new { g.Key, Count = g.Count() })
                .ToDictionaryAsync(g => g.Key, g => g.Count, cancellationToken);

            var result = new List<MasterListDto>();
            foreach (var list in lists.Where(l => l.IsActive && ids.Contains(l.ListID)).OrderBy(l => l.SortOrder).ThenBy(l => l.Name))
            {
                var dto = ToDto(list, lists, list.BuiltIn != null ? await FixedMasters.Query(_db, list.BuiltIn).CountAsync(cancellationToken) : counts.GetValueOrDefault(list.ListID), 0);
                if (await ScopeAsync(list, user, cancellationToken, lists) is { } scope)
                    dto.ItemCount = scope.Items.Count;
                result.Add(dto);
            }
            return result;
        }

        public async Task<MasterListManagersDto?> GetManagersAsync(int listId, CancellationToken cancellationToken = default)
        {
            var lists = await _db.utblMstLists.AsNoTracking().ToListAsync(cancellationToken);
            var list = lists.FirstOrDefault(l => l.ListID == listId);
            if (list == null)
                return null;
            var rows = await _db.utblMstListManagers.AsNoTracking().Where(m => m.ListID == listId).ToListAsync(cancellationToken);
            var result = new MasterListManagersDto
            {
                ListID = listId,
                ByJurisdiction = list.ManagersByJurisdiction,
                CanUseJurisdiction = await CanUseJurisdictionAsync(list, lists, cancellationToken),
                Roles = rows.Where(r => r.RoleName != null).Select(r => r.RoleName!).OrderBy(r => r).ToList()
            };
            foreach (var userId in rows.Where(r => r.UserId != null).Select(r => r.UserId!))
            {
                var user = _jurisdiction == null ? null : await _jurisdiction.FindUserAsync(userId, cancellationToken);
                result.Users.Add(user ?? new MasterListManagerUserDto { UserId = userId, DisplayName = userId });
            }
            result.Users = result.Users.OrderBy(u => u.DisplayName, StringComparer.OrdinalIgnoreCase).ToList();
            return result;
        }

        /// <summary>The list, or a level above it, is a jurisdiction level: a manager's places can limit it.</summary>
        private async Task<bool> CanUseJurisdictionAsync(utblMstList list, List<utblMstList> lists, CancellationToken cancellationToken)
        {
            if (_jurisdiction == null)
                return false;
            var codes = (await _jurisdiction.LevelCodesAsync(cancellationToken)).ToHashSet(StringComparer.OrdinalIgnoreCase);
            return codes.Contains(Self(list).Code) || LevelsAbove(list, lists).Any(l => codes.Contains(l.Code));
        }

        public async Task<Result<MasterListManagersDto>> SaveManagersAsync(SaveMasterListManagersDto request, string userId, CancellationToken cancellationToken = default)
        {
            var lists = await _db.utblMstLists.ToListAsync(cancellationToken);
            var list = lists.FirstOrDefault(l => l.ListID == request.ListID);
            if (list == null)
                return Result<MasterListManagersDto>.Fail("The list was not found.");

            var roles = request.Roles.Where(r => !string.IsNullOrWhiteSpace(r)).Select(r => r.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            var userIds = request.UserIds.Where(u => !string.IsNullOrWhiteSpace(u)).Select(u => u.Trim()).Distinct().ToList();
            if (roles.Any(r => r.Length > 256) || userIds.Any(u => u.Length > 128))
                return Result<MasterListManagersDto>.Fail("A role or user is not valid.");
            if (_jurisdiction != null)
            {
                foreach (var id in userIds)
                {
                    if (await _jurisdiction.FindUserAsync(id, cancellationToken) == null)
                        return Result<MasterListManagersDto>.Fail($"User '{id}' was not found.");
                }
            }
            if (request.ByJurisdiction && !await CanUseJurisdictionAsync(list, lists, cancellationToken))
                return Result<MasterListManagersDto>.Fail($"Neither {list.Name} nor a level above it is a jurisdiction level (Workflows → Jurisdictions), so a manager's places cannot limit it.");

            _db.utblMstListManagers.RemoveRange(await _db.utblMstListManagers.Where(m => m.ListID == list.ListID).ToListAsync(cancellationToken));
            var now = DateTime.Now;
            _db.utblMstListManagers.AddRange(roles.Select(r => new utblMstListManager { ListID = list.ListID, RoleName = r, CreatedBy = userId, CreatedOn = now }));
            _db.utblMstListManagers.AddRange(userIds.Select(u => new utblMstListManager { ListID = list.ListID, UserId = u, CreatedBy = userId, CreatedOn = now }));
            list.ManagersByJurisdiction = request.ByJurisdiction;
            list.LastUpdatedBy = userId;
            list.TransDate = now;
            await _db.SaveChangesAsync(cancellationToken);
            return Result<MasterListManagersDto>.Succeed((await GetManagersAsync(list.ListID, cancellationToken))!,
                roles.Count + userIds.Count == 0 ? "Only administrators keep this list now." : "Managers saved.");
        }

        // ------------------------------------------------------------------ long lists in forms

        /// <summary>
        /// The rows a form's question may offer: a built-in master's rows (its code: district, disability-type, …), or an
        /// active list's items.
        /// </summary>
        private IQueryable<FixedMasters.Row> ChoiceRows(string code) =>
            FixedMasters.Find(code) != null
                ? FixedMasters.Rows(_db, code)
                : _db.utblMstListItems.AsNoTracking()
                    .Where(i => i.List.Code == code && i.List.IsActive && i.List.BuiltIn == null)
                    .Select(i => new FixedMasters.Row
                    {
                        Id = i.ItemID, Code = i.Code, Name = i.Name, ParentId = i.ParentMasterItemID ?? i.ParentItemID,
                        ParentName = null, SortOrder = i.SortOrder, IsActive = i.IsActive, AttributesJson = i.AttributesJson,
                        TransDate = i.TransDate, LastUpdatedBy = i.LastUpdatedBy
                    });

        private static MasterChoiceDto ToChoice(FixedMasters.Row r) => new() { Id = r.Id, Name = r.Code == null ? r.Name : r.Name + " - " + r.Code };

        public async Task<IReadOnlyList<MasterChoiceDto>> GetChoiceNamesAsync(string listCode, IReadOnlyCollection<long> itemIds, CancellationToken cancellationToken = default)
        {
            var code = (listCode ?? string.Empty).Trim().ToLowerInvariant();
            var ids = itemIds.Distinct().Take(200).ToList();
            if (ids.Count == 0)
                return Array.Empty<MasterChoiceDto>();
            return (await ChoiceRows(code).Where(i => ids.Contains(i.Id)).ToListAsync(cancellationToken)).Select(ToChoice).ToList();
        }

        public async Task<MasterChoicePage> GetChoicePageAsync(string listCode, IReadOnlyCollection<long> parentItemIds,
            IReadOnlyDictionary<string, IReadOnlyCollection<string>> attributeFilters, string? search, int skip, int take,
            CancellationToken cancellationToken = default)
        {
            take = take == int.MaxValue ? take : Math.Clamp(take, 1, 200);
            skip = Math.Max(0, skip);
            search = search?.Trim();
            var code = (listCode ?? string.Empty).Trim().ToLowerInvariant();
            var parents = parentItemIds.Distinct().Take(200).ToList();
            var items = ChoiceRows(code)
                .Where(i => i.IsActive && (parents.Count == 0 || (i.ParentId != null && parents.Contains(i.ParentId.Value))))
                .Where(i => string.IsNullOrEmpty(search) || i.Name.Contains(search) || (i.Code != null && i.Code.Contains(search)))
                .OrderBy(i => i.SortOrder).ThenBy(i => i.Name);

            var filters = attributeFilters.Where(f => !string.IsNullOrWhiteSpace(f.Key)).ToList();
            if (filters.Count > 0 || take == int.MaxValue)
            {
                // Extra fields are JSON: filtered here
                var matching = (await items.ToListAsync(cancellationToken))
                    .Where(i => filters.Count == 0 || Matches(MasterItemAttributes.Parse(i.AttributesJson), filters))
                    .ToList();
                return new MasterChoicePage { Total = matching.Count, Items = matching.Skip(skip).Take(take).Select(ToChoice).ToList() };
            }

            return new MasterChoicePage
            {
                Total = await items.CountAsync(cancellationToken),
                Items = (await items.Skip(skip).Take(take).ToListAsync(cancellationToken)).Select(ToChoice).ToList()
            };
        }
    }
}
