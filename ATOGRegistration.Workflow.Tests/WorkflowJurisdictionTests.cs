using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ATOGRegistration.Workflow.Data;
using ATOGRegistration.Workflow.Interfaces;
using ATOGRegistration.Workflow.Interfaces.Adapters;
using ATOGRegistration.Workflow.Models.Constants;
using ATOGRegistration.Workflow.Models.Dtos;
using ATOGRegistration.Workflow.Models.Dtos.Directory;
using ATOGRegistration.Workflow.Models.Dtos.Runtime;
using ATOGRegistration.Workflow.Models.Enums;
using ATOGRegistration.Workflow.Tests.Infrastructure;

namespace ATOGRegistration.Workflow.Tests
{
    /// <summary>
    /// Jurisdiction levels as masters (District › Block › GPU, processing offices › location codes, Forest Division › Range ›
    /// Beat): syncing the masters' items, copying the earlier officer mappings, assignment at any level (a mapping covers
    /// everything under it), and transfers across hierarchies with optional approval.
    /// </summary>
    public class WorkflowJurisdictionTests : IDisposable
    {
        private const string SubjectId = "app-1";
        private readonly FakeMasters _masters = new();
        private readonly FakeOfficerZones _officerZones = new();
        private readonly WorkflowTestHost _host;

        // Beat guard → Range officer → DFO; the guard may transfer to another range / beat
        private const string ForestWorkflow = """
        {
          "code": "FOREST_WF",
          "nodes": [
            { "id": "trigger", "type": "applicationSubmitted", "name": "Submitted" },
            { "id": "beat", "type": "review", "name": "Beat guard",
              "params": { "assign": { "by": "role", "roles": ["Guard"], "jurisdictionLevel": "forest-beat" },
                "reassign": { "by": "role", "roles": ["DFO"], "jurisdictionLevel": "forest-division" },
                "actions": [
                  { "key": "fwd", "kind": "wired", "label": "Forward" },
                  { "key": "handRfo", "kind": "transfer", "label": "Hand to the range officer",
                    "transferTo": { "by": "role", "roles": ["RFO"], "jurisdictionLevel": "forest-range" } },
                  { "key": "move", "kind": "jurisdiction", "label": "Transfer", "transferLevels": ["forest-range", "forest-beat", "district"], "transferLevelsAbove": false },
                  { "key": "moveBeat", "kind": "jurisdiction", "label": "Transfer beat", "transferLevels": ["forest-beat"] },
                  { "key": "moveRange", "kind": "jurisdiction", "label": "Transfer range", "transferLevels": ["forest-range"], "transferLevelsAbove": false },
                  { "key": "moveRangeOnly", "kind": "jurisdiction", "label": "Transfer range only", "transferLevels": ["forest-range"], "transferLevelsAbove": false, "transferLevelsBelow": false },
                  { "key": "moveSkip", "kind": "jurisdiction", "label": "Transfer skipping range", "transferLevels": ["forest-division", "forest-beat"], "transferLevelsAbove": false, "transferLevelsBelow": false },
                  { "key": "moveApproved", "kind": "jurisdiction", "label": "Transfer (DFO approves)", "transferLevels": ["forest-range", "forest-beat"],
                    "transferApproval": { "mode": "role", "roles": ["DFO"], "level": "forest-division" } },
                  { "key": "moveChosen", "kind": "jurisdiction", "label": "Transfer (pick approver)", "transferLevels": ["forest-range", "forest-beat"],
                    "transferApproval": { "mode": "chosen", "roles": ["RFO"] } }
                ] } },
            { "id": "range", "type": "review", "name": "Range officer",
              "params": { "assign": { "by": "role", "roles": ["RFO"], "jurisdictionLevel": "forest-range" },
                "actions": [ { "key": "fwd", "kind": "wired", "label": "Forward" } ] } },
            { "id": "dfo", "type": "review", "name": "DFO",
              "params": { "assign": { "by": "role", "roles": ["DFO"], "jurisdictionLevel": "forest-division" },
                "actions": [ { "key": "ok", "kind": "wired", "label": "Approve", "finalApproval": true } ] } },
            { "id": "done", "type": "end", "name": "Done", "params": { "outcome": "Approved" } }
          ],
          "connections": [
            { "from": "trigger", "output": "next", "to": "beat" },
            { "from": "beat", "output": "fwd", "to": "range" },
            { "from": "range", "output": "fwd", "to": "dfo" },
            { "from": "dfo", "output": "ok", "to": "done" }
          ]
        }
        """;

        public WorkflowJurisdictionTests()
        {
            _host = new WorkflowTestHost(configure: (services, _) =>
            {
                services.AddSingleton<IWorkflowMasterCatalog>(_masters);
                services.AddSingleton<IWorkflowOfficerZoneSource>(_officerZones);
            });
            _host.Directory
                .AddUser("dc-namchi", "DC").AddUser("bdo-gangtok", "BDO").AddUser("secretary", "Secretary")
                .AddUser("guard1", "Guard").AddUser("guard2", "Guard").AddUser("rfo1", "RFO").AddUser("rfo2", "RFO")
                .AddUser("dfo-east", "DFO").AddUser("dfo-west", "DFO").AddUser("citizen", "Citizen");
        }

        public void Dispose() => _host.Dispose();

        private async Task<T> WithAsync<T>(Func<IWorkflowJurisdictions, Task<T>> action)
        {
            using var scope = _host.Scope();
            return await action(_host.Get<IWorkflowJurisdictions>(scope));
        }

        private async Task<T> DbAsync<T>(Func<WorkflowDbContext, Task<T>> action)
        {
            using var scope = _host.Scope();
            return await action(_host.Get<WorkflowDbContext>(scope));
        }

        private async Task<long> ValueIdAsync(string levelCode, string externalId) =>
            await DbAsync(db => db.utblWfJurisdictionValues.Where(v => v.Level.Code == levelCode && v.ExternalId == externalId).Select(v => v.Id).SingleAsync());

        // ------------------------------------------------------------------ masters and sync

        [Fact]
        public async Task Sync_copies_the_masters_items_and_the_officers_once()
        {
            // Processing offices and locations are master lists too
            _masters.Items["processing-office"].Add(new MasterItemInfo { Id = "501", Name = "SDM Namchi", ParentId = "10" });
            _masters.Items["processing-location"].Add(new MasterItemInfo { Id = "5011", Name = "Namthang BAC", Code = "BAC/NMTG", ParentId = "501" });

            var first = await WithAsync(j => j.SyncAsync(false, "admin"));
            Assert.True(first.Success, first.Message);
            Assert.Equal(7, first.Data!.ValuesAdded); // 2 districts, 2 blocks, 1 GPU, 1 office, 1 location

            // Each value sits under its parent, matched by the master's ids
            var paths = await DbAsync(async db => await db.utblWfJurisdictionValues.Select(v => new { v.Level.Code, v.ExternalId, ParentExternal = v.Parent != null ? v.Parent.ExternalId : null }).ToListAsync());
            Assert.Contains(paths, p => p.Code == "block" && p.ExternalId == "101" && p.ParentExternal == "10");
            Assert.Contains(paths, p => p.Code == "gpu" && p.ExternalId == "1011" && p.ParentExternal == "101");
            Assert.Contains(paths, p => p.Code == "office" && p.ExternalId == "501" && p.ParentExternal == "10");
            Assert.Contains(paths, p => p.Code == "location" && p.ExternalId == "5011" && p.ParentExternal == "501");

            // Officers copied the first time: district, block, and State → the whole state
            Assert.Equal(3, first.Data.MappingsAdded);
            var mappings = await WithAsync(j => j.ListMappingsAsync(new UserJurisdictionQuery()));
            Assert.Contains(mappings.Items, m => m.UserId == "dc-namchi" && m.ValuePath == "Namchi");
            Assert.Contains(mappings.Items, m => m.UserId == "bdo-gangtok" && m.ValuePath == "Gangtok › Gangtok Block");
            Assert.Contains(mappings.Items, m => m.UserId == "secretary" && m.ValuePath == "Everywhere");

            // A removed mapping is not copied back by the next sync; a district the master drops is deactivated
            await WithAsync(j => j.UnmapAsync(mappings.Items.Single(m => m.UserId == "dc-namchi").MappingId));
            _masters.Items["district"].RemoveAll(d => d.Id == "20");
            var second = await WithAsync(j => j.SyncAsync(false, null));
            Assert.Equal((0, 0), (second.Data!.ValuesAdded, second.Data.MappingsAdded));
            Assert.True(second.Data.ValuesDeactivated >= 1);
            Assert.DoesNotContain((await WithAsync(j => j.ListMappingsAsync(new UserJurisdictionQuery()))).Items, m => m.UserId == "dc-namchi");

            // "Copy officer mappings" adds it again
            Assert.Equal(1, (await WithAsync(j => j.SyncAsync(true, null))).Data!.MappingsAdded);
        }

        [Fact]
        public async Task Levels_are_master_lists_added_top_down_with_their_values()
        {
            await WithAsync(j => j.SyncAsync(false, null));
            var masters = await WithAsync(j => j.ListMastersAsync());
            Assert.True(masters.Single(m => m.Code == "forest-division").CanAdd);
            Assert.False(masters.Single(m => m.Code == "forest-range").CanAdd); // its parent list is not a level yet
            Assert.True(masters.Single(m => m.Code == "district").IsLevel);

            Assert.False((await WithAsync(j => j.SaveLevelAsync(new SaveJurisdictionLevelRequest { MasterCode = "forest-range" }))).Success);
            var division = await WithAsync(j => j.SaveLevelAsync(new SaveJurisdictionLevelRequest { MasterCode = "forest-division" }));
            Assert.True(division.Success, division.Message);
            Assert.Equal(("forest-division", "Territorial Division", 2), (division.Data!.Code, division.Data.Name, division.Data.ValueCount));
            var range = (await WithAsync(j => j.SaveLevelAsync(new SaveJurisdictionLevelRequest { MasterCode = "forest-range", Name = "Range" }))).Data!;
            Assert.Equal(("Territorial Division › Range", division.Data.Id, 3), (range.Path, range.ParentLevelId, range.ValueCount));
            Assert.False((await WithAsync(j => j.SaveLevelAsync(new SaveJurisdictionLevelRequest { MasterCode = "forest-range" }))).Success);

            // The transfer dialog's choices cascade (answers are the master's ids)
            var east = (await WithAsync(j => j.ChoicesAsync("forest-division", null))).Single(c => c.Text.StartsWith("East"));
            Assert.Equal("1", east.Value);
            var underEast = await WithAsync(j => j.ChoicesAsync("forest-range", east.Value));
            Assert.Equal(new[] { "Gangtok - GTK", "Rumtek - RMT" }, underEast.Select(c => c.Text).OrderBy(t => t));

            // Renamed in the master: the copy follows; a level under another cannot be deleted first
            _masters.Items["forest-range"][0] = new MasterItemInfo { Id = "11", Name = "Gangtok Range", Code = "GTK", ParentId = "1" };
            await WithAsync(j => j.SyncAsync(false, null));
            Assert.Contains((await WithAsync(j => j.ChoicesAsync("forest-range", "1"))), c => c.Text == "Gangtok Range - GTK");
            Assert.False((await WithAsync(j => j.DeleteLevelAsync(division.Data.Id))).Success);
            Assert.True((await WithAsync(j => j.DeleteLevelAsync(range.Id))).Success);

            // Existing levels keep their code and place; only renamed
            var district = (await WithAsync(j => j.ListLevelsAsync())).Single(l => l.Code == "district");
            var renamed = await WithAsync(j => j.SaveLevelAsync(new SaveJurisdictionLevelRequest { Id = district.Id, Name = "Zilla", Code = "zilla" }));
            Assert.Equal(("district", (int?)null, "Zilla"), (renamed.Data!.Code, renamed.Data.ParentLevelId, renamed.Data.Name));
            Assert.False((await WithAsync(j => j.DeleteLevelAsync(district.Id))).Success);
        }

        [Fact]
        public async Task Officers_are_listed_one_row_each_and_one_officers_places_are_replaced()
        {
            await WithAsync(j => j.SyncAsync(false, null));
            var namchi = await ValueIdAsync("district", "10");
            var gangtok = await ValueIdAsync("district", "20");
            var block = await ValueIdAsync("block", "101");
            Assert.True((await WithAsync(j => j.MapUsersAsync(new MapJurisdictionUsersRequest { ValueIds = { namchi, gangtok, block }, UserIds = { "guard1" } }, "admin"))).Success);

            // One row with the places per level; every district ticked → covers all
            var page = await WithAsync(j => j.ListOfficersAsync(new UserJurisdictionQuery { UserId = "guard1" }));
            var officer = Assert.Single(page.Items);
            Assert.Equal(1, page.Total);
            Assert.False(officer.WholeState);
            var districts = officer.Levels.Single(l => l.Mappings.Any(m => m.ValueId == namchi));
            Assert.Equal(2, districts.Mappings.Count);
            Assert.True(districts.CoversAll);
            Assert.False(officer.Levels.Single(l => l.Mappings.Any(m => m.ValueId == block)).CoversAll);

            // Searching by a place finds the officer, still with all their places
            var byPlace = await WithAsync(j => j.ListOfficersAsync(new UserJurisdictionQuery { Search = "Namchi Block" }));
            Assert.Equal(3, byPlace.Items.Single(o => o.UserId == "guard1").Levels.Sum(l => l.Mappings.Count));

            // Replacing: Gangtok stays, Namchi and the block go, nothing else is touched
            var set = await WithAsync(j => j.SetOfficerAsync(new SetOfficerJurisdictionsRequest { UserId = "guard1", ValueIds = { gangtok } }, "admin"));
            Assert.True(set.Success, set.Message);
            Assert.Equal("2 removed.", set.Message);
            var left = await WithAsync(j => j.ListMappingsAsync(new UserJurisdictionQuery { UserId = "guard1" }));
            Assert.Equal(gangtok, Assert.Single(left.Items).ValueId);

            // The whole state replaces the places; nothing removes every mapping; an unknown value is refused
            Assert.True((await WithAsync(j => j.SetOfficerAsync(new SetOfficerJurisdictionsRequest { UserId = "guard1", WholeState = true }, "admin"))).Success);
            Assert.True((await WithAsync(j => j.ListOfficersAsync(new UserJurisdictionQuery { UserId = "guard1" }))).Items.Single().WholeState);
            Assert.True((await WithAsync(j => j.SetOfficerAsync(new SetOfficerJurisdictionsRequest { UserId = "guard1" }, "admin"))).Success);
            Assert.Empty((await WithAsync(j => j.ListMappingsAsync(new UserJurisdictionQuery { UserId = "guard1" }))).Items);
            Assert.False((await WithAsync(j => j.SetOfficerAsync(new SetOfficerJurisdictionsRequest { UserId = "guard1", ValueIds = { 999999 } }, "admin"))).Success);
        }

        // ------------------------------------------------------------------ assignment and transfer

        /// <summary>Forest levels, officers mapped, the forest workflow published; the applicant chose Beat 111 (Rumtek? no: Gangtok › East).</summary>
        private async Task SetUpForestAsync()
        {
            await WithAsync(j => j.SyncAsync(false, null));
            foreach (var code in new[] { "forest-division", "forest-range", "forest-beat" })
                Assert.True((await WithAsync(j => j.SaveLevelAsync(new SaveJurisdictionLevelRequest { MasterCode = code }))).Success);

            async Task MapAsync(string user, string level, string id) =>
                Assert.Equal(1, (await WithAsync(async j => await j.MapUsersAsync(new MapJurisdictionUsersRequest { ValueIds = { await ValueIdAsync(level, id) }, UserIds = { user } }, "admin"))).Data);
            await MapAsync("guard1", "forest-beat", "111");   // Gangtok range, East
            await MapAsync("guard2", "forest-beat", "211");   // Soreng range, West
            await MapAsync("rfo1", "forest-range", "11");     // Gangtok range
            await MapAsync("rfo2", "forest-range", "21");     // Soreng range
            await MapAsync("dfo-east", "forest-division", "1");
            await MapAsync("dfo-west", "forest-division", "2");

            var (_, serviceId) = await _host.PublishServiceWithIdAsync(ForestWorkflow);
            using (var scope = _host.Scope())
            {
                var db = _host.Get<WorkflowDbContext>(scope);
                var service = await db.utblWfServices.FirstAsync(s => s.Id == serviceId);
                service.RoutingMapJson = """{"forest-beat":"data.beat","forest-range":"data.range","district":"data.district"}""";
                await db.SaveChangesAsync();
            }
            _host.Subjects.Add(SubjectId, "citizen", districtId: 10, dataJson: """{"beat":"111","range":"11","district":"10"}""");
            using (var scope = _host.Scope())
                Assert.True((await _host.Get<IWorkflowEngine>(scope).StartAsync("TEST_SERVICE", SubjectId, WorkflowTestHost.Actor("citizen"))).Success);
        }

        private async Task<TaskDetailDto?> ActionableAsync(string userId)
        {
            using var scope = _host.Scope();
            return (await _host.Get<IWorkflowQueryService>(scope).GetActionableTaskAsync(SubjectId, userId)).Data;
        }

        private async Task<WorkflowResult<ActionOutcomeDto>> ActAsync(string userId, string actionKey, Dictionary<string, string>? values = null, string? approver = null)
        {
            var task = await _host.SingleOpenTaskAsync(SubjectId);
            using var scope = _host.Scope();
            return await _host.Get<IWorkflowEngine>(scope).ExecuteActionAsync(new ExecuteActionRequest
            {
                TaskId = task.Id, ActionKey = actionKey, Remarks = "Applicant moved",
                Jurisdiction = values == null ? null : new JurisdictionChangeRequest { Values = values, ApproverUserId = approver }
            }, WorkflowTestHost.Actor(userId));
        }

        private async Task<Dictionary<string, string?>> InstanceValuesAsync() =>
            await DbAsync(async db =>
            {
                var instance = await db.utblWfInstances.SingleAsync(i => i.SubjectId == SubjectId);
                var rows = await (from j in db.utblWfInstanceJurisdictions
                                  join l in db.utblWfJurisdictionLevels on j.LevelId equals l.Id
                                  join v in db.utblWfJurisdictionValues on j.ValueId equals v.Id
                                  where j.InstanceId == instance.Id
                                  select new { l.Code, v.ExternalId }).ToListAsync();
                return rows.ToDictionary(r => r.Code, r => r.ExternalId);
            });

        [Fact]
        public async Task Steps_go_to_the_officers_covering_the_applications_value_at_their_level()
        {
            await SetUpForestAsync();

            // The beat answer gave the range and division above it too
            var values = await InstanceValuesAsync();
            Assert.Equal(("111", "11", "1", "10"), (values["forest-beat"], values["forest-range"], values["forest-division"], values["district"]));

            // Beat step: the beat's guard; not the other range's guard; the RFO covers the beat but is not a guard
            Assert.NotNull(await ActionableAsync("guard1"));
            Assert.Null(await ActionableAsync("guard2"));
            Assert.Null(await ActionableAsync("rfo1"));
            using (var scope = _host.Scope())
            {
                var query = _host.Get<IWorkflowQueryService>(scope);
                Assert.True((await query.GetSubjectSummariesAsync(new[] { SubjectId }, "guard1"))[SubjectId].NeedsMyAction);
                Assert.False((await query.GetSubjectSummariesAsync(new[] { SubjectId }, "guard2"))[SubjectId].NeedsMyAction);
            }

            Assert.True((await ActAsync("guard1", "fwd")).Success);
            Assert.NotNull(await ActionableAsync("rfo1"));
            Assert.Null(await ActionableAsync("rfo2"));

            Assert.True((await ActAsync("rfo1", "fwd")).Success);
            Assert.NotNull(await ActionableAsync("dfo-east"));  // the division covers its ranges and beats
            Assert.Null(await ActionableAsync("dfo-west"));
        }

        [Fact]
        public async Task Reassign_and_transfer_to_check_their_own_jurisdiction_level()
        {
            await SetUpForestAsync();

            // Reassign at Division level: only the DFO of the application's division
            using (var scope = _host.Scope())
            {
                var engine = _host.Get<IWorkflowEngine>(scope);
                Assert.Equal(WorkflowErrorCode.Forbidden, (await engine.ReassignAsync(
                    new ReassignRequest { SubjectId = SubjectId, TargetUserId = "guard1" }, WorkflowTestHost.Actor("dfo-west"))).ErrorCode);
                var reassigned = await engine.ReassignAsync(new ReassignRequest { SubjectId = SubjectId, TargetUserId = "guard1" }, WorkflowTestHost.Actor("dfo-east"));
                Assert.True(reassigned.Success, reassigned.Message);
            }

            // Transfer to a range officer: only the one covering the application's range
            async Task<WorkflowResult<ActionOutcomeDto>> HandToAsync(string target)
            {
                var task = await _host.SingleOpenTaskAsync(SubjectId);
                using var scope = _host.Scope();
                return await _host.Get<IWorkflowEngine>(scope).ExecuteActionAsync(
                    new ExecuteActionRequest { TaskId = task.Id, ActionKey = "handRfo", TargetUserId = target }, WorkflowTestHost.Actor("guard1"));
            }
            Assert.Equal(WorkflowErrorCode.Validation, (await HandToAsync("rfo2")).ErrorCode);
            Assert.True((await HandToAsync("rfo1")).Success);
            Assert.Equal("rfo1", (await _host.SingleOpenTaskAsync(SubjectId)).AssignedToId);
        }

        [Fact]
        public async Task A_transfer_changes_any_levels_rewrites_the_answers_and_moves_the_task()
        {
            await SetUpForestAsync();

            // The dialog offers the allowed levels top first, with the values now
            var move = (await ActionableAsync("guard1"))!.Actions.Single(a => a.Key == "move");
            Assert.Equal(new[] { "district", "forest-range", "forest-beat" }, move.TransferLevels.Select(l => l.Code));
            Assert.Equal(("11", "1"), (move.TransferLevels[1].CurrentValue, move.TransferLevels[1].ParentCurrentValue));

            // A changed range needs its beat chosen again; a beat must sit under the chosen range
            Assert.Contains("Choose the Beat again", (await ActAsync("guard1", "move", new() { ["forest-range"] = "21" })).Message);
            Assert.Contains("is not under", (await ActAsync("guard1", "move", new() { ["forest-range"] = "11", ["forest-beat"] = "211" })).Message);

            // To Soreng range / beat 211 (West division) and district 20: across hierarchies in one go
            var moved = await ActAsync("guard1", "move", new() { ["forest-range"] = "21", ["forest-beat"] = "211", ["district"] = "20" });
            Assert.True(moved.Success, moved.Message);
            var values = await InstanceValuesAsync();
            Assert.Equal(("211", "21", "2", "20"), (values["forest-beat"], values["forest-range"], values["forest-division"], values["district"]));

            // Same step; the new beat's guard has it now; the form's answers follow
            Assert.Equal("beat", (await _host.InstanceAsync(SubjectId)).CurrentNodeId);
            Assert.Equal(20, (await _host.InstanceAsync(SubjectId)).DistrictID);
            Assert.NotNull(await ActionableAsync("guard2"));
            Assert.Null(await ActionableAsync("guard1"));
            var answers = _host.Answers.Applied.Last(a => a.SubjectId == SubjectId).Values;
            Assert.Equal(("211", "21", "20"), (answers["beat"]?.ToString(), answers["range"]?.ToString(), answers["district"]?.ToString()));
        }

        [Fact]
        public async Task A_transfer_offers_the_levels_above_a_ticked_one_each_following_the_nearest_offered_level()
        {
            await SetUpForestAsync();
            var actions = (await ActionableAsync("guard1"))!.Actions;

            // Only Beat ticked: Division → Range → Beat, each under the one above
            var beat = actions.Single(a => a.Key == "moveBeat");
            Assert.Equal(new[] { "forest-division", "forest-range", "forest-beat" }, beat.TransferLevels.Select(l => l.Code));
            Assert.Equal(new string?[] { null, "forest-division", "forest-range" }, beat.TransferLevels.Select(l => l.ParentCode));

            // Division and Beat ticked, levels above and below off: Beat follows the Division dropdown (Range is decided by the beat)
            var skip = actions.Single(a => a.Key == "moveSkip");
            Assert.Equal(new[] { "forest-division", "forest-beat" }, skip.TransferLevels.Select(l => l.Code));
            Assert.Equal(("forest-division", "1"), (skip.TransferLevels[1].ParentCode, skip.TransferLevels[1].ParentCurrentValue));

            // The range follows from the chosen beat
            var moved = await ActAsync("guard1", "moveSkip", new() { ["forest-division"] = "2", ["forest-beat"] = "211" });
            Assert.True(moved.Success, moved.Message);
            var values = await InstanceValuesAsync();
            Assert.Equal(("211", "21", "2"), (values["forest-beat"], values["forest-range"], values["forest-division"]));
        }

        [Fact]
        public async Task A_transfer_asks_again_for_the_levels_below_that_the_application_has_unless_turned_off()
        {
            await SetUpForestAsync();
            var actions = (await ActionableAsync("guard1"))!.Actions;

            // Only Range ticked: the application's Beat is asked again under it
            Assert.Equal(new[] { "forest-range", "forest-beat" }, actions.Single(a => a.Key == "moveRange").TransferLevels.Select(l => l.Code));
            Assert.Contains("Choose the Beat again", (await ActAsync("guard1", "moveRange", new() { ["forest-range"] = "21" })).Message);

            // Turned off: only the Range; the Beat is cleared when the range changes
            Assert.Equal(new[] { "forest-range" }, actions.Single(a => a.Key == "moveRangeOnly").TransferLevels.Select(l => l.Code));
            var moved = await ActAsync("guard1", "moveRangeOnly", new() { ["forest-range"] = "21" });
            Assert.True(moved.Success, moved.Message);
            var values = await InstanceValuesAsync();
            Assert.Equal("21", values["forest-range"]);
            Assert.False(values.ContainsKey("forest-beat"));
        }

        [Fact]
        public async Task A_transfer_with_approval_waits_for_an_approver_of_the_configured_role_and_level()
        {
            await SetUpForestAsync();

            var asked = await ActAsync("guard1", "moveApproved", new() { ["forest-range"] = "12", ["forest-beat"] = "121" });
            Assert.True(asked.Success, asked.Message);
            Assert.Equal("111", (await InstanceValuesAsync())["forest-beat"]); // not moved yet
            Assert.Contains("already waiting", (await ActAsync("guard1", "moveApproved", new() { ["forest-range"] = "12", ["forest-beat"] = "121" })).Message);

            IReadOnlyList<TransferRequestDto> RequestsFor(string user)
            {
                using var scope = _host.Scope();
                return _host.Get<IWorkflowQueryService>(scope).GetTransferRequestsAsync(SubjectId, user).GetAwaiter().GetResult();
            }
            var pending = RequestsFor("dfo-east").Single();
            Assert.Equal((TransferRequestStatuses.Pending, true), (pending.Status, pending.CanDecide));
            Assert.Contains(pending.Changes, c => c.Title == "Range" && c.Old == "Gangtok" && c.New == "Rumtek");
            Assert.False(RequestsFor("dfo-west").Single().CanDecide); // another division
            Assert.False(RequestsFor("guard1").Single().CanDecide);   // asked for it

            using (var scope = _host.Scope())
            {
                var engine = _host.Get<IWorkflowEngine>(scope);
                Assert.False((await engine.DecideTransferAsync(new DecideTransferRequest { RequestId = pending.Id, Approve = true }, WorkflowTestHost.Actor("dfo-west"))).Success);
                var approved = await engine.DecideTransferAsync(new DecideTransferRequest { RequestId = pending.Id, Approve = true, Remarks = "OK" }, WorkflowTestHost.Actor("dfo-east"));
                Assert.True(approved.Success, approved.Message);
            }
            Assert.Equal(("121", "12"), ((await InstanceValuesAsync())["forest-beat"], (await InstanceValuesAsync())["forest-range"]));
            Assert.Equal(TransferRequestStatuses.Approved, RequestsFor("dfo-east").First().Status);

            // Rejected: nothing changes
            Assert.True((await ActAsync("guard1", "moveApproved", new() { ["forest-range"] = "11", ["forest-beat"] = "111" })).Success == false); // guard1 no longer covers beat 121
        }

        [Fact]
        public async Task The_officer_can_pick_the_approver_and_a_rejection_leaves_the_application_where_it_is()
        {
            await SetUpForestAsync();

            using (var scope = _host.Scope())
            {
                var task = await _host.SingleOpenTaskAsync(SubjectId);
                var approvers = await _host.Get<IWorkflowQueryService>(scope).GetTransferApproversAsync(task.Id, "moveChosen", "guard1");
                Assert.Equal(new[] { "rfo1", "rfo2" }, approvers.Data!.Select(u => u.UserId).OrderBy(u => u));
            }
            Assert.Contains("Choose who approves", (await ActAsync("guard1", "moveChosen", new() { ["forest-range"] = "12", ["forest-beat"] = "121" })).Message);
            Assert.False((await ActAsync("guard1", "moveChosen", new() { ["forest-range"] = "12", ["forest-beat"] = "121" }, approver: "dfo-east")).Success);
            Assert.True((await ActAsync("guard1", "moveChosen", new() { ["forest-range"] = "12", ["forest-beat"] = "121" }, approver: "rfo2")).Success);

            var requestId = await DbAsync(db => db.utblWfTransferRequests.Select(r => r.Id).SingleAsync());
            using (var scope = _host.Scope())
            {
                var engine = _host.Get<IWorkflowEngine>(scope);
                Assert.False((await engine.DecideTransferAsync(new DecideTransferRequest { RequestId = requestId, Approve = true }, WorkflowTestHost.Actor("rfo1"))).Success);
                Assert.True((await engine.DecideTransferAsync(new DecideTransferRequest { RequestId = requestId, Approve = false, Remarks = "Stay" }, WorkflowTestHost.Actor("rfo2"))).Success);
            }
            Assert.Equal("111", (await InstanceValuesAsync())["forest-beat"]);
            Assert.Equal(TransferRequestStatuses.Rejected, await DbAsync(db => db.utblWfTransferRequests.Select(r => r.Status).SingleAsync()));
            Assert.NotNull(await ActionableAsync("guard1"));
        }

        // ------------------------------------------------------------------ form questions of a level

        [Fact]
        public async Task A_forms_jurisdiction_question_routes_the_application_without_a_routing_map()
        {
            await WithAsync(j => j.SyncAsync(false, null));
            foreach (var code in new[] { "forest-division", "forest-range", "forest-beat" })
                Assert.True((await WithAsync(j => j.SaveLevelAsync(new SaveJurisdictionLevelRequest { MasterCode = code }))).Success);
            Assert.Equal(1, (await WithAsync(async j => await j.MapUsersAsync(new MapJurisdictionUsersRequest { ValueIds = { await ValueIdAsync("forest-beat", "111") }, UserIds = { "guard1" } }, "admin"))).Data);

            // The form asks the beat (any question name); the application type has no routing map of its own
            _host.Forms.Fields["forest-form"] = new()
            {
                new() { Name = "applicantName", Title = "Name", Type = "text" },
                new() { Name = "myBeat", Title = "Beat", Type = "dropdown", JurisdictionLevel = "forest-beat" }
            };
            var (_, serviceId) = await _host.PublishServiceWithIdAsync(ForestWorkflow);
            using (var scope = _host.Scope())
            {
                var db = _host.Get<WorkflowDbContext>(scope);
                var service = await db.utblWfServices.FirstAsync(s => s.Id == serviceId);
                service.FormId = "forest-form";
                service.RoutingMapJson = null;
                await db.SaveChangesAsync();

                // An entry of its own wins; an empty one turns the level off
                var access = _host.Get<Services.Directory.WorkflowJurisdictionAccess>(scope);
                Assert.Equal("""{"forest-beat":"data.myBeat"}""", await access.RoutingMapAsync(service));
                Assert.Equal("""{"forest-beat":"data.other"}""", await access.RoutingMapAsync("forest-form", """{"forest-beat":"data.other"}"""));
                Assert.Null(await access.RoutingMapAsync("forest-form", """{"forest-beat":""}"""));
            }

            _host.Subjects.Add(SubjectId, "citizen", districtId: 10, dataJson: """{"myBeat":"111"}""");
            using (var scope = _host.Scope())
                Assert.True((await _host.Get<IWorkflowEngine>(scope).StartAsync("TEST_SERVICE", SubjectId, WorkflowTestHost.Actor("citizen"))).Success);

            var values = await InstanceValuesAsync();
            Assert.Equal(("111", "11", "1"), (values["forest-beat"], values["forest-range"], values["forest-division"]));
            Assert.NotNull(await ActionableAsync("guard1"));
        }

        [Fact]
        public async Task An_answer_added_to_the_master_since_the_last_sync_is_synced_when_the_application_is_routed()
        {
            await WithAsync(j => j.SyncAsync(false, null));
            foreach (var code in new[] { "forest-division", "forest-range", "forest-beat" })
                Assert.True((await WithAsync(j => j.SaveLevelAsync(new SaveJurisdictionLevelRequest { MasterCode = code }))).Success);

            // A new range and beat in the master after the sync; the form offers them at once (read from the master)
            _masters.Items["forest-range"].Add(new MasterItemInfo { Id = "13", Name = "Pakyong", ParentId = "1" });
            _masters.Items["forest-beat"].Add(new MasterItemInfo { Id = "131", Name = "Rhenock", ParentId = "13" });
            _host.Forms.Fields["forest-form"] = new() { new() { Name = "beat", Type = "dropdown", JurisdictionLevel = "forest-beat" } };
            Assert.Contains(await WithAsync(j => j.FormChoicesAsync("forest-beat", null, "13", "forest-form")), c => c.Value == "131");

            var (_, serviceId) = await _host.PublishServiceWithIdAsync(ForestWorkflow);
            using (var scope = _host.Scope())
            {
                var db = _host.Get<WorkflowDbContext>(scope);
                (await db.utblWfServices.FirstAsync(s => s.Id == serviceId)).FormId = "forest-form";
                await db.SaveChangesAsync();
            }
            _host.Subjects.Add(SubjectId, "citizen", districtId: 10, dataJson: """{"beat":"131"}""");
            using (var scope = _host.Scope())
                Assert.True((await _host.Get<IWorkflowEngine>(scope).StartAsync("TEST_SERVICE", SubjectId, WorkflowTestHost.Actor("citizen"))).Success);

            // Synced while routing: the beat, its new range above it, and the division
            var values = await InstanceValuesAsync();
            Assert.Equal(("131", "13", "1"), (values["forest-beat"], values["forest-range"], values["forest-division"]));
        }

        [Fact]
        public async Task Form_choices_cascade_across_skipped_levels_and_offer_only_what_leads_to_an_answer()
        {
            await WithAsync(j => j.SyncAsync(false, null));
            foreach (var code in new[] { "forest-division", "forest-range", "forest-beat" })
                Assert.True((await WithAsync(j => j.SaveLevelAsync(new SaveJurisdictionLevelRequest { MasterCode = code }))).Success);
            _masters.Items["forest-division"].Add(new MasterItemInfo { Id = "3", Name = "North Territorial" }); // no ranges: read from the master now, no sync

            // The form asks the division and the beat (no range question)
            _host.Forms.Fields["forest-form"] = new()
            {
                new() { Name = "division", Type = "dropdown", JurisdictionLevel = "forest-division" },
                new() { Name = "beat", Type = "dropdown", JurisdictionLevel = "forest-beat" }
            };
            var divisions = await WithAsync(j => j.FormChoicesAsync("forest-division", null, null, "forest-form"));
            Assert.Equal(new[] { "East Territorial", "West Territorial" }, divisions.Select(c => c.Text));
            Assert.Contains(await WithAsync(j => j.FormChoicesAsync("forest-division", null, null, null)), c => c.Text == "North Territorial");

            var beats = await WithAsync(j => j.FormChoicesAsync("forest-beat", "forest-division", "1", "forest-form"));
            Assert.Equal(new[] { "Ranka", "Sang" }, beats.Select(c => c.Text));
            Assert.Equal(new[] { "111" }, (await WithAsync(j => j.FormChoicesAsync("forest-beat", null, "11", "forest-form"))).Select(c => c.Value));
            Assert.Empty(await WithAsync(j => j.FormChoicesAsync("forest-beat", "forest-beat", "111", null))); // not a level above

            // Processing locations: no district without an office with a location; only the locations the type offers
            _masters.Items["processing-office"].AddRange(new[]
            {
                new MasterItemInfo { Id = "501", Name = "SDM Namchi", ParentId = "10" },
                new MasterItemInfo { Id = "502", Name = "SDM Gangtok", ParentId = "20" } // no locations
            });
            _masters.Items["processing-location"].AddRange(new[]
            {
                new MasterItemInfo { Id = "5011", Name = "Namthang BAC", Code = "BAC/NMTG", ParentId = "501" },
                new MasterItemInfo { Id = "5012", Name = "Jorethang BAC", Code = "BAC/JRT", ParentId = "501" }
            });
            await WithAsync(j => j.SyncAsync(false, null));
            _host.Forms.Fields["location-form"] = new()
            {
                new() { Name = "district", Type = "dropdown", JurisdictionLevel = "district" },
                new() { Name = "office", Type = "dropdown", JurisdictionLevel = "office" },
                new() { Name = "location", Type = "dropdown", JurisdictionLevel = "location" }
            };
            Assert.Equal(new[] { "Namchi" }, (await WithAsync(j => j.FormChoicesAsync("district", null, null, "location-form"))).Select(c => c.Text));
            Assert.Equal(new[] { "SDM Gangtok" }, (await WithAsync(j => j.FormChoicesAsync("office", null, "20", null))).Select(c => c.Text));
            Assert.Empty(await WithAsync(j => j.FormChoicesAsync("office", null, "20", "location-form")));

            var (_, serviceId) = await _host.PublishServiceWithIdAsync(ForestWorkflow);
            using (var scope = _host.Scope())
            {
                var db = _host.Get<WorkflowDbContext>(scope);
                (await db.utblWfServices.FirstAsync(s => s.Id == serviceId)).FormId = "location-form";
                await db.SaveChangesAsync();
            }
            var jorethang = await ValueIdAsync("location", "5012");
            Assert.True((await WithAsync(j => j.SaveOfferedValuesAsync(serviceId, new SaveOfferedValuesRequest { ValueIds = { jorethang } }))).Success);
            var officeId = (await WithAsync(j => j.FormChoicesAsync("office", null, "10", "location-form"))).Single().Value;
            Assert.Equal(new[] { "Jorethang BAC - BAC/JRT" }, (await WithAsync(j => j.FormChoicesAsync("location", null, officeId, "location-form"))).Select(c => c.Text));
        }

        // ------------------------------------------------------------------ fakes

        private sealed class FakeMasters : IWorkflowMasterCatalog
        {
            public Dictionary<string, List<MasterItemInfo>> Items { get; } = new()
            {
                ["district"] = new() { new() { Id = "10", Name = "Namchi" }, new() { Id = "20", Name = "Gangtok" } },
                ["block"] = new() { new() { Id = "101", Name = "Namchi Block", ParentId = "10" }, new() { Id = "201", Name = "Gangtok Block", ParentId = "20" } },
                ["gpu"] = new() { new() { Id = "1011", Name = "Assangthang", ParentId = "101" } },
                ["forest-division"] = new() { new() { Id = "1", Name = "East Territorial" }, new() { Id = "2", Name = "West Territorial" } },
                ["forest-range"] = new()
                {
                    new() { Id = "11", Name = "Gangtok", Code = "GTK", ParentId = "1" }, new() { Id = "12", Name = "Rumtek", Code = "RMT", ParentId = "1" },
                    new() { Id = "21", Name = "Soreng", Code = "SRG", ParentId = "2" }
                },
                ["forest-beat"] = new()
                {
                    new() { Id = "111", Name = "Ranka", ParentId = "11" }, new() { Id = "121", Name = "Sang", ParentId = "12" }, new() { Id = "211", Name = "Rinchenpong", ParentId = "21" }
                },
                ["processing-office"] = new(),
                ["processing-location"] = new()
            };

            public Task<IReadOnlyList<MasterListInfo>> GetListsAsync(CancellationToken cancellationToken = default) =>
                Task.FromResult<IReadOnlyList<MasterListInfo>>(new List<MasterListInfo>
                {
                    new() { Code = "district", Name = "District" }, new() { Code = "block", Name = "Block", ParentCode = "district" },
                    new() { Code = "gpu", Name = "GPU", ParentCode = "block" },
                    new() { Code = "forest-division", Name = "Territorial Division" },
                    new() { Code = "forest-range", Name = "Range", ParentCode = "forest-division" },
                    new() { Code = "forest-beat", Name = "Beat", ParentCode = "forest-range" },
                    new() { Code = "processing-office", Name = "Processing office", ParentCode = "district" },
                    new() { Code = "processing-location", Name = "Location code", ParentCode = "processing-office" }
                });

            public Task<IReadOnlyList<MasterItemInfo>> GetItemsAsync(string listCode, CancellationToken cancellationToken = default) =>
                Task.FromResult<IReadOnlyList<MasterItemInfo>>(Items.TryGetValue(listCode, out var items) ? items.ToList() : new List<MasterItemInfo>());
        }

        private sealed class FakeOfficerZones : IWorkflowOfficerZoneSource
        {
            public Task<IReadOnlyList<OfficerZone>> GetOfficerZonesAsync(CancellationToken cancellationToken = default) =>
                Task.FromResult<IReadOnlyList<OfficerZone>>(new List<OfficerZone>
                {
                    new() { UserId = "dc-namchi", Level = WfZoneLevel.District, DistrictID = 10 },
                    new() { UserId = "bdo-gangtok", Level = WfZoneLevel.Block, BlockID = 201 },
                    new() { UserId = "secretary", Level = WfZoneLevel.State }
                });
        }
    }
}
