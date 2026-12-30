using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ATOGRegistration.Workflow.Data;
using ATOGRegistration.Workflow.Interfaces;
using ATOGRegistration.Workflow.Interfaces.Adapters;
using ATOGRegistration.Workflow.Models.Dtos.Adapters;
using ATOGRegistration.Workflow.Models.Entities;
using ATOGRegistration.Workflow.Models.Enums;
using System.Globalization;
using System.Text.Json;

namespace ATOGRegistration.Workflow.Services.Directory
{
    /// <summary>
    /// Jurisdiction in assignment: an application's values per level (from the form answers its routing map names, the
    /// levels above them filled in from the values), each value's path (it and every value above it), and which officers
    /// cover a value (mapped to it, to a value above it, or to the whole state). Scoped: levels are read once.
    /// </summary>
    public class WorkflowJurisdictionAccess
    {
        private readonly WorkflowDbContext _db;
        private readonly IWorkflowFormCatalog? _forms;
        private readonly IServiceScopeFactory? _scopes;
        private readonly WorkflowJurisdictionSyncThrottle? _throttle;
        private readonly ILogger<WorkflowJurisdictionAccess>? _logger;
        private List<utblWfJurisdictionLevel>? _levels;
        private readonly Dictionary<long, (int LevelId, long? ParentId, string? ExternalId, string Name)> _values = new();
        private readonly Dictionary<string, IReadOnlyDictionary<string, string>> _formRouting = new(StringComparer.OrdinalIgnoreCase);

        public WorkflowJurisdictionAccess(WorkflowDbContext db, IEnumerable<IWorkflowFormCatalog> forms, IServiceScopeFactory? scopes = null,
            WorkflowJurisdictionSyncThrottle? throttle = null, ILogger<WorkflowJurisdictionAccess>? logger = null)
        {
            _db = db;
            _forms = forms.FirstOrDefault();
            _scopes = scopes;
            _throttle = throttle;
            _logger = logger;
        }

        public async Task<IReadOnlyList<utblWfJurisdictionLevel>> LevelsAsync(CancellationToken cancellationToken = default) =>
            _levels ??= await _db.utblWfJurisdictionLevels.AsNoTracking().ToListAsync(cancellationToken);

        // ------------------------------------------------------------------ routing map

        /// <summary>
        /// The form's routing: each question whose choices are a jurisdiction level (form builder "Choices from master →
        /// Jurisdiction: …") gives that level, level code → data.&lt;question&gt; (the first question per level).
        /// </summary>
        public async Task<IReadOnlyDictionary<string, string>> FormRoutingAsync(string? formId, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(formId) || _forms == null)
                return new Dictionary<string, string>();
            if (_formRouting.TryGetValue(formId, out var known))
                return known;

            var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var field in await _forms.GetFieldsAsync(formId, cancellationToken))
            {
                var level = field.JurisdictionLevel?.Trim();
                if (!string.IsNullOrEmpty(level) && !map.ContainsKey(level))
                    map[level] = "data." + field.Name;
            }
            return _formRouting[formId] = map;
        }

        /// <summary>
        /// The routing map an application type uses (JSON, level code → path into the form data): what its form's
        /// jurisdiction questions give, then the type's own entries (they win; an empty entry turns a level off).
        /// </summary>
        public Task<string?> RoutingMapAsync(utblWfService service, CancellationToken cancellationToken = default) =>
            RoutingMapAsync(service.FormId, service.RoutingMapJson, cancellationToken);

        public async Task<string?> RoutingMapAsync(string? formId, string? routingMapJson, CancellationToken cancellationToken = default)
        {
            var map = new Dictionary<string, string>(await FormRoutingAsync(formId, cancellationToken), StringComparer.OrdinalIgnoreCase);
            var own = string.IsNullOrWhiteSpace(routingMapJson)
                ? null
                : WorkflowJson.Deserialize<Dictionary<string, string>>(routingMapJson);
            foreach (var (code, path) in own ?? new())
            {
                if (string.IsNullOrWhiteSpace(path))
                    map.Remove(code);
                else
                    map[code] = path;
            }
            return map.Count == 0 ? null : WorkflowJson.Serialize(map);
        }

        /// <summary>
        /// The level a rule is checked at: its own level, else the level standing for its zone level (District, Block,
        /// GPU of older workflows); null for State (anyone with the role). An unknown level code gives -1 (nobody but
        /// whole-state officers).
        /// </summary>
        public async Task<int?> LevelIdAsync(string? levelCode, WfZoneLevel zoneLevel, CancellationToken cancellationToken = default)
        {
            var levels = await LevelsAsync(cancellationToken);
            if (!string.IsNullOrWhiteSpace(levelCode))
                return levels.FirstOrDefault(l => string.Equals(l.Code, levelCode.Trim(), StringComparison.OrdinalIgnoreCase))?.Id ?? -1;
            return zoneLevel == WfZoneLevel.State ? null : levels.FirstOrDefault(l => l.LegacyLevel == zoneLevel)?.Id ?? -1;
        }

        public async Task<int?> LevelIdAsync(AssignmentRule rule, CancellationToken cancellationToken = default) =>
            rule.JurisdictionLevelId ?? await LevelIdAsync(null, rule.ZoneLevel, cancellationToken);

        /// <summary>
        /// The rule checked at a setting's jurisdiction level (its code; else the rule's zone level of older workflows),
        /// as steps are: officers covering the application's value there.
        /// </summary>
        public async Task<AssignmentRule> AtLevelAsync(AssignmentRule rule, string? levelCode, CancellationToken cancellationToken = default)
        {
            rule.JurisdictionLevelId = await LevelIdAsync(levelCode, rule.ZoneLevel, cancellationToken) is { } levelId
                && await UsesMappingsAsync(levelId, cancellationToken) ? levelId : null;
            return rule;
        }

        /// <summary>The application's zone with all its jurisdiction values, for checking who covers it at any level.</summary>
        public async Task<ZoneRef> InstanceZoneAsync(utblWfInstance instance, CancellationToken cancellationToken = default) => new()
        {
            DistrictID = instance.DistrictID,
            BlockID = instance.BlockID,
            GPUID = instance.GPUID,
            Values = await InstanceValuesAsync(instance.Id, cancellationToken)
        };

        private readonly Dictionary<int, bool> _hasValues = new();

        /// <summary>
        /// Whether the level is checked from the jurisdiction mappings: always for new levels; for the levels standing for
        /// older zone levels (District, Block, GPU) once they have values (synced). Until then the host directory's zones
        /// apply.
        /// </summary>
        public async Task<bool> UsesMappingsAsync(int levelId, CancellationToken cancellationToken = default)
        {
            if (levelId < 0)
                return true;
            var level = (await LevelsAsync(cancellationToken)).FirstOrDefault(l => l.Id == levelId);
            if (level?.LegacyLevel == null)
                return true;
            if (!_hasValues.TryGetValue(levelId, out var has))
                _hasValues[levelId] = has = await _db.utblWfJurisdictionValues.AnyAsync(v => v.LevelId == levelId, cancellationToken);
            return has;
        }

        /// <summary>The level the rule is checked at from the mappings; null: no jurisdiction, or the earlier checks apply.</summary>
        public async Task<int?> MappedLevelIdAsync(AssignmentRule rule, CancellationToken cancellationToken = default) =>
            await LevelIdAsync(rule, cancellationToken) is { } levelId && await UsesMappingsAsync(levelId, cancellationToken) ? levelId : null;

        /// <summary>The application's value at a level: from its values, else (older data) from its zone ids.</summary>
        public async Task<long?> ValueAtAsync(ZoneRef zone, int levelId, CancellationToken cancellationToken = default)
        {
            if (zone.Values.TryGetValue(levelId, out var valueId))
                return valueId;
            var level = (await LevelsAsync(cancellationToken)).FirstOrDefault(l => l.Id == levelId);
            var legacyId = level?.LegacyLevel is { } legacy ? zone.IdAt(legacy) : null;
            return legacyId == null ? null : await FindAsync(levelId, legacyId.Value.ToString(CultureInfo.InvariantCulture), cancellationToken);
        }

        /// <summary>A value of the level from a form answer / host id: its external id, else its own id.</summary>
        public async Task<long?> FindAsync(int levelId, string answer, CancellationToken cancellationToken = default)
        {
            var text = answer.Trim();
            if (text.Length == 0)
                return null;
            var byExternal = await _db.utblWfJurisdictionValues.AsNoTracking()
                .Where(v => v.LevelId == levelId && v.ExternalId == text)
                .Select(v => (long?)v.Id)
                .FirstOrDefaultAsync(cancellationToken);
            if (byExternal != null || !long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var id))
                return byExternal;
            return await _db.utblWfJurisdictionValues.AsNoTracking()
                .Where(v => v.LevelId == levelId && v.Id == id && v.ExternalId == null)
                .Select(v => (long?)v.Id)
                .FirstOrDefaultAsync(cancellationToken);
        }

        private async Task<(int LevelId, long? ParentId, string? ExternalId, string Name)?> ValueAsync(long id, CancellationToken cancellationToken)
        {
            if (_values.TryGetValue(id, out var known))
                return known;
            var row = await _db.utblWfJurisdictionValues.AsNoTracking()
                .Where(v => v.Id == id)
                .Select(v => new { v.LevelId, v.ParentId, v.ExternalId, v.Name })
                .FirstOrDefaultAsync(cancellationToken);
            if (row == null)
                return null;
            return _values[id] = (row.LevelId, row.ParentId, row.ExternalId, row.Name);
        }

        /// <summary>The value and every value above it, nearest first.</summary>
        public async Task<List<long>> ChainAsync(long valueId, CancellationToken cancellationToken = default)
        {
            var chain = new List<long>();
            for (long? current = valueId; current != null && chain.Count < 20 && !chain.Contains(current.Value); )
            {
                var value = await ValueAsync(current.Value, cancellationToken);
                if (value == null)
                    break;
                chain.Add(current.Value);
                current = value.Value.ParentId;
            }
            return chain;
        }

        /// <summary>"|value|parent|grandparent|" for the task's coverage check; null when there is no value.</summary>
        public async Task<string?> PathAsync(long? valueId, CancellationToken cancellationToken = default) =>
            valueId == null ? null : "|" + string.Join("|", await ChainAsync(valueId.Value, cancellationToken)) + "|";

        public async Task<string?> NameAsync(long valueId, CancellationToken cancellationToken = default) =>
            (await ValueAsync(valueId, cancellationToken))?.Name;

        /// <summary>The answer the form holds for a value: its external id (host / earlier id), else its id.</summary>
        public async Task<string?> AnswerAsync(long valueId, CancellationToken cancellationToken = default) =>
            await ValueAsync(valueId, cancellationToken) is { } value ? value.ExternalId ?? valueId.ToString(CultureInfo.InvariantCulture) : null;

        /// <summary>
        /// The levels a transfer action may change, top first: its own list (with <paramref name="withLevelsAbove"/> also
        /// the levels above each ticked one; with <paramref name="heldLevelsBelow"/>, the levels the application has a
        /// value for under a ticked one, so a change does not leave them empty), else every level the routing map names.
        /// </summary>
        public async Task<List<utblWfJurisdictionLevel>> TransferLevelsAsync(IReadOnlyCollection<string> transferLevels, string? routingMapJson,
            CancellationToken cancellationToken = default, bool withLevelsAbove = false, IReadOnlyCollection<int>? heldLevelsBelow = null)
        {
            var result = await TickedLevelsAsync(transferLevels, routingMapJson, withLevelsAbove, cancellationToken);
            if (transferLevels.Count == 0 || heldLevelsBelow == null || heldLevelsBelow.Count == 0)
                return result;

            var levels = (await LevelsAsync(cancellationToken)).Where(l => l.IsActive).ToList();
            bool UnderOffered(utblWfJurisdictionLevel level)
            {
                for (var (parent, depth) = (level.ParentLevelId, 0); parent != null && depth < 20; depth++)
                {
                    if (result.Any(r => r.Id == parent))
                        return true;
                    parent = levels.FirstOrDefault(l => l.Id == parent)?.ParentLevelId;
                }
                return false;
            }
            var below = levels.Where(l => heldLevelsBelow.Contains(l.Id) && result.All(r => r.Id != l.Id) && UnderOffered(l)).ToList();
            return below.Count == 0
                ? result
                : result.Concat(below).OrderBy(l => Depth(l, levels)).ThenBy(l => l.SortOrder).ToList();
        }

        private async Task<List<utblWfJurisdictionLevel>> TickedLevelsAsync(IReadOnlyCollection<string> transferLevels, string? routingMapJson,
            bool withLevelsAbove, CancellationToken cancellationToken)
        {
            var levels = (await LevelsAsync(cancellationToken)).Where(l => l.IsActive).ToList();
            IEnumerable<string> codes;
            if (transferLevels.Count > 0 && withLevelsAbove)
            {
                var chain = new List<string>();
                foreach (var code in transferLevels)
                {
                    var level = levels.FirstOrDefault(l => string.Equals(l.Code, code, StringComparison.OrdinalIgnoreCase));
                    for (var depth = 0; level != null && depth < 20; depth++)
                    {
                        chain.Add(level.Code);
                        level = level.ParentLevelId == null ? null : levels.FirstOrDefault(l => l.Id == level.ParentLevelId);
                    }
                }
                codes = chain;
            }
            else if (transferLevels.Count > 0)
                codes = transferLevels;
            else
            {
                var map = WorkflowJson.Deserialize<Dictionary<string, string>>(routingMapJson ?? string.Empty) ?? new();
                codes = map.Where(m => !string.IsNullOrWhiteSpace(m.Value)).Select(m => m.Key);
            }

            var wanted = new HashSet<string>(codes, StringComparer.OrdinalIgnoreCase);
            return levels.Where(l => wanted.Contains(l.Code)).OrderBy(l => Depth(l, levels)).ThenBy(l => l.SortOrder).ToList();
        }

        /// <summary>
        /// The transfer dialog's levels with the application's values now. A level's choices follow the nearest level
        /// above it that the dialog offers too (District → Location code when Office is not offered), else the
        /// application's value of the level right above it.
        /// </summary>
        public async Task<List<Models.Dtos.Runtime.TransferLevelDto>> TransferLevelDtosAsync(IReadOnlyList<utblWfJurisdictionLevel> allowed, IReadOnlyDictionary<int, long> values,
            CancellationToken cancellationToken = default)
        {
            var levels = await LevelsAsync(cancellationToken);
            var result = new List<Models.Dtos.Runtime.TransferLevelDto>();
            foreach (var level in allowed)
            {
                var direct = level.ParentLevelId == null ? null : levels.FirstOrDefault(l => l.Id == level.ParentLevelId);
                var parent = direct;
                for (var depth = 0; parent != null && depth < 20 && !allowed.Any(a => a.Id == parent.Id); depth++)
                    parent = parent.ParentLevelId == null ? null : levels.FirstOrDefault(l => l.Id == parent.ParentLevelId);
                parent ??= direct;
                var dto = new Models.Dtos.Runtime.TransferLevelDto { Code = level.Code, Name = level.Name, ParentCode = parent?.Code };
                if (values.TryGetValue(level.Id, out var valueId))
                {
                    dto.CurrentValue = await AnswerAsync(valueId, cancellationToken);
                    dto.CurrentName = await NameAsync(valueId, cancellationToken);
                }
                if (parent != null && values.TryGetValue(parent.Id, out var parentValue))
                    dto.ParentCurrentValue = await AnswerAsync(parentValue, cancellationToken);
                result.Add(dto);
            }
            return result;
        }

        // ------------------------------------------------------------------ an application's values

        /// <summary>
        /// The application's values: each level's answer at the routing map path named by the level's code, else for the
        /// levels standing for District / Block / GPU the host record's ids. The levels above each value are filled from
        /// it; a value derived from a lower level wins over a direct answer (a location code decides its office and district).
        /// </summary>
        public async Task<Dictionary<int, long>> ResolveAsync(string? dataJson, string? routingMapJson, ZoneRef hostZone, CancellationToken cancellationToken = default)
        {
            var levels = await LevelsAsync(cancellationToken);
            var direct = new Dictionary<int, long>();
            var missing = new List<(int LevelId, string Answer)>();
            var map = string.IsNullOrWhiteSpace(routingMapJson)
                ? new Dictionary<string, string>()
                : new Dictionary<string, string>(WorkflowJson.Deserialize<Dictionary<string, string>>(routingMapJson) ?? new(), StringComparer.OrdinalIgnoreCase);

            JsonDocument? data = null;
            try
            {
                if (map.Count > 0 && !string.IsNullOrWhiteSpace(dataJson))
                    data = JsonDocument.Parse(dataJson);
            }
            catch (JsonException)
            {
                data = null;
            }

            using (data)
            {
                foreach (var level in levels.Where(l => l.IsActive))
                {
                    string? answer = null;
                    if (data != null && map.TryGetValue(level.Code, out var path) && !string.IsNullOrWhiteSpace(path))
                    {
                        var element = ConditionEvaluator.Resolve(data.RootElement, path.StartsWith("data.", StringComparison.OrdinalIgnoreCase) ? path[5..] : path);
                        answer = element?.ValueKind switch
                        {
                            JsonValueKind.Number => element.Value.GetRawText(),
                            JsonValueKind.String => element.Value.GetString(),
                            _ => null
                        };
                    }
                    if (string.IsNullOrWhiteSpace(answer) && level.LegacyLevel is WfZoneLevel.District or WfZoneLevel.Block or WfZoneLevel.GPU
                        && hostZone.IdAt(level.LegacyLevel.Value) is { } hostId)
                        answer = hostId.ToString(CultureInfo.InvariantCulture);
                    if (string.IsNullOrWhiteSpace(answer))
                        continue;
                    if (await FindAsync(level.Id, answer, cancellationToken) is { } valueId)
                        direct[level.Id] = valueId;
                    else
                        missing.Add((level.Id, answer));
                }
            }

            // An answer that is no value yet: the master may have the item since the last sync
            if (missing.Count > 0 && await SyncMissingAsync(missing.Select(m => m.LevelId), cancellationToken))
            {
                foreach (var (levelId, answer) in missing)
                {
                    if (await FindAsync(levelId, answer, cancellationToken) is { } valueId)
                        direct[levelId] = valueId;
                }
            }

            return await CompleteAsync(direct, cancellationToken);
        }

        /// <summary>
        /// Syncs these levels (and the levels above them) from the masters now, at most once a minute per level, in a
        /// scope of its own so the operation's pending changes are not saved with it. False when nothing was synced.
        /// </summary>
        private async Task<bool> SyncMissingAsync(IEnumerable<int> levelIds, CancellationToken cancellationToken)
        {
            if (_scopes == null || _throttle == null)
                return false;
            var due = _throttle.Take(levelIds);
            if (due.Count == 0)
                return false;

            try
            {
                using var scope = _scopes.CreateScope();
                var added = await scope.ServiceProvider.GetRequiredService<IWorkflowJurisdictions>().SyncLevelsAsync(due, cancellationToken);
                _logger?.LogInformation("Jurisdiction levels {Levels} synced for an answer not among their values: {Added} value(s) added.", string.Join(",", due), added);
                return true;
            }
            catch (DbUpdateException ex)
            {
                // Most likely synced at the same moment by another request: its values are there
                _logger?.LogWarning(ex, "Syncing jurisdiction levels {Levels} for a missing answer failed to save.", string.Join(",", due));
                return true;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // A master that cannot be read must not stop the application: it is routed without that level, as before
                _logger?.LogWarning(ex, "Syncing jurisdiction levels {Levels} for a missing answer failed.", string.Join(",", due));
                return false;
            }
        }

        /// <summary>
        /// A record's zone: the host's district / block / GPU overridden by the routing map's answers, with every level's
        /// value (the levels above filled in, e.g. a location code gives its office and district); the zone ids follow the
        /// values where there are some.
        /// </summary>
        public async Task<ZoneRef> ResolveZoneAsync(WorkflowSubject subject, string? routingMapJson, CancellationToken cancellationToken = default)
        {
            var zone = WorkflowEngine.ResolveZone(subject, routingMapJson);
            var values = await ResolveAsync(subject.DataJson, routingMapJson, zone, cancellationToken);
            return await ToZoneAsync(values, zone, cancellationToken);
        }

        /// <summary>Adds the levels above each value (the lowest values first; a derived value wins over a direct one).</summary>
        public async Task<Dictionary<int, long>> CompleteAsync(IReadOnlyDictionary<int, long> direct, CancellationToken cancellationToken = default)
        {
            var levels = await LevelsAsync(cancellationToken);
            var depth = levels.ToDictionary(l => l.Id, l => Depth(l, levels));
            var result = new Dictionary<int, long>(direct);
            var derived = new HashSet<int>();
            foreach (var (levelId, valueId) in direct.OrderByDescending(d => depth.GetValueOrDefault(d.Key)))
            {
                if (derived.Contains(levelId) && result[levelId] != valueId)
                    continue; // a lower value already decided this level
                foreach (var ancestor in (await ChainAsync(valueId, cancellationToken)).Skip(1))
                {
                    var value = await ValueAsync(ancestor, cancellationToken);
                    if (value == null || derived.Contains(value.Value.LevelId))
                        continue;
                    result[value.Value.LevelId] = ancestor;
                    derived.Add(value.Value.LevelId);
                }
            }
            return result;
        }

        private static int Depth(utblWfJurisdictionLevel level, IReadOnlyList<utblWfJurisdictionLevel> levels)
        {
            var depth = 0;
            for (var current = level; current.ParentLevelId != null && depth < 20; depth++)
            {
                var parent = levels.FirstOrDefault(l => l.Id == current.ParentLevelId);
                if (parent == null)
                    break;
                current = parent;
            }
            return depth;
        }

        /// <summary>The zone ids older workflows read (district, block, GPU) from the values.</summary>
        public async Task<ZoneRef> ToZoneAsync(IReadOnlyDictionary<int, long> values, ZoneRef fallback, CancellationToken cancellationToken = default)
        {
            var levels = await LevelsAsync(cancellationToken);
            async Task<long?> Legacy(WfZoneLevel zoneLevel, long? current)
            {
                var level = levels.FirstOrDefault(l => l.LegacyLevel == zoneLevel);
                if (level == null || !values.TryGetValue(level.Id, out var valueId))
                    return current;
                var external = (await ValueAsync(valueId, cancellationToken))?.ExternalId;
                return long.TryParse(external, NumberStyles.Integer, CultureInfo.InvariantCulture, out var id) ? id : null;
            }

            return new ZoneRef
            {
                DistrictID = await Legacy(WfZoneLevel.District, fallback.DistrictID),
                BlockID = await Legacy(WfZoneLevel.Block, fallback.BlockID),
                GPUID = await Legacy(WfZoneLevel.GPU, fallback.GPUID),
                Values = new Dictionary<int, long>(values)
            };
        }

        public async Task<Dictionary<int, long>> InstanceValuesAsync(Guid instanceId, CancellationToken cancellationToken = default) =>
            await _db.utblWfInstanceJurisdictions.AsNoTracking()
                .Where(j => j.InstanceId == instanceId)
                .ToDictionaryAsync(j => j.LevelId, j => j.ValueId, cancellationToken);

        /// <summary>Replaces the application's values (tracked; saved with the run).</summary>
        public async Task SetInstanceValuesAsync(Guid instanceId, IReadOnlyDictionary<int, long> values, CancellationToken cancellationToken = default)
        {
            var rows = await _db.utblWfInstanceJurisdictions.Where(j => j.InstanceId == instanceId).ToListAsync(cancellationToken);
            foreach (var row in rows.Where(r => !values.ContainsKey(r.LevelId)))
                _db.utblWfInstanceJurisdictions.Remove(row);
            foreach (var (levelId, valueId) in values)
            {
                var row = rows.FirstOrDefault(r => r.LevelId == levelId);
                if (row == null)
                    _db.utblWfInstanceJurisdictions.Add(new utblWfInstanceJurisdiction { InstanceId = instanceId, LevelId = levelId, ValueId = valueId });
                else
                    row.ValueId = valueId;
            }
        }

        /// <summary>For conditions: { "range": "12", "rangeName": "Gangtok", … } per level of the application.</summary>
        public async Task<System.Text.Json.Nodes.JsonObject> ConditionValuesAsync(IReadOnlyDictionary<int, long> values, CancellationToken cancellationToken = default)
        {
            var levels = await LevelsAsync(cancellationToken);
            var result = new System.Text.Json.Nodes.JsonObject();
            foreach (var (levelId, valueId) in values)
            {
                var level = levels.FirstOrDefault(l => l.Id == levelId);
                if (level == null)
                    continue;
                result[level.Code] = await AnswerAsync(valueId, cancellationToken);
                result[level.Code + "Name"] = await NameAsync(valueId, cancellationToken);
            }
            return result;
        }

        // ------------------------------------------------------------------ officers

        public async Task<(bool All, IReadOnlyList<long> ValueIds)> UserScopeAsync(string userId, CancellationToken cancellationToken = default)
        {
            var mapped = await _db.utblWfUserJurisdictions.AsNoTracking()
                .Where(m => m.UserId == userId)
                .Select(m => m.ValueId)
                .ToListAsync(cancellationToken);
            return (mapped.Any(v => v == null), mapped.Where(v => v != null).Select(v => v!.Value).Distinct().ToList());
        }

        /// <summary>Mapped to the value, to a value above it, or to the whole state (no value: only the whole state).</summary>
        public async Task<bool> CoversAsync(string userId, long? valueId, CancellationToken cancellationToken = default)
        {
            var chain = valueId == null ? new List<long>() : await ChainAsync(valueId.Value, cancellationToken);
            return await _db.utblWfUserJurisdictions.AsNoTracking()
                .AnyAsync(m => m.UserId == userId && (m.ValueId == null || chain.Contains(m.ValueId.Value)), cancellationToken);
        }

        /// <summary>Officers mapped to the value, to a value above it, or to the whole state.</summary>
        public async Task<IReadOnlyList<string>> UsersCoveringAsync(long? valueId, CancellationToken cancellationToken = default)
        {
            var chain = valueId == null ? new List<long>() : await ChainAsync(valueId.Value, cancellationToken);
            return await _db.utblWfUserJurisdictions.AsNoTracking()
                .Where(m => m.ValueId == null || chain.Contains(m.ValueId.Value))
                .Select(m => m.UserId)
                .Distinct()
                .ToListAsync(cancellationToken);
        }
    }

    /// <summary>
    /// When a level was last synced for an answer not among its values (singleton): at most once a minute per level, so
    /// a wrong answer does not read the master on every submission.
    /// </summary>
    public sealed class WorkflowJurisdictionSyncThrottle
    {
        private static readonly TimeSpan Interval = TimeSpan.FromMinutes(1);
        private readonly Dictionary<int, DateTime> _last = new();

        /// <summary>The levels due for a sync, marked as synced now.</summary>
        public IReadOnlyList<int> Take(IEnumerable<int> levelIds)
        {
            var now = DateTime.UtcNow;
            lock (_last)
            {
                var due = levelIds.Distinct().Where(id => !_last.TryGetValue(id, out var last) || now - last >= Interval).ToList();
                foreach (var id in due)
                    _last[id] = now;
                return due;
            }
        }
    }
}
