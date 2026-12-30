using Microsoft.EntityFrameworkCore;
using ATOGRegistration.Application.DTOs;
using ATOGRegistration.Application.Interfaces.Master;
using ATOGRegistration.Domain.Entities;
using ATOGRegistration.Infrastructure.Data;
using ATOGRegistration.Shared.Models;
using System.Text.RegularExpressions;

namespace ATOGRegistration.Infrastructure.Services.Master
{
    /// <summary>Master lists and their items (see <see cref="IMasterListService"/>).</summary>
    public partial class MasterListService : IMasterListService
    {
        private static readonly Regex ListCode = new("^[a-z][a-z0-9_-]{1,49}$", RegexOptions.Compiled);

        /// <summary>Codes of the fixed masters (a list cannot take them).</summary>
        private static readonly HashSet<string> Reserved = new(FixedMasters.All.Select(m => m.Code));

        private readonly ApplicationDbContext _db;
        private readonly IMasterJurisdictionSource? _jurisdiction;

        public MasterListService(ApplicationDbContext db, IMasterJurisdictionSource? jurisdiction = null)
        {
            _db = db;
            _jurisdiction = jurisdiction;
        }

        // ------------------------------------------------------------------ lists

        public async Task<IReadOnlyList<MasterListDto>> GetListsAsync(CancellationToken cancellationToken = default)
        {
            var counts = await _db.utblMstListItems.AsNoTracking()
                .GroupBy(i => i.ListID)
                .Select(g => new { g.Key, Count = g.Count() })
                .ToDictionaryAsync(g => g.Key, g => g.Count, cancellationToken);
            var managers = await _db.utblMstListManagers.AsNoTracking()
                .GroupBy(m => m.ListID)
                .Select(g => new { g.Key, Count = g.Count() })
                .ToDictionaryAsync(g => g.Key, g => g.Count, cancellationToken);
            var lists = await _db.utblMstLists.AsNoTracking().ToListAsync(cancellationToken);
            foreach (var builtIn in lists.Where(l => l.BuiltIn != null))
                counts[builtIn.ListID] = await FixedMasters.Query(_db, builtIn.BuiltIn!).CountAsync(cancellationToken);
            return lists
                .Select(l => ToDto(l, lists, counts.GetValueOrDefault(l.ListID), managers.GetValueOrDefault(l.ListID)))
                .OrderBy(l => l.SortOrder).ThenBy(l => l.Name)
                .ToList();
        }

        public async Task<Result<MasterListDto>> SaveListAsync(SaveMasterListDto request, string userId, CancellationToken cancellationToken = default)
        {
            var lists = await _db.utblMstLists.ToListAsync(cancellationToken);
            var list = request.ListID == null ? null : lists.FirstOrDefault(l => l.ListID == request.ListID);
            if (request.ListID != null && list == null)
                return Result<MasterListDto>.Fail("The list was not found.");

            var code = (request.Code ?? string.Empty).Trim().ToLowerInvariant();
            var name = (request.Name ?? string.Empty).Trim();
            if (list?.BuiltIn != null)
            {
                // A built-in master keeps its code, place and table: only its name and order change
                if (name.Length is 0 or > 100)
                    return Result<MasterListDto>.Fail("Enter the list's name.");
                list.Name = name;
                list.SortOrder = request.SortOrder;
                list.LastUpdatedBy = userId;
                list.TransDate = DateTime.Now;
                await _db.SaveChangesAsync(cancellationToken);
                return Result<MasterListDto>.Succeed((await GetListsAsync(cancellationToken)).First(l => l.ListID == list.ListID), "List saved.");
            }
            // Under a built-in master's list: under that master
            if (request.ParentListID != null && lists.FirstOrDefault(l => l.ListID == request.ParentListID)?.BuiltIn is { } underBuiltIn)
            {
                request.ParentListID = null;
                request.ParentMaster = underBuiltIn;
            }
            if (!ListCode.IsMatch(code))
                return Result<MasterListDto>.Fail("The code is 2-50 lowercase letters, digits, '-' or '_', starting with a letter (e.g. forest-range).");
            if (name.Length is 0 or > 100)
                return Result<MasterListDto>.Fail("Enter the list's name, e.g. Forest range.");
            if (Reserved.Contains(code))
                return Result<MasterListDto>.Fail($"\"{code}\" is the code of a built-in master; choose another.");
            if (lists.Any(l => l.Code == code && l.ListID != list?.ListID))
                return Result<MasterListDto>.Fail($"Another list already has the code \"{code}\".");
            var parentMaster = FixedMasters.Find(request.ParentMaster);
            if (!string.IsNullOrWhiteSpace(request.ParentMaster) && parentMaster == null)
                return Result<MasterListDto>.Fail("Choose the master it sits under.");
            if (parentMaster != null && request.ParentListID != null)
                return Result<MasterListDto>.Fail("A list sits under one master: a fixed master or another list.");
            if (request.ParentListID != null)
            {
                // The parent must exist and must not be the list or a list under it
                var parent = lists.FirstOrDefault(l => l.ListID == request.ParentListID);
                if (parent == null)
                    return Result<MasterListDto>.Fail("Choose the list it sits under.");
                for (var current = parent; current != null; current = lists.FirstOrDefault(l => l.ListID == current.ParentListID))
                {
                    if (list != null && current.ListID == list.ListID)
                        return Result<MasterListDto>.Fail("A list cannot sit under itself or under a list below it.");
                }
            }

            if (list == null)
            {
                list = new utblMstList();
                _db.utblMstLists.Add(list);
            }
            else if ((list.ParentListID != request.ParentListID || list.ParentMaster != parentMaster?.Code)
                && await _db.utblMstListItems.AnyAsync(i => i.ListID == list.ListID, cancellationToken))
            {
                return Result<MasterListDto>.Fail("The list above cannot change once the list has items.");
            }
            else if (list.Code != code && await _db.utblMstListItems.AnyAsync(i => i.ListID == list.ListID, cancellationToken))
            {
                // Forms and the workflow refer to the code
                return Result<MasterListDto>.Fail("The code cannot change once the list has items.");
            }

            list.Code = code;
            list.Name = name;
            list.ParentListID = request.ParentListID;
            list.ParentMaster = parentMaster?.Code;
            list.SortOrder = request.SortOrder;
            list.IsActive = request.IsActive;
            list.LastUpdatedBy = userId;
            list.TransDate = DateTime.Now;
            await _db.SaveChangesAsync(cancellationToken);
            return Result<MasterListDto>.Succeed((await GetListsAsync(cancellationToken)).First(l => l.ListID == list.ListID), "List saved.");
        }

        public async Task<Result> DeleteListAsync(int listId, CancellationToken cancellationToken = default)
        {
            var list = await _db.utblMstLists.FirstOrDefaultAsync(l => l.ListID == listId, cancellationToken);
            if (list == null)
                return Result.Fail("The list was not found.");
            if (list.BuiltIn != null)
                return Result.Fail($"{list.Name} is a built-in master: it cannot be deleted.");
            if (await _db.utblMstLists.AnyAsync(l => l.ParentListID == listId, cancellationToken))
                return Result.Fail("Other lists sit under it: delete or move them first.");
            if (await _db.utblMstListItems.AnyAsync(i => i.ListID == listId, cancellationToken))
                return Result.Fail("It has items: delete them first, or deactivate the list.");
            _db.utblMstLists.Remove(list);
            await _db.SaveChangesAsync(cancellationToken);
            return Result.Succeed("List deleted.");
        }

        public IReadOnlyList<MasterParentDto> GetFixedMasters() =>
            FixedMasters.All.Select(m => new MasterParentDto { Code = m.Code, Name = m.Name, ParentCode = m.ParentCode }).ToList();

        public async Task<IReadOnlyList<MasterListItemDto>> GetFixedMasterItemsAsync(string code, CancellationToken cancellationToken = default)
        {
            var master = FixedMasters.Find(code);
            if (master == null)
                return Array.Empty<MasterListItemDto>();
            var items = await FixedMasters.ItemsAsync(_db, master.Code, cancellationToken: cancellationToken);
            var parentNames = master.ParentCode == null
                ? new Dictionary<long, string>()
                : (await FixedMasters.ItemsAsync(_db, master.ParentCode, cancellationToken: cancellationToken)).ToDictionary(p => p.Id, p => p.Name);
            return items.Where(i => i.IsActive)
                .Select(i => new MasterListItemDto
                {
                    ItemID = i.Id, Name = i.Name, IsActive = i.IsActive, ParentItemID = i.ParentId,
                    ParentName = i.ParentId is { } p ? parentNames.GetValueOrDefault(p) : null
                })
                .ToList();
        }

        // ------------------------------------------------------------------ items

        public async Task<MasterListItemPage> GetItemsAsync(MasterListItemQuery query, CancellationToken cancellationToken = default, MasterListUser? manager = null)
        {
            var page = Math.Max(1, query.Page);
            var size = Math.Clamp(query.PageSize, 1, 500);
            var items = await ItemsQueryAsync(query, manager, cancellationToken);
            if (items == null)
                return new MasterListItemPage();

            var total = await items.CountAsync(cancellationToken);
            var rows = (await Sorted(items, query)
                .Skip((page - 1) * size)
                .Take(size)
                .ToListAsync(cancellationToken))
                .Select(r => ToItemDto(r, query.ListID))
                .ToList();
            await FillFixedParentNamesAsync(query.ListID, rows, cancellationToken);
            return new MasterListItemPage { Items = rows, Total = total };
        }

        private static MasterListItemDto ToItemDto(FixedMasters.Row r, int listId) => new()
        {
            ItemID = r.Id, ListID = listId, ParentItemID = r.ParentId, ParentName = r.ParentName,
            Code = r.Code, Name = r.Name, SortOrder = r.SortOrder, IsActive = r.IsActive, AttributesJson = r.AttributesJson,
            LastUpdatedOn = r.TransDate, LastUpdatedBy = r.LastUpdatedBy
        };

        /// <summary>A list's items as rows (translated to SQL): a built-in master's table, or the list's items.</summary>
        private IQueryable<FixedMasters.Row> RowsOf(utblMstList list) =>
            list.BuiltIn != null
                ? FixedMasters.Rows(_db, list.BuiltIn)
                : _db.utblMstListItems.AsNoTracking()
                    .Where(i => i.ListID == list.ListID)
                    .Select(i => new FixedMasters.Row
                    {
                        Id = i.ItemID, Code = i.Code, Name = i.Name, ParentId = i.ParentMasterItemID ?? i.ParentItemID,
                        ParentName = i.ParentItem != null ? i.ParentItem.Name : null, SortOrder = i.SortOrder, IsActive = i.IsActive,
                        AttributesJson = i.AttributesJson, TransDate = i.TransDate, LastUpdatedBy = i.LastUpdatedBy
                    });

        private static IQueryable<FixedMasters.Row> Sorted(IQueryable<FixedMasters.Row> items, MasterListItemQuery query) =>
            (query.Sort ?? string.Empty).ToLowerInvariant() switch
            {
                "name" => query.Descending ? items.OrderByDescending(i => i.Name) : items.OrderBy(i => i.Name),
                "code" => query.Descending ? items.OrderByDescending(i => i.Code).ThenBy(i => i.Name) : items.OrderBy(i => i.Code).ThenBy(i => i.Name),
                "updated" => query.Descending ? items.OrderByDescending(i => i.TransDate) : items.OrderBy(i => i.TransDate),
                _ => query.Descending ? items.OrderByDescending(i => i.SortOrder).ThenByDescending(i => i.Name) : items.OrderBy(i => i.SortOrder).ThenBy(i => i.Name)
            };

        /// <summary>Under a fixed master: its items' names (a list's parent names come with the query).</summary>
        private async Task FillFixedParentNamesAsync(int listId, List<MasterListItemDto> rows, CancellationToken cancellationToken)
        {
            var parentMaster = await _db.utblMstLists.AsNoTracking().Where(l => l.ListID == listId).Select(l => l.ParentMaster).FirstOrDefaultAsync(cancellationToken);
            if (parentMaster == null)
                return;
            var ids = rows.Where(r => r.ParentItemID != null).Select(r => r.ParentItemID!.Value).Distinct().ToList();
            var names = (await FixedMasters.ItemsAsync(_db, parentMaster, ids, cancellationToken)).ToDictionary(m => m.Id, m => m.Name);
            foreach (var row in rows)
                row.ParentName = row.ParentItemID is { } id ? names.GetValueOrDefault(id) : null;
        }

        public async Task<Result<MasterListItemDto>> SaveItemAsync(SaveMasterListItemDto request, string userId, CancellationToken cancellationToken = default, MasterListUser? manager = null)
        {
            var list = manager == null
                ? await _db.utblMstLists.AsNoTracking().FirstOrDefaultAsync(l => l.ListID == request.ListID, cancellationToken)
                : await ManagedListAsync(request.ListID, manager, cancellationToken);
            if (list == null)
                return Result<MasterListItemDto>.Fail("The list was not found.");
            if (list.BuiltIn != null)
                return await SaveBuiltInItemAsync(list, request, userId, manager, cancellationToken);
            var item = request.ItemID == null ? null : await _db.utblMstListItems.FirstOrDefaultAsync(i => i.ItemID == request.ItemID && i.ListID == list.ListID, cancellationToken);
            if (request.ItemID != null && item == null)
                return Result<MasterListItemDto>.Fail("The item was not found.");

            if (manager != null)
            {
                // Order and extra fields are the administrators'
                request.SortOrder = item?.SortOrder ?? 0;
                request.AttributesJson = item?.AttributesJson;
                var scope = await ScopeAsync(list, manager, cancellationToken);
                if (scope != null)
                {
                    var keepsParent = item != null && (item.ParentMasterItemID ?? item.ParentItemID) == request.ParentItemID;
                    if (item != null && !scope.Items.Contains(item.ItemID))
                        return Result<MasterListItemDto>.Fail("This item is outside your jurisdiction.");
                    if (!keepsParent && (request.ParentItemID == null || !scope.Parents.Contains(request.ParentItemID.Value)))
                        return Result<MasterListItemDto>.Fail(scope.Levels.Count == 0
                            ? "Only the items mapped to you can be kept here: ask an administrator to add new ones."
                            : $"Choose a {scope.Levels[^1].Name.ToLowerInvariant()} in your jurisdiction.");
                }
            }

            var name = (request.Name ?? string.Empty).Trim();
            var code = string.IsNullOrWhiteSpace(request.Code) ? null : request.Code.Trim();
            if (name.Length is 0 or > 200)
                return Result<MasterListItemDto>.Fail("Enter the name (at most 200 characters).");
            if (code?.Length > 50)
                return Result<MasterListItemDto>.Fail("The code is at most 50 characters.");
            var attributes = MasterItemAttributes.Normalize(request.AttributesJson, out var attributesError);
            if (attributesError != null)
                return Result<MasterListItemDto>.Fail(attributesError);
            var parentMaster = FixedMasters.Find(list.ParentMaster);
            if (list.ParentListID == null && parentMaster == null && request.ParentItemID != null)
                return Result<MasterListItemDto>.Fail($"{list.Name} is a top list: its items sit under nothing.");
            if (parentMaster != null)
            {
                if (request.ParentItemID == null)
                    return Result<MasterListItemDto>.Fail($"Choose the {parentMaster.Name.ToLowerInvariant()} it sits under.");
                if ((await FixedMasters.ItemsAsync(_db, parentMaster.Code, new[] { request.ParentItemID.Value }, cancellationToken)).Count == 0)
                    return Result<MasterListItemDto>.Fail($"What it sits under must be a {parentMaster.Name.ToLowerInvariant()}.");
            }
            else if (list.ParentListID != null)
            {
                if (request.ParentItemID == null)
                    return Result<MasterListItemDto>.Fail("Choose what it sits under.");
                if (!await _db.utblMstListItems.AnyAsync(i => i.ItemID == request.ParentItemID && i.ListID == list.ParentListID, cancellationToken))
                    return Result<MasterListItemDto>.Fail("What it sits under must be an item of the list above.");
            }
            if (code != null && await _db.utblMstListItems.AnyAsync(i => i.ListID == list.ListID && i.Code == code && i.ItemID != (item == null ? 0 : item.ItemID), cancellationToken))
                return Result<MasterListItemDto>.Fail($"Another item of {list.Name} already has the code \"{code}\".");

            if (item == null)
            {
                item = new utblMstListItem { ListID = list.ListID };
                _db.utblMstListItems.Add(item);
            }
            item.ParentItemID = parentMaster == null ? request.ParentItemID : null;
            item.ParentMasterItemID = parentMaster == null ? null : request.ParentItemID;
            item.Name = name;
            item.Code = code;
            item.SortOrder = request.SortOrder;
            item.IsActive = request.IsActive;
            item.AttributesJson = attributes;
            item.LastUpdatedBy = userId;
            item.TransDate = DateTime.Now;
            await _db.SaveChangesAsync(cancellationToken);

            return Result<MasterListItemDto>.Succeed(new MasterListItemDto
            {
                ItemID = item.ItemID, ListID = item.ListID, ParentItemID = item.ParentMasterItemID ?? item.ParentItemID, Code = item.Code, Name = item.Name,
                SortOrder = item.SortOrder, IsActive = item.IsActive, AttributesJson = item.AttributesJson, LastUpdatedOn = item.TransDate, LastUpdatedBy = item.LastUpdatedBy
            }, "Saved.");
        }

        public async Task<Result> DeleteItemAsync(long itemId, CancellationToken cancellationToken = default, int? listId = null)
        {
            // A built-in master's ids are its own table's: never confused with a list item's
            if (listId != null && await _db.utblMstLists.AnyAsync(l => l.ListID == listId && l.BuiltIn != null, cancellationToken))
                return Result.Fail("Items of a built-in master are not deleted (applications keep them): deactivate it instead.");
            var item = await _db.utblMstListItems.FirstOrDefaultAsync(i => i.ItemID == itemId && (listId == null || i.ListID == listId), cancellationToken);
            if (item == null)
                return Result.Fail("The item was not found.");
            if (await _db.utblMstListItems.AnyAsync(i => i.ParentItemID == itemId, cancellationToken))
                return Result.Fail("Other items sit under it: delete or move them first, or deactivate it.");
            _db.utblMstListItems.Remove(item);
            await _db.SaveChangesAsync(cancellationToken);
            return Result.Succeed("Deleted.");
        }

        public async Task<Result<MasterListImportResult>> ImportItemsAsync(ImportMasterListItemsDto request, string userId, CancellationToken cancellationToken = default, MasterListUser? manager = null)
        {
            var list = manager == null
                ? await _db.utblMstLists.AsNoTracking().FirstOrDefaultAsync(l => l.ListID == request.ListID, cancellationToken)
                : await ManagedListAsync(request.ListID, manager, cancellationToken);
            if (list == null)
                return Result<MasterListImportResult>.Fail("The list was not found.");
            var scope = manager == null ? null : await ScopeAsync(list, manager, cancellationToken);
            if (list.BuiltIn != null)
                return await ImportBuiltInAsync(list, request, userId, scope, cancellationToken);

            // The items above: of the parent list (code or name), or of the fixed master (id or name)
            var parentMaster = FixedMasters.Find(list.ParentMaster);
            var parents = parentMaster != null
                ? (await FixedMasters.ItemsAsync(_db, parentMaster.Code, cancellationToken: cancellationToken))
                    .Select(m => (Id: m.Id, Code: (string?)m.Id.ToString(), m.Name)).ToList()
                : list.ParentListID == null
                    ? new List<(long Id, string? Code, string Name)>()
                    : (await _db.utblMstListItems.AsNoTracking().Where(i => i.ListID == list.ParentListID).ToListAsync(cancellationToken))
                        .Select(i => (Id: i.ItemID, i.Code, i.Name)).ToList();
            if (scope != null)
                parents = parents.Where(p => scope.Parents.Contains(p.Id)).ToList();
            var existing = await _db.utblMstListItems.Where(i => i.ListID == list.ListID).ToListAsync(cancellationToken);
            var result = new MasterListImportResult();
            var lineNumber = 0;

            foreach (var raw in (request.Text ?? string.Empty).Split('\n'))
            {
                lineNumber++;
                var line = raw.TrimEnd('\r');
                if (string.IsNullOrWhiteSpace(line))
                    continue;
                var cells = (line.Contains('\t') ? line.Split('\t') : line.Split(',')).Select(c => c.Trim().Trim('"').Trim()).ToArray();
                var name = cells.ElementAtOrDefault(0) ?? string.Empty;
                var code = string.IsNullOrWhiteSpace(cells.ElementAtOrDefault(1)) ? null : cells[1];
                var parentText = cells.ElementAtOrDefault(2);

                // A heading row ("Name, Code, Parent") is skipped
                if (lineNumber == 1 && name.Equals("name", StringComparison.OrdinalIgnoreCase))
                    continue;
                if (name.Length is 0 or > 200 || code?.Length > 50)
                {
                    result.Errors.Add($"Line {lineNumber}: a name (up to 200 characters) and an optional code (up to 50) are needed.");
                    continue;
                }

                long? parentId = null;
                if (list.ParentListID != null || parentMaster != null)
                {
                    var matches = parents.Where(p => string.Equals(p.Code, parentText, StringComparison.OrdinalIgnoreCase)).ToList();
                    if (matches.Count == 0)
                        matches = parents.Where(p => string.Equals(p.Name, parentText, StringComparison.OrdinalIgnoreCase)).ToList();
                    if (matches.Count != 1)
                    {
                        result.Errors.Add(matches.Count == 0
                            ? $"Line {lineNumber}: \"{parentText}\" is not an item of the {(parentMaster?.Name ?? "list").ToLowerInvariant()} above (give its {(parentMaster == null ? "code" : "id")} or name in the third column)."
                            : $"Line {lineNumber}: several items above are called \"{parentText}\": give its code instead.");
                        continue;
                    }
                    parentId = matches[0].Id;
                }

                var item = (code == null ? null : existing.FirstOrDefault(i => string.Equals(i.Code, code, StringComparison.OrdinalIgnoreCase)))
                    ?? existing.FirstOrDefault(i => (parentMaster == null ? i.ParentItemID : i.ParentMasterItemID) == parentId
                        && string.Equals(i.Name, name, StringComparison.OrdinalIgnoreCase));
                if (code != null && existing.Any(i => i != item && string.Equals(i.Code, code, StringComparison.OrdinalIgnoreCase)))
                {
                    result.Errors.Add($"Line {lineNumber}: the code \"{code}\" is already used by another item.");
                    continue;
                }
                if (scope != null && (item == null ? !(parentId is { } p && scope.Parents.Contains(p)) : item.ItemID != 0 && !scope.Items.Contains(item.ItemID)))
                {
                    result.Errors.Add($"Line {lineNumber}: \"{name}\" is outside your jurisdiction.");
                    continue;
                }

                if (item == null)
                {
                    item = new utblMstListItem { ListID = list.ListID, SortOrder = existing.Count };
                    _db.utblMstListItems.Add(item);
                    existing.Add(item);
                    result.Added++;
                }
                else
                {
                    result.Updated++;
                }
                item.Name = name;
                item.Code = code ?? item.Code;
                item.ParentItemID = parentMaster == null ? parentId : null;
                item.ParentMasterItemID = parentMaster == null ? null : parentId;
                item.IsActive = true;
                item.LastUpdatedBy = userId;
                item.TransDate = DateTime.Now;
            }

            if (request.DryRun)
            {
                // Nothing checked is kept: the rows added or changed above are forgotten
                _db.ChangeTracker.Clear();
                return Result<MasterListImportResult>.Succeed(result,
                    $"{result.Added} to add, {result.Updated} to update" + (result.Errors.Count > 0 ? $", {result.Errors.Count} line(s) to skip." : "."));
            }
            await _db.SaveChangesAsync(cancellationToken);
            return Result<MasterListImportResult>.Succeed(result,
                $"{result.Added} added, {result.Updated} updated" + (result.Errors.Count > 0 ? $", {result.Errors.Count} line(s) skipped." : "."));
        }

        public async Task<IReadOnlyList<MasterChoiceDto>> GetChoicesAsync(string listCode, IReadOnlyCollection<long> parentItemIds,
            IReadOnlyDictionary<string, IReadOnlyCollection<string>> attributeFilters, CancellationToken cancellationToken = default) =>
            (await GetChoicePageAsync(listCode, parentItemIds, attributeFilters, null, 0, int.MaxValue, cancellationToken)).Items;

        /// <summary>Every filter holds: the item's field (a value or a list) has one of the wanted values (case-insensitive).</summary>
        private static bool Matches(System.Text.Json.Nodes.JsonObject fields, List<KeyValuePair<string, IReadOnlyCollection<string>>> filters)
        {
            foreach (var (key, wanted) in filters)
            {
                var field = fields.FirstOrDefault(f => string.Equals(f.Key, key, StringComparison.OrdinalIgnoreCase)).Value;
                var values = field is System.Text.Json.Nodes.JsonArray list ? list.Select(Text) : new[] { Text(field) };
                if (!values.Any(v => v != null && wanted.Contains(v, StringComparer.OrdinalIgnoreCase)))
                    return false;
            }
            return true;
        }

        private static string? Text(System.Text.Json.Nodes.JsonNode? node) =>
            node is System.Text.Json.Nodes.JsonValue value
                ? value.TryGetValue<string>(out var s) ? s.Trim() : value.ToJsonString().Trim('"')
                : null;

        public async Task<IReadOnlyList<MasterChoiceDto>> GetChoicesAsync(string listCode, long? parentItemId, CancellationToken cancellationToken = default) =>
            await GetChoicesAsync(listCode, parentItemId == null ? Array.Empty<long>() : new[] { parentItemId.Value },
                new Dictionary<string, IReadOnlyCollection<string>>(), cancellationToken);
    }
}
