using Microsoft.EntityFrameworkCore;
using ATOGRegistration.Application.DTOs;
using ATOGRegistration.Domain.Entities;
using ATOGRegistration.Shared.Models;

namespace ATOGRegistration.Infrastructure.Services.Master
{
    /// <summary>
    /// Built-in masters shown as lists (District, Block, GPU, disability types, pension schemes, services receiving,
    /// caregiver types): their items are the rows of their own tables (<see cref="FixedMasters"/>), so the ids that
    /// applications, answers and dashboards keep never change. They have no codes and are deactivated, not deleted.
    /// </summary>
    public partial class MasterListService
    {
        private async Task<Result<MasterListItemDto>> SaveBuiltInItemAsync(utblMstList list, SaveMasterListItemDto request, string userId,
            MasterListUser? manager, CancellationToken cancellationToken)
        {
            var existing = request.ItemID == null ? null : await RowsOf(list).FirstOrDefaultAsync(r => r.Id == request.ItemID, cancellationToken);
            if (request.ItemID != null && existing == null)
                return Result<MasterListItemDto>.Fail("The item was not found.");

            var attributes = request.AttributesJson;
            if (manager != null)
            {
                // Extra fields (a caregiver type's "isPaid") are the administrators'
                attributes = existing?.AttributesJson;
                if (await ScopeAsync(list, manager, cancellationToken) is { } scope)
                {
                    var keepsParent = existing != null && existing.ParentId == request.ParentItemID;
                    if (existing != null && !scope.Items.Contains(existing.Id))
                        return Result<MasterListItemDto>.Fail("This item is outside your jurisdiction.");
                    if (!keepsParent && (request.ParentItemID == null || !scope.Parents.Contains(request.ParentItemID.Value)))
                        return Result<MasterListItemDto>.Fail(scope.Levels.Count == 0
                            ? "Only the items mapped to you can be kept here: ask an administrator to add new ones."
                            : $"Choose a {scope.Levels[^1].Name.ToLowerInvariant()} in your jurisdiction.");
                }
            }
            else
            {
                attributes = MasterItemAttributes.Normalize(attributes, out var attributesError);
                if (attributesError != null)
                    return Result<MasterListItemDto>.Fail(attributesError);
            }

            var (id, error) = await FixedMasters.StageAsync(_db, list.BuiltIn!, request.ItemID, (request.Name ?? string.Empty).Trim(), request.ParentItemID,
                request.IsActive, attributes, userId, cancellationToken);
            if (error != null)
                return Result<MasterListItemDto>.Fail(error);
            await _db.SaveChangesAsync(cancellationToken);

            var saved = await RowsOf(list).FirstAsync(r => r.Id == id!(), cancellationToken);
            return Result<MasterListItemDto>.Succeed(ToItemDto(saved, list.ListID), "Saved.");
        }

        /// <summary>Rows "Name, Parent" (a block's district, a GPU's block: its id or name); the same name under the same parent is updated.</summary>
        private async Task<Result<MasterListImportResult>> ImportBuiltInAsync(utblMstList list, ImportMasterListItemsDto request, string userId,
            ManagerScope? scope, CancellationToken cancellationToken)
        {
            var master = FixedMasters.Find(list.BuiltIn)!;
            var parentMaster = FixedMasters.Find(master.ParentCode);
            var parents = parentMaster == null
                ? new List<FixedMasters.Item>()
                : await FixedMasters.ItemsAsync(_db, parentMaster.Code, cancellationToken: cancellationToken);
            if (scope != null)
                parents = parents.Where(p => scope.Parents.Contains(p.Id)).ToList();
            var existing = await RowsOf(list).ToListAsync(cancellationToken);
            var seen = new HashSet<(long?, string)>();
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
                var parentText = cells.ElementAtOrDefault(1);
                if (lineNumber == 1 && name.Equals("name", StringComparison.OrdinalIgnoreCase))
                    continue;
                if (name.Length == 0 || name.Length > FixedMasters.NameLength(master.Code))
                {
                    result.Errors.Add($"Line {lineNumber}: a name of up to {FixedMasters.NameLength(master.Code)} characters is needed.");
                    continue;
                }

                long? parentId = null;
                if (parentMaster != null)
                {
                    var matches = parents.Where(p => p.Id.ToString() == parentText).ToList();
                    if (matches.Count == 0)
                        matches = parents.Where(p => string.Equals(p.Name, parentText, StringComparison.OrdinalIgnoreCase)).ToList();
                    if (matches.Count != 1)
                    {
                        result.Errors.Add(matches.Count == 0
                            ? $"Line {lineNumber}: \"{parentText}\" is not a {parentMaster.Name.ToLowerInvariant()}" + (scope != null ? " in your jurisdiction" : string.Empty) + " (give its id or name in the second column)."
                            : $"Line {lineNumber}: several {parentMaster.Name.ToLowerInvariant()}s are called \"{parentText}\": give its id instead.");
                        continue;
                    }
                    parentId = matches[0].Id;
                }
                if (!seen.Add((parentId, name.ToLowerInvariant())))
                {
                    result.Errors.Add($"Line {lineNumber}: \"{name}\" is listed twice.");
                    continue;
                }

                var item = existing.FirstOrDefault(e => e.ParentId == parentId && string.Equals(e.Name, name, StringComparison.OrdinalIgnoreCase));
                if (scope != null && (item == null ? parentMaster == null : !scope.Items.Contains(item.Id)))
                {
                    result.Errors.Add($"Line {lineNumber}: \"{name}\" is outside your jurisdiction.");
                    continue;
                }
                var (_, error) = await FixedMasters.StageAsync(_db, master.Code, item?.Id, item?.Name ?? name, parentId, true, item?.AttributesJson, userId, cancellationToken);
                if (error != null)
                {
                    result.Errors.Add($"Line {lineNumber}: {error}");
                    continue;
                }
                if (item == null)
                    result.Added++;
                else
                    result.Updated++;
            }

            if (request.DryRun)
            {
                _db.ChangeTracker.Clear();
                return Result<MasterListImportResult>.Succeed(result,
                    $"{result.Added} to add, {result.Updated} to update" + (result.Errors.Count > 0 ? $", {result.Errors.Count} line(s) to skip." : "."));
            }
            await _db.SaveChangesAsync(cancellationToken);
            return Result<MasterListImportResult>.Succeed(result,
                $"{result.Added} added, {result.Updated} updated" + (result.Errors.Count > 0 ? $", {result.Errors.Count} line(s) skipped." : "."));
        }
    }
}
