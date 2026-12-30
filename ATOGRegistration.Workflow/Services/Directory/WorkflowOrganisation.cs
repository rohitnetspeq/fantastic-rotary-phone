using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ATOGRegistration.Workflow.Data;
using ATOGRegistration.Workflow.Interfaces;
using ATOGRegistration.Workflow.Interfaces.Adapters;
using ATOGRegistration.Workflow.Models.Constants;
using ATOGRegistration.Workflow.Models.Dtos;
using ATOGRegistration.Workflow.Models.Dtos.Adapters;
using ATOGRegistration.Workflow.Models.Dtos.Directory;
using ATOGRegistration.Workflow.Models.Dtos.Graph;
using ATOGRegistration.Workflow.Models.Entities;
using ATOGRegistration.Workflow.Models.Enums;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace ATOGRegistration.Workflow.Services.Directory
{
    /// <summary>
    /// Departments / sections (a tree) and designations, copied read-only from the master lists, and each user's
    /// postings (Jurisdictions → Postings). Works with every directory (host, built-in, sign-on): users come from the
    /// directory, postings are kept by the workflow.
    /// </summary>
    public class WorkflowOrganisation : IWorkflowOrganisation
    {
        private const int MaxPageSize = 100;
        private static readonly Regex CodePattern = new("^[A-Za-z0-9_.-]{1,50}$", RegexOptions.Compiled);

        private readonly WorkflowDbContext _db;
        private readonly IWorkflowDirectory _directory;
        private readonly IWorkflowMasterCatalog? _masters;
        private readonly WorkflowOrganisationOptions _options;

        public WorkflowOrganisation(WorkflowDbContext db, IWorkflowDirectory directory, IEnumerable<IWorkflowMasterCatalog> masters,
            IOptions<WorkflowOrganisationOptions> options)
        {
            _db = db;
            _directory = directory;
            _masters = masters.FirstOrDefault();
            _options = options.Value;
        }

        // ------------------------------------------------------------------ units

        public async Task<IReadOnlyList<OrgUnitDto>> ListUnitsAsync(bool includeInactive = true, CancellationToken cancellationToken = default)
        {
            var units = await _db.utblWfOrgUnits.AsNoTracking().ToListAsync(cancellationToken);
            var counts = await _db.utblWfUserPostings.AsNoTracking()
                .Where(p => p.OrgUnitId != null)
                .GroupBy(p => p.OrgUnitId!.Value)
                .Select(g => new { g.Key, Users = g.Select(p => p.UserId).Distinct().Count() })
                .ToDictionaryAsync(x => x.Key, x => x.Users, cancellationToken);

            // Depth-first, so each unit is listed under its parent
            var result = new List<OrgUnitDto>();
            void Add(int? parentId, string path, int depth)
            {
                foreach (var unit in units.Where(u => u.ParentId == parentId).OrderBy(u => u.SortOrder).ThenBy(u => u.Name))
                {
                    var unitPath = string.IsNullOrEmpty(path) ? unit.Name : path + " › " + unit.Name;
                    if (includeInactive || unit.IsActive)
                    {
                        result.Add(new OrgUnitDto
                        {
                            Id = unit.Id, Code = unit.Code, Name = unit.Name, Kind = unit.Kind, ParentId = unit.ParentId,
                            Path = unitPath, Depth = depth, SortOrder = unit.SortOrder, IsActive = unit.IsActive,
                            UserCount = counts.GetValueOrDefault(unit.Id)
                        });
                    }
                    if (depth < 20)
                        Add(unit.Id, unitPath, depth + 1);
                }
            }
            Add(null, string.Empty, 0);
            return result;
        }

        // ------------------------------------------------------------------ designations

        public async Task<IReadOnlyList<DesignationDto>> ListDesignationsAsync(bool includeInactive = true, CancellationToken cancellationToken = default)
        {
            var counts = await _db.utblWfUserPostings.AsNoTracking()
                .Where(p => p.DesignationId != null)
                .GroupBy(p => p.DesignationId!.Value)
                .Select(g => new { g.Key, Users = g.Select(p => p.UserId).Distinct().Count() })
                .ToDictionaryAsync(x => x.Key, x => x.Users, cancellationToken);

            var designations = await _db.utblWfDesignations.AsNoTracking()
                .Where(d => includeInactive || d.IsActive)
                .OrderBy(d => d.SortOrder).ThenByDescending(d => d.Level).ThenBy(d => d.Name)
                .ToListAsync(cancellationToken);

            return designations.Select(d => new DesignationDto
            {
                Id = d.Id, Code = d.Code, Name = d.Name, Level = d.Level, SortOrder = d.SortOrder, IsActive = d.IsActive,
                UserCount = counts.GetValueOrDefault(d.Id)
            }).ToList();
        }

        // ------------------------------------------------------------------ copy from the masters

        public async Task<WorkflowResult<OrganisationSyncResult>> SyncFromMastersAsync(CancellationToken cancellationToken = default)
        {
            var result = new OrganisationSyncResult();
            if (_masters == null)
            {
                result.Notes.Add("The host lists no masters: departments, sections and designations are not synced.");
                return WorkflowResult<OrganisationSyncResult>.Ok(result, result.Notes[0]);
            }

            var lists = await _masters.GetListsAsync(cancellationToken);
            var unitLists = UnitLists(lists, _options.UnitList);
            var designationList = lists.FirstOrDefault(l => SameCode(l.Code, _options.DesignationList));
            result.UnitLists = unitLists.Select(l => l.Name).ToList();
            result.DesignationList = designationList?.Name;
            if (unitLists.Count == 0)
                result.Notes.Add($"There is no master list '{_options.UnitList}' for departments yet (Admin → Masters → Master lists).");
            if (designationList == null)
                result.Notes.Add($"There is no master list '{_options.DesignationList}' for designations yet (Admin → Masters → Master lists).");

            await SyncUnitsAsync(unitLists, result, cancellationToken);
            if (designationList != null)
                await SyncDesignationsAsync(designationList, result, cancellationToken);
            await _db.SaveChangesAsync(cancellationToken);

            return WorkflowResult<OrganisationSyncResult>.Ok(result,
                $"Departments / sections: {result.UnitsAdded} added, {result.UnitsUpdated} updated, {result.UnitsDeactivated} deactivated. " +
                $"Designations: {result.DesignationsAdded} added, {result.DesignationsUpdated} updated, {result.DesignationsDeactivated} deactivated.");
        }

        /// <summary>The unit list and every list under it (Section under Department, …), upper lists first.</summary>
        private static List<MasterListInfo> UnitLists(IReadOnlyList<MasterListInfo> lists, string topCode)
        {
            var result = lists.Where(l => SameCode(l.Code, topCode)).Take(1).ToList();
            for (var i = 0; i < result.Count && result.Count < 20; i++)
                result.AddRange(lists.Where(l => SameCode(l.ParentCode, result[i].Code) && !result.Any(r => SameCode(r.Code, l.Code))));
            return result;
        }

        private async Task SyncUnitsAsync(List<MasterListInfo> unitLists, OrganisationSyncResult result, CancellationToken cancellationToken)
        {
            var units = await _db.utblWfOrgUnits.ToListAsync(cancellationToken);
            var linked = units.Where(u => u.MasterCode != null && u.MasterItemId != null)
                .GroupBy(u => (u.MasterCode!.ToLowerInvariant(), u.MasterItemId!))
                .ToDictionary(g => g.Key, g => g.First());
            var synced = new HashSet<utblWfOrgUnit>();

            foreach (var list in unitLists)
            {
                var isTop = list == unitLists[0];
                foreach (var item in await _masters!.GetItemsAsync(list.Code, cancellationToken))
                {
                    var key = (list.Code.ToLowerInvariant(), item.Id);
                    // Linked before, else (the first time) the unit with the item's code
                    var unit = linked.GetValueOrDefault(key)
                        ?? units.FirstOrDefault(u => u.MasterItemId == null && !synced.Contains(u) && SameCode(u.Code, item.Code?.Trim()));
                    var before = unit == null ? null : ((string, string, string?, utblWfOrgUnit?, int, bool)?)(unit.Code, unit.Name, unit.Kind, unit.Parent, unit.SortOrder, unit.IsActive);
                    if (unit == null)
                    {
                        unit = new utblWfOrgUnit { CreatedOn = DateTime.UtcNow };
                        units.Add(unit);
                        _db.utblWfOrgUnits.Add(unit);
                        result.UnitsAdded++;
                    }

                    // A section's department is the unit copied from its parent item (its list is synced first)
                    var parent = isTop || item.ParentId == null || list.ParentCode == null
                        ? null
                        : linked.GetValueOrDefault((list.ParentCode.ToLowerInvariant(), item.ParentId));
                    unit.MasterCode = list.Code;
                    unit.MasterItemId = item.Id;
                    unit.Code = UniqueCode(item.Code, list.Code, item.Id, units.Where(u => u != unit).Select(u => u.Code));
                    unit.Name = Cut(item.Name, 200);
                    unit.Kind = Cut(list.Name, 50);
                    unit.Parent = parent; // every unit is tracked, so the navigation sets ParentId (also for a new parent)
                    unit.SortOrder = item.SortOrder;
                    unit.IsActive = item.IsActive;
                    linked[key] = unit;
                    synced.Add(unit);
                    if (before != null && before != (unit.Code, unit.Name, unit.Kind, unit.Parent, unit.SortOrder, unit.IsActive))
                        result.UnitsUpdated++;
                }
            }

            // Items removed from the masters: kept (steps and postings may name them) but inactive
            foreach (var unit in units.Where(u => u.MasterItemId != null && u.IsActive && !synced.Contains(u)))
            {
                unit.IsActive = false;
                result.UnitsDeactivated++;
            }
            var unlinked = units.Count(u => u.MasterItemId == null && u.IsActive);
            if (unlinked > 0)
                result.Notes.Add($"{unlinked} department(s) / section(s) are not in the masters (no item with the same code); they stay as they are.");
        }

        private async Task SyncDesignationsAsync(MasterListInfo list, OrganisationSyncResult result, CancellationToken cancellationToken)
        {
            var designations = await _db.utblWfDesignations.ToListAsync(cancellationToken);
            var linked = designations.Where(d => d.MasterItemId != null).GroupBy(d => d.MasterItemId!).ToDictionary(g => g.Key, g => g.First());
            var synced = new HashSet<utblWfDesignation>();

            foreach (var item in await _masters!.GetItemsAsync(list.Code, cancellationToken))
            {
                var designation = linked.GetValueOrDefault(item.Id)
                    ?? designations.FirstOrDefault(d => d.MasterItemId == null && !synced.Contains(d) && SameCode(d.Code, item.Code?.Trim()));
                var before = designation == null ? null : ((string, string, int?, int, bool)?)(designation.Code, designation.Name, designation.Level, designation.SortOrder, designation.IsActive);
                if (designation == null)
                {
                    designation = new utblWfDesignation { CreatedOn = DateTime.UtcNow };
                    designations.Add(designation);
                    _db.utblWfDesignations.Add(designation);
                    result.DesignationsAdded++;
                }

                designation.MasterItemId = item.Id;
                designation.Code = UniqueCode(item.Code, list.Code, item.Id, designations.Where(d => d != designation).Select(d => d.Code));
                designation.Name = Cut(item.Name, 200);
                designation.Level = LevelOf(item.AttributesJson);
                designation.SortOrder = item.SortOrder;
                designation.IsActive = item.IsActive;
                linked[item.Id] = designation;
                synced.Add(designation);
                if (before != null && before != (designation.Code, designation.Name, designation.Level, designation.SortOrder, designation.IsActive))
                    result.DesignationsUpdated++;
            }

            foreach (var designation in designations.Where(d => d.MasterItemId != null && d.IsActive && !synced.Contains(d)))
            {
                designation.IsActive = false;
                result.DesignationsDeactivated++;
            }
            var unlinked = designations.Count(d => d.MasterItemId == null && d.IsActive);
            if (unlinked > 0)
                result.Notes.Add($"{unlinked} designation(s) are not in the masters (no item with the same code); they stay as they are.");
        }

        /// <summary>
        /// The item's code when it suits conditions (applicant.unit = ACCOUNTS) and nothing else has it, else
        /// "&lt;list&gt;-&lt;item id&gt;", which never changes.
        /// </summary>
        private static string UniqueCode(string? itemCode, string listCode, string itemId, IEnumerable<string> taken)
        {
            var code = itemCode?.Trim();
            if (string.IsNullOrEmpty(code) || !CodePattern.IsMatch(code) || taken.Any(t => SameCode(t, code)))
                code = Cut($"{listCode}-{itemId}", 50);
            return code;
        }

        /// <summary>The designation's seniority: the item's "level" attribute, if it is a whole number.</summary>
        private static int? LevelOf(string? attributesJson)
        {
            if (string.IsNullOrWhiteSpace(attributesJson))
                return null;
            try
            {
                if (JsonNode.Parse(attributesJson)?["level"] is JsonValue value)
                {
                    if (value.TryGetValue<int>(out var number))
                        return number;
                    if (value.TryGetValue<string>(out var text) && int.TryParse(text, out number))
                        return number;
                }
            }
            catch (System.Text.Json.JsonException)
            {
                // Not a JSON object: no level
            }
            catch (InvalidOperationException)
            {
                // Not an object (e.g. a JSON array)
            }
            return null;
        }

        private static bool SameCode(string? a, string? b) =>
            !string.IsNullOrEmpty(a) && string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

        private static string Cut(string value, int length) => value.Length <= length ? value : value[..length];

        // ------------------------------------------------------------------ postings

        public async Task<IReadOnlyList<UserPostingDto>> GetPostingsAsync(string userId, CancellationToken cancellationToken = default) =>
            (await PostingsOfAsync(new[] { userId }, cancellationToken)).GetValueOrDefault(userId) ?? new List<UserPostingDto>();

        public async Task<WorkflowResult> SavePostingsAsync(string userId, SaveUserPostingsRequest request, string? actorId, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(userId) || await _directory.GetUserAsync(userId, cancellationToken) == null)
                return WorkflowResult.Fail(WorkflowErrorCode.NotFound, "The user was not found.");

            var postings = (request.Postings ?? new List<UserPostingDto>())
                .Where(p => p.OrgUnitId != null || p.DesignationId != null)
                .GroupBy(p => (p.OrgUnitId, p.DesignationId))
                .Select(g => g.First())
                .ToList();
            if (postings.Count > 20)
                return WorkflowResult.Fail(WorkflowErrorCode.Validation, "A user can have at most 20 postings.");

            var unitIds = postings.Where(p => p.OrgUnitId != null).Select(p => p.OrgUnitId!.Value).Distinct().ToList();
            var designationIds = postings.Where(p => p.DesignationId != null).Select(p => p.DesignationId!.Value).Distinct().ToList();
            if (await _db.utblWfOrgUnits.CountAsync(u => unitIds.Contains(u.Id), cancellationToken) != unitIds.Count)
                return WorkflowResult.Fail(WorkflowErrorCode.Validation, "A chosen department / section no longer exists.");
            if (await _db.utblWfDesignations.CountAsync(d => designationIds.Contains(d.Id), cancellationToken) != designationIds.Count)
                return WorkflowResult.Fail(WorkflowErrorCode.Validation, "A chosen designation no longer exists.");

            // One primary posting (the one conditions on the applicant read): the first marked, else the first
            var primary = postings.FindIndex(p => p.IsPrimary);
            if (primary < 0)
                primary = 0;

            _db.utblWfUserPostings.RemoveRange(await _db.utblWfUserPostings.Where(p => p.UserId == userId).ToListAsync(cancellationToken));
            for (var i = 0; i < postings.Count; i++)
            {
                _db.utblWfUserPostings.Add(new utblWfUserPosting
                {
                    UserId = userId,
                    OrgUnitId = postings[i].OrgUnitId,
                    DesignationId = postings[i].DesignationId,
                    IsPrimary = i == primary,
                    CreatedById = actorId,
                    CreatedOn = DateTime.UtcNow
                });
            }
            await _db.SaveChangesAsync(cancellationToken);
            return WorkflowResult.Ok(postings.Count == 0 ? "Postings removed." : "Postings saved.");
        }

        /// <summary>Most users listed at once (the directory is read in full, then filtered and paged here).</summary>
        private const int MaxDirectoryUsers = 5000;

        public async Task<WorkflowPage<PostedUserDto>> ListUsersAsync(PostedUserQuery query, CancellationToken cancellationToken = default)
        {
            var pageSize = Math.Clamp(query.PageSize, 1, MaxPageSize);
            var pageNumber = Math.Max(query.PageNumber, 1);

            // Users come from whichever directory the application uses; postings are kept here
            IEnumerable<WorkflowUser> users = await _directory.SearchUsersAsync(query.Search?.Trim() ?? string.Empty, MaxDirectoryUsers, cancellationToken);

            var postings = _db.utblWfUserPostings.AsNoTracking();
            if (query.Unmapped)
            {
                var mapped = (await postings.Select(p => p.UserId).Distinct().ToListAsync(cancellationToken)).ToHashSet();
                users = users.Where(u => !mapped.Contains(u.UserId));
            }
            else if (query.OrgUnitId != null || query.DesignationId != null)
            {
                if (query.OrgUnitId != null)
                {
                    var units = await DescendantsAsync(new[] { query.OrgUnitId.Value }, cancellationToken);
                    units.Add(query.OrgUnitId.Value);
                    postings = postings.Where(p => p.OrgUnitId != null && units.Contains(p.OrgUnitId.Value));
                }
                if (query.DesignationId != null)
                    postings = postings.Where(p => p.DesignationId == query.DesignationId);
                var matching = (await postings.Select(p => p.UserId).Distinct().ToListAsync(cancellationToken)).ToHashSet();
                users = users.Where(u => matching.Contains(u.UserId));
            }

            var list = users.OrderBy(u => u.DisplayName).ToList();
            var page = list.Skip((pageNumber - 1) * pageSize).Take(pageSize).ToList();
            var byUser = await PostingsOfAsync(page.Select(u => u.UserId).ToList(), cancellationToken);

            return new WorkflowPage<PostedUserDto>
            {
                Items = page.Select(u => new PostedUserDto
                {
                    UserId = u.UserId,
                    DisplayName = u.DisplayName,
                    Email = u.Email,
                    Postings = byUser.GetValueOrDefault(u.UserId) ?? new List<UserPostingDto>()
                }).ToList(),
                TotalCount = list.Count,
                PageNumber = pageNumber,
                PageSize = pageSize
            };
        }

        public async Task<WorkflowResult<int>> SetPrimaryPostingsAsync(SetPrimaryPostingsRequest request, string? actorId, CancellationToken cancellationToken = default)
        {
            var userIds = (request.UserIds ?? new List<string>()).Where(id => !string.IsNullOrWhiteSpace(id)).Distinct().ToList();
            if (userIds.Count == 0)
                return WorkflowResult<int>.Fail(WorkflowErrorCode.Validation, "Select the users to map.");
            if (userIds.Count > 200)
                return WorkflowResult<int>.Fail(WorkflowErrorCode.Validation, "Map at most 200 users at once.");
            if (!request.ChangeUnit && !request.ChangeDesignation)
                return WorkflowResult<int>.Fail(WorkflowErrorCode.Validation, "Choose the department / section or the designation to set.");
            if (request.ChangeUnit && request.OrgUnitId != null && !await _db.utblWfOrgUnits.AnyAsync(u => u.Id == request.OrgUnitId, cancellationToken))
                return WorkflowResult<int>.Fail(WorkflowErrorCode.Validation, "The department / section no longer exists.");
            if (request.ChangeDesignation && request.DesignationId != null && !await _db.utblWfDesignations.AnyAsync(d => d.Id == request.DesignationId, cancellationToken))
                return WorkflowResult<int>.Fail(WorkflowErrorCode.Validation, "The designation no longer exists.");
            foreach (var userId in userIds)
            {
                if (await _directory.GetUserAsync(userId, cancellationToken) == null)
                    return WorkflowResult<int>.Fail(WorkflowErrorCode.NotFound, $"User '{userId}' was not found.");
            }

            var existing = await _db.utblWfUserPostings.Where(p => userIds.Contains(p.UserId)).ToListAsync(cancellationToken);
            foreach (var userId in userIds)
            {
                var mine = existing.Where(p => p.UserId == userId).OrderByDescending(p => p.IsPrimary).ThenBy(p => p.Id).ToList();
                var primary = mine.FirstOrDefault();
                if (primary == null)
                {
                    primary = new utblWfUserPosting { UserId = userId, IsPrimary = true, CreatedById = actorId, CreatedOn = DateTime.UtcNow };
                    _db.utblWfUserPostings.Add(primary);
                }
                primary.IsPrimary = true;
                if (request.ChangeUnit)
                    primary.OrgUnitId = request.OrgUnitId;
                if (request.ChangeDesignation)
                    primary.DesignationId = request.DesignationId;

                // A posting with neither part is no posting; the next one becomes primary
                if (primary.OrgUnitId == null && primary.DesignationId == null)
                {
                    _db.utblWfUserPostings.Remove(primary); // a new one is just not added
                    var next = mine.FirstOrDefault(p => p != primary);
                    if (next != null)
                        next.IsPrimary = true;
                }
            }
            await _db.SaveChangesAsync(cancellationToken);
            return WorkflowResult<int>.Ok(userIds.Count, userIds.Count == 1 ? "Saved." : $"{userIds.Count} users mapped.");
        }

        private async Task<Dictionary<string, List<UserPostingDto>>> PostingsOfAsync(IReadOnlyCollection<string> userIds, CancellationToken cancellationToken)
        {
            var rows = await _db.utblWfUserPostings.AsNoTracking()
                .Where(p => userIds.Contains(p.UserId))
                .OrderByDescending(p => p.IsPrimary).ThenBy(p => p.Id)
                .Select(p => new
                {
                    p.UserId,
                    Dto = new UserPostingDto
                    {
                        OrgUnitId = p.OrgUnitId,
                        DesignationId = p.DesignationId,
                        IsPrimary = p.IsPrimary,
                        OrgUnitName = p.OrgUnit != null ? p.OrgUnit.Name : null,
                        DesignationName = p.Designation != null ? p.Designation.Name : null
                    }
                })
                .ToListAsync(cancellationToken);
            return rows.GroupBy(r => r.UserId).ToDictionary(g => g.Key, g => g.Select(r => r.Dto).ToList());
        }

        private async Task<HashSet<int>> DescendantsAsync(IEnumerable<int> roots, CancellationToken cancellationToken)
        {
            var parents = await _db.utblWfOrgUnits.AsNoTracking().Select(u => new { u.Id, u.ParentId }).ToListAsync(cancellationToken);
            return WorkflowPostings.Descendants(roots, parents.Select(p => (p.Id, p.ParentId)));
        }
    }

    /// <summary>
    /// Postings in assignment: which units a step's rule resolves to, whether a user's postings satisfy it, and the
    /// applicant's posting for conditions (applicant.unit, applicant.designation, …).
    /// </summary>
    public class WorkflowPostings
    {
        private readonly WorkflowDbContext _db;

        public WorkflowPostings(WorkflowDbContext db)
        {
            _db = db;
        }

        public async Task<IReadOnlyList<UserPostingRef>> GetAsync(string userId, CancellationToken cancellationToken = default) =>
            await _db.utblWfUserPostings.AsNoTracking()
                .Where(p => p.UserId == userId)
                .Select(p => new UserPostingRef(p.OrgUnitId, p.DesignationId))
                .ToListAsync(cancellationToken);

        public async Task<Dictionary<string, List<UserPostingRef>>> GetManyAsync(IReadOnlyCollection<string> userIds, CancellationToken cancellationToken = default)
        {
            var rows = await _db.utblWfUserPostings.AsNoTracking()
                .Where(p => userIds.Contains(p.UserId))
                .Select(p => new { p.UserId, p.OrgUnitId, p.DesignationId })
                .ToListAsync(cancellationToken);
            return rows.GroupBy(r => r.UserId).ToDictionary(g => g.Key, g => g.Select(r => new UserPostingRef(r.OrgUnitId, r.DesignationId)).ToList());
        }

        /// <summary>One posting must satisfy both: its unit is one of the rule's units, its designation one of the rule's.</summary>
        public static bool Matches(IEnumerable<UserPostingRef> postings, IReadOnlyCollection<int> unitIds, IReadOnlyCollection<int> designationIds)
        {
            if (unitIds.Count == 0 && designationIds.Count == 0)
                return true;
            return postings.Any(p =>
                (unitIds.Count == 0 || (p.OrgUnitId != null && unitIds.Contains(p.OrgUnitId.Value)))
                && (designationIds.Count == 0 || (p.DesignationId != null && designationIds.Contains(p.DesignationId.Value))));
        }

        /// <summary>
        /// The units a step's assignment means for this application. Null when it depends on the applicant and the
        /// applicant has no unit (the caller then leaves the unit open and records why).
        /// </summary>
        public async Task<IReadOnlyList<int>?> ResolveUnitsAsync(AssignmentParams assign, string? applicantUserId, CancellationToken cancellationToken = default)
        {
            var from = assign.OrgUnitFrom ?? OrgUnitSources.Any;
            if (from == OrgUnitSources.Any)
                return Array.Empty<int>();

            var units = await _db.utblWfOrgUnits.AsNoTracking().Select(u => new { u.Id, u.ParentId, u.IsActive }).ToListAsync(cancellationToken);
            List<int> roots;
            if (from == OrgUnitSources.Fixed)
            {
                roots = assign.OrgUnitIds.Where(id => units.Any(u => u.Id == id)).ToList();
                if (roots.Count == 0)
                    return null;
            }
            else
            {
                var unitId = string.IsNullOrEmpty(applicantUserId) ? null : await PrimaryUnitAsync(applicantUserId, cancellationToken);
                if (unitId == null)
                    return null;
                if (from == OrgUnitSources.ApplicantParent)
                    unitId = units.FirstOrDefault(u => u.Id == unitId)?.ParentId ?? unitId; // a top unit is its own head unit
                roots = new List<int> { unitId.Value };
            }

            if (!assign.IncludeSubUnits)
                return roots;
            var all = Descendants(roots, units.Select(u => (u.Id, u.ParentId)));
            all.UnionWith(roots);
            return all.OrderBy(id => id).ToList();
        }

        /// <summary>
        /// The applicant's primary posting for conditions: unit and unitName, parentUnit (the code of the unit above,
        /// or the unit itself at the top), designation, designationName and designationLevel. Empty when not posted.
        /// </summary>
        public async Task<JsonObject> ApplicantContextAsync(string? userId, CancellationToken cancellationToken = default)
        {
            var result = new JsonObject();
            if (string.IsNullOrEmpty(userId))
                return result;

            var posting = await _db.utblWfUserPostings.AsNoTracking()
                .Where(p => p.UserId == userId)
                .OrderByDescending(p => p.IsPrimary).ThenBy(p => p.Id)
                .Select(p => new
                {
                    Unit = p.OrgUnit != null ? p.OrgUnit.Code : null,
                    UnitName = p.OrgUnit != null ? p.OrgUnit.Name : null,
                    Parent = p.OrgUnit != null && p.OrgUnit.Parent != null ? p.OrgUnit.Parent.Code : p.OrgUnit != null ? p.OrgUnit.Code : null,
                    Designation = p.Designation != null ? p.Designation.Code : null,
                    DesignationName = p.Designation != null ? p.Designation.Name : null,
                    Level = p.Designation != null ? p.Designation.Level : null
                })
                .FirstOrDefaultAsync(cancellationToken);
            if (posting == null)
                return result;

            result["unit"] = posting.Unit;
            result["unitName"] = posting.UnitName;
            result["parentUnit"] = posting.Parent;
            result["designation"] = posting.Designation;
            result["designationName"] = posting.DesignationName;
            result["designationLevel"] = posting.Level;
            return result;
        }

        private async Task<int?> PrimaryUnitAsync(string userId, CancellationToken cancellationToken) =>
            await _db.utblWfUserPostings.AsNoTracking()
                .Where(p => p.UserId == userId && p.OrgUnitId != null)
                .OrderByDescending(p => p.IsPrimary).ThenBy(p => p.Id)
                .Select(p => p.OrgUnitId)
                .FirstOrDefaultAsync(cancellationToken);

        internal static HashSet<int> Descendants(IEnumerable<int> roots, IEnumerable<(int Id, int? ParentId)> units)
        {
            var children = units.Where(u => u.ParentId != null).ToLookup(u => u.ParentId!.Value, u => u.Id);
            var result = new HashSet<int>();
            var queue = new Queue<int>(roots);
            while (queue.Count > 0)
            {
                foreach (var child in children[queue.Dequeue()])
                {
                    if (result.Add(child))
                        queue.Enqueue(child);
                }
            }
            return result;
        }
    }

    /// <summary>
    /// The configured directory plus what the workflow keeps itself: roles and permissions go to the directory, the
    /// department / designation part of a rule is checked against utblWfUserPostings, and jurisdiction (any level, each
    /// a master list: District, Block, GPU, Office, Location, Range, …) against the officers' jurisdiction mappings
    /// (utblWfUserJurisdictions: a value covers everything under it). Used by the engine, queries and notifications.
    /// </summary>
    public class PostingAwareDirectory : IWorkflowDirectory
    {
        private readonly IWorkflowDirectory _inner;
        private readonly WorkflowPostings _postings;
        private readonly WorkflowJurisdictionAccess _jurisdictions;

        public PostingAwareDirectory(IWorkflowDirectory inner, WorkflowPostings postings, WorkflowJurisdictionAccess jurisdictions)
        {
            _inner = inner;
            _postings = postings;
            _jurisdictions = jurisdictions;
        }

        /// <summary>Resolving a step's units and the applicant's posting for conditions.</summary>
        public WorkflowPostings Postings => _postings;

        /// <summary>Applications' jurisdiction values and officers' coverage.</summary>
        public WorkflowJurisdictionAccess Jurisdictions => _jurisdictions;

        public async Task<bool> CanActAsync(string userId, AssignmentRule rule, ZoneRef zone, CancellationToken cancellationToken = default)
        {
            if (await _jurisdictions.MappedLevelIdAsync(rule, cancellationToken) is { } levelId)
            {
                var valueId = levelId < 0 ? null : await _jurisdictions.ValueAtAsync(zone, levelId, cancellationToken);
                if (!await _jurisdictions.CoversAsync(userId, valueId, cancellationToken))
                    return false;
                rule = AnyZone(rule);
            }

            if (!await _inner.CanActAsync(userId, rule, zone, cancellationToken))
                return false;
            return !rule.HasPostingRule || WorkflowPostings.Matches(await _postings.GetAsync(userId, cancellationToken), rule.OrgUnitIds, rule.DesignationIds);
        }

        public async Task<IReadOnlyList<WorkflowUser>> FindEligibleUsersAsync(AssignmentRule rule, ZoneRef zone, CancellationToken cancellationToken = default)
        {
            var users = await _jurisdictions.MappedLevelIdAsync(rule, cancellationToken) is { } levelId
                ? await CandidatesAsync(rule, await _jurisdictions.UsersCoveringAsync(levelId < 0 ? null : await _jurisdictions.ValueAtAsync(zone, levelId, cancellationToken), cancellationToken), zone, cancellationToken)
                : await _inner.FindEligibleUsersAsync(rule, zone, cancellationToken);
            if (!rule.HasPostingRule || users.Count == 0)
                return users;

            var postings = await _postings.GetManyAsync(users.Select(u => u.UserId).ToList(), cancellationToken);
            return users.Where(u => postings.TryGetValue(u.UserId, out var mine) && WorkflowPostings.Matches(mine, rule.OrgUnitIds, rule.DesignationIds)).ToList();
        }

        public async Task<WorkflowUserAccess> GetUserAccessAsync(string userId, CancellationToken cancellationToken = default)
        {
            var access = await _inner.GetUserAccessAsync(userId, cancellationToken);
            access.Postings = await _postings.GetAsync(userId, cancellationToken);
            (access.AllJurisdictions, access.JurisdictionValueIds) = await _jurisdictions.UserScopeAsync(userId, cancellationToken);
            return access;
        }

        /// <summary>
        /// The mapped officers (covering the application's value) who also meet the rest of the rule. Starts from the mappings (usually a few officers), so a large directory is never cut off first.
        /// </summary>
        private async Task<IReadOnlyList<WorkflowUser>> CandidatesAsync(AssignmentRule rule, IReadOnlyList<string> userIds, ZoneRef zone, CancellationToken cancellationToken)
        {
            var anyZone = AnyZone(rule);
            var result = new List<WorkflowUser>();
            foreach (var userId in userIds)
            {
                if (!string.IsNullOrEmpty(rule.UserId) && rule.UserId != userId)
                    continue;
                if (!await _inner.CanActAsync(userId, anyZone, zone, cancellationToken))
                    continue;
                if (await _inner.GetUserAsync(userId, cancellationToken) is { } user)
                    result.Add(user);
            }
            return result;
        }

        /// <summary>The rule without its jurisdiction: the host directory checks roles and permission only.</summary>
        private static AssignmentRule AnyZone(AssignmentRule rule) => new()
        {
            UserId = rule.UserId,
            Roles = rule.Roles,
            PermissionKey = rule.PermissionKey,
            ZoneLevel = WfZoneLevel.State,
            OrgUnitIds = rule.OrgUnitIds,
            DesignationIds = rule.DesignationIds
        };

        public Task<WorkflowUser?> GetUserAsync(string userId, CancellationToken cancellationToken = default) => _inner.GetUserAsync(userId, cancellationToken);

        public Task<IReadOnlyList<WorkflowUser>> SearchUsersAsync(string term, int take = 20, CancellationToken cancellationToken = default) =>
            _inner.SearchUsersAsync(term, take, cancellationToken);

        public Task<IReadOnlyList<LookupItem>> GetRolesAsync(CancellationToken cancellationToken = default) => _inner.GetRolesAsync(cancellationToken);

        public Task<IReadOnlyList<LookupItem>> GetPermissionsAsync(CancellationToken cancellationToken = default) => _inner.GetPermissionsAsync(cancellationToken);
    }
}
