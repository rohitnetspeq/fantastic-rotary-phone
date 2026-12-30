using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ATOGRegistration.Workflow.Data;
using ATOGRegistration.Workflow.Interfaces;
using ATOGRegistration.Workflow.Interfaces.Adapters;
using ATOGRegistration.Workflow.Models.Constants;
using ATOGRegistration.Workflow.Models.Dtos;
using ATOGRegistration.Workflow.Models.Dtos.Adapters;
using ATOGRegistration.Workflow.Models.Dtos.Definitions;
using ATOGRegistration.Workflow.Models.Dtos.Directory;
using ATOGRegistration.Workflow.Models.Dtos.Runtime;
using ATOGRegistration.Workflow.Models.Enums;
using ATOGRegistration.Workflow.Tests.Infrastructure;

namespace ATOGRegistration.Workflow.Tests
{
    /// <summary>
    /// Processing locations (District → To be issued from → Location code) as master lists: officers mapped to a location
    /// or a whole office, what an application type offers, and "Change jurisdiction" moving an application to another
    /// location or district's workflow.
    /// </summary>
    public class WorkflowLocationTests : IDisposable
    {
        private const string SubjectId = "app-1";
        private const string Namchi = "10", Gangtok = "20";
        private const string SdmNamchi = "501", BdoGangtok = "502", Nmtg = "5011", Temi = "5012", Martam = "5021";
        private const string Checker1 = "checker-nmtg", Checker2 = "checker-temi", Checker3 = "checker-mar", OfficeAdmin = "sdm-admin", Applicant = "citizen1";

        // Checkers of the chosen location verify; an administrator of the office approves
        private const string LocationWorkflow = """
        {
          "code": "LOC_WF",
          "nodes": [
            { "id": "trigger", "type": "applicationSubmitted", "name": "Submitted" },
            { "id": "check", "type": "review", "name": "Checker",
              "params": { "assign": { "by": "role", "roles": ["Checker"], "jurisdictionLevel": "location" },
                "actions": [
                  { "key": "fwd", "kind": "wired", "label": "Forward" },
                  { "key": "move", "kind": "jurisdiction", "label": "Change location", "transferLevels": ["location"] }
                ] } },
            { "id": "approve", "type": "review", "name": "Approval",
              "params": { "assign": { "by": "role", "roles": ["Office Admin"], "jurisdictionLevel": "office" },
                "actions": [ { "key": "ok", "kind": "wired", "label": "Approve", "finalApproval": true } ] } },
            { "id": "done", "type": "end", "name": "Done", "params": { "outcome": "Approved" } }
          ],
          "connections": [
            { "from": "trigger", "output": "next", "to": "check" },
            { "from": "check", "output": "fwd", "to": "approve" },
            { "from": "approve", "output": "ok", "to": "done" }
          ]
        }
        """;

        private readonly WorkflowTestHost _host;

        public WorkflowLocationTests()
        {
            _host = new WorkflowTestHost(configure: (services, _) => services.AddSingleton<IWorkflowMasterCatalog>(new LocationMasters()));
            _host.Directory
                .AddUser(Checker1, "Checker")
                .AddUser(Checker2, "Checker")
                .AddUser(Checker3, "Checker")
                .AddUser(OfficeAdmin, "Office Admin")
                .AddUser(Applicant, "Citizen");
        }

        public void Dispose() => _host.Dispose();

        private async Task<long> ValueIdAsync(string levelCode, string externalId)
        {
            using var scope = _host.Scope();
            return await _host.Get<WorkflowDbContext>(scope).utblWfJurisdictionValues
                .Where(v => v.Level.Code == levelCode && v.ExternalId == externalId).Select(v => v.Id).SingleAsync();
        }

        /// <summary>Namchi: SDM office with BAC/NMTG and BAC/TEMI. Gangtok: BDO office with BAC/MAR. Officers mapped.</summary>
        private async Task<Guid> SetUpAsync(bool textAnswers = false)
        {
            using (var scope = _host.Scope())
            {
                var jurisdictions = _host.Get<IWorkflowJurisdictions>(scope);
                Assert.True((await jurisdictions.SyncAsync(false, null)).Success);
            }
            async Task MapAsync(string user, string level, string id)
            {
                var valueId = await ValueIdAsync(level, id);
                using var scope = _host.Scope();
                Assert.Equal(1, (await _host.Get<IWorkflowJurisdictions>(scope).MapUsersAsync(
                    new MapJurisdictionUsersRequest { ValueIds = { valueId }, UserIds = { user } }, null)).Data);
            }
            await MapAsync(Checker1, "location", Nmtg);
            await MapAsync(Checker2, "location", Temi);
            await MapAsync(Checker3, "location", Martam);
            await MapAsync(OfficeAdmin, "office", SdmNamchi);

            var (_, serviceId) = await _host.PublishServiceWithIdAsync(LocationWorkflow);
            using (var scope = _host.Scope())
            {
                var db = _host.Get<WorkflowDbContext>(scope);
                var service = await db.utblWfServices.FirstAsync(s => s.Id == serviceId);
                service.RoutingMapJson = """{"district":"data.district","office":"data.office","location":"data.location"}""";
                await db.SaveChangesAsync();
            }

            // The applicant chose Namchi → SDM office → Namthang BAC (numbers, or text as dropdowns give them)
            _host.Subjects.Add(SubjectId, Applicant, districtId: 0, dataJson: textAnswers
                ? $$"""{"district":"{{Namchi}}","office":"{{SdmNamchi}}","location":"{{Nmtg}}"}"""
                : $$"""{"district":{{Namchi}},"office":{{SdmNamchi}},"location":{{Nmtg}}}""");
            return serviceId;
        }

        private async Task StartAsync()
        {
            using var scope = _host.Scope();
            var started = await _host.Get<IWorkflowEngine>(scope).StartAsync("TEST_SERVICE", SubjectId, WorkflowTestHost.Actor(Applicant));
            Assert.True(started.Success, started.Message);
        }

        private async Task<TaskDetailDto?> ActionableAsync(string userId)
        {
            using var scope = _host.Scope();
            return (await _host.Get<IWorkflowQueryService>(scope).GetActionableTaskAsync(SubjectId, userId)).Data;
        }

        private async Task<WorkflowResult<ActionOutcomeDto>> ActAsync(string userId, string actionKey, string? location = null)
        {
            var task = await _host.SingleOpenTaskAsync(SubjectId);
            using var scope = _host.Scope();
            return await _host.Get<IWorkflowEngine>(scope).ExecuteActionAsync(new ExecuteActionRequest
            {
                TaskId = task.Id, ActionKey = actionKey, Remarks = "Applicant lives in Martam",
                Jurisdiction = location == null ? null : new JurisdictionChangeRequest { Values = { ["location"] = location } }
            }, WorkflowTestHost.Actor(userId));
        }

        private async Task<Dictionary<string, string?>> InstanceValuesAsync()
        {
            using var scope = _host.Scope();
            var db = _host.Get<WorkflowDbContext>(scope);
            var instance = await db.utblWfInstances.SingleAsync(i => i.SubjectId == SubjectId);
            return await db.utblWfInstanceJurisdictions.Where(j => j.InstanceId == instance.Id)
                .Select(j => new { j.Value.Level.Code, j.Value.ExternalId })
                .ToDictionaryAsync(j => j.Code, j => j.ExternalId);
        }

        [Fact]
        public async Task Only_officers_of_the_chosen_location_or_its_office_can_act()
        {
            await SetUpAsync();
            await StartAsync();

            var values = await InstanceValuesAsync();
            Assert.Equal((Namchi, SdmNamchi, Nmtg), (values["district"], values["office"], values["location"]));
            Assert.Equal(10, (await _host.InstanceAsync(SubjectId)).DistrictID);

            Assert.NotNull(await ActionableAsync(Checker1));
            Assert.Null(await ActionableAsync(Checker2));   // another location of the same office
            Assert.Null(await ActionableAsync(Checker3));   // another district
            Assert.Null(await ActionableAsync(OfficeAdmin)); // mapped to the office, but not a checker

            using (var scope = _host.Scope())
            {
                var lists = await _host.Get<IWorkflowQueryService>(scope).GetSubjectSummariesAsync(new[] { SubjectId }, Checker1);
                Assert.True(lists[SubjectId].NeedsMyAction);
                Assert.False((await _host.Get<IWorkflowQueryService>(scope).GetSubjectSummariesAsync(new[] { SubjectId }, Checker2))[SubjectId].NeedsMyAction);
            }

            // The office-level step: the office's administrator, mapped to the whole office
            Assert.True((await ActAsync(Checker1, "fwd")).Success);
            Assert.NotNull(await ActionableAsync(OfficeAdmin));
            Assert.True((await ActAsync(OfficeAdmin, "ok")).Success);
        }

        [Fact]
        public async Task Change_jurisdiction_moves_the_application_to_the_new_locations_officers()
        {
            await SetUpAsync();
            await StartAsync();

            var moved = await ActAsync(Checker1, "move", Martam);
            Assert.True(moved.Success, moved.Message);

            // Same step and status; the location's office and district follow from the master lists
            var instance = await _host.InstanceAsync(SubjectId);
            var task = await _host.SingleOpenTaskAsync(SubjectId);
            Assert.Equal(("check", WfStatus.UnderReview), (instance.CurrentNodeId, instance.Status));
            var values = await InstanceValuesAsync();
            Assert.Equal((Gangtok, BdoGangtok, Martam), (values["district"], values["office"], values["location"]));
            Assert.Equal((20L, 20L), (instance.DistrictID!.Value, task.DistrictID!.Value));
            Assert.Equal(await ValueIdAsync("location", Martam), task.JurisdictionValueId);
            Assert.Null(task.ClaimedById);

            Assert.Null(await ActionableAsync(Checker1));
            Assert.NotNull(await ActionableAsync(Checker3));

            // The answers the routing map points at are updated
            var answers = Assert.Single(_host.Answers.Applied).Values;
            Assert.Equal(20L, Convert.ToInt64(answers["district"]));
            Assert.Equal(502L, Convert.ToInt64(answers["office"]));
            Assert.Equal(5021L, Convert.ToInt64(answers["location"]));

            // The history says what changed
            using var scope = _host.Scope();
            var entry = (await _host.Get<IWorkflowQueryService>(scope).GetTimelineAsync(SubjectId)).Single(e => e.EventType == AuditEvents.JurisdictionChanged);
            Assert.Equal("Applicant lives in Martam", entry.Remarks);
            Assert.Contains(entry.Changes!, c => c.Title == "Location code" && c.Old == "Namthang BAC" && c.New == "Martam BAC");
            Assert.Contains(entry.Changes!, c => c.Title == "Office (to be issued from)" && c.New == "Office of the Block Development Officer");
        }

        [Fact]
        public async Task Change_jurisdiction_keeps_text_answers_as_text()
        {
            await SetUpAsync(textAnswers: true);
            await StartAsync();

            Assert.True((await ActAsync(Checker1, "move", Temi)).Success);
            var answers = Assert.Single(_host.Answers.Applied).Values;
            Assert.Equal((object)Temi, answers["location"]);
            Assert.Equal((object)Namchi, answers["district"]);
        }

        [Fact]
        public async Task An_application_type_offers_only_its_locations_in_the_form_and_in_a_transfer()
        {
            var serviceId = await SetUpAsync();
            using (var scope = _host.Scope())
            {
                var jurisdictions = _host.Get<IWorkflowJurisdictions>(scope);
                var nmtg = await ValueIdAsync("location", Nmtg);
                var temi = await ValueIdAsync("location", Temi);
                Assert.True((await jurisdictions.SaveOfferedValuesAsync(serviceId, new SaveOfferedValuesRequest { ValueIds = { nmtg, temi } })).Success);
                var offered = await jurisdictions.GetOfferedValuesAsync(serviceId);
                Assert.Equal(new[] { "Namchi › Office of the Sub Divisional Magistrate › Namthang BAC - BAC/NMTG", "Namchi › Office of the Sub Divisional Magistrate › Temi-Tarku BAC - BAC/TEMI" },
                    offered.Levels.Single(l => l.Code == "location").Values.Where(v => v.Offered).Select(v => v.Path));

                // The form asks District → Office → Location: only Namchi's SDM office and its two locations
                var db = _host.Get<WorkflowDbContext>(scope);
                (await db.utblWfServices.FirstAsync(s => s.Id == serviceId)).FormId = "location-form";
                await db.SaveChangesAsync();
                _host.Forms.Fields["location-form"] = new()
                {
                    new() { Name = "district", Type = "dropdown", JurisdictionLevel = "district" },
                    new() { Name = "office", Type = "dropdown", JurisdictionLevel = "office" },
                    new() { Name = "location", Type = "dropdown", JurisdictionLevel = "location" }
                };
                Assert.Equal(new[] { Namchi }, (await jurisdictions.FormChoicesAsync("district", null, null, "location-form")).Select(c => c.Value));
                Assert.Empty(await jurisdictions.FormChoicesAsync("office", null, Gangtok, "location-form"));
                Assert.Equal(new[] { "Namthang BAC - BAC/NMTG", "Temi-Tarku BAC - BAC/TEMI" },
                    (await jurisdictions.FormChoicesAsync("location", null, SdmNamchi, "location-form")).Select(c => c.Text));
            }
            await StartAsync();

            Assert.Equal(WorkflowErrorCode.Validation, (await ActAsync(Checker1, "move", Martam)).ErrorCode);
            Assert.Equal(WorkflowErrorCode.Validation, (await ActAsync(Checker1, "move", Nmtg)).ErrorCode); // already there
            Assert.True((await ActAsync(Checker1, "move", Temi)).Success);
            Assert.NotNull(await ActionableAsync(Checker2));
        }

        [Theory]
        [InlineData(JurisdictionChangeModes.Switch, true)]
        [InlineData(JurisdictionChangeModes.Keep, false)]
        [InlineData(null, false)]
        public async Task Moving_to_a_district_with_its_own_workflow_follows_the_setting(string? mode, bool switches)
        {
            var serviceId = await SetUpAsync();

            // Gangtok follows its own workflow, which also has a "check" step
            using (var scope = _host.Scope())
            {
                var definitions = _host.Get<IWorkflowDefinitionService>(scope);
                var other = await definitions.CreateAsync(new CreateDefinitionRequest
                {
                    Code = "GANGTOK_WF", Name = "Gangtok", DefinitionJson = LocationWorkflow.Replace("\"name\": \"Checker\"", "\"name\": \"Gangtok checker\"")
                }, WorkflowTestHost.Admin);
                Assert.True((await definitions.PublishAsync(other.Data!.Id, WorkflowTestHost.Admin)).Success);

                var catalog = _host.Get<IWorkflowServiceCatalog>(scope);
                var service = (await catalog.GetAsync(serviceId)).Data!;
                var saved = await catalog.UpdateAsync(serviceId, new SaveServiceRequest
                {
                    Code = service.Code, Name = service.Name, WorkflowCode = service.WorkflowCode, UseWorkflowEngine = true,
                    RoutingMapJson = service.RoutingMapJson, OnJurisdictionChange = mode,
                    DistrictWorkflows = new() { new ServiceDistrictWorkflowDto { DistrictID = 20, WorkflowCode = "GANGTOK_WF" } }
                }, WorkflowTestHost.Admin);
                Assert.True(saved.Success, saved.Message);
            }
            await StartAsync();
            var before = (await _host.InstanceAsync(SubjectId)).DefinitionId;

            Assert.True((await ActAsync(Checker1, "move", Martam)).Success);

            var instance = await _host.InstanceAsync(SubjectId);
            Assert.Equal(switches, instance.DefinitionId != before);
            Assert.Equal(("check", switches ? "Gangtok checker" : "Checker"), (instance.CurrentNodeId, instance.CurrentNodeName));
            Assert.NotNull(await ActionableAsync(Checker3));
        }

        /// <summary>Districts, and the master lists "processing-office" (under District) and "processing-location".</summary>
        private sealed class LocationMasters : IWorkflowMasterCatalog
        {
            private readonly Dictionary<string, List<MasterItemInfo>> _items = new()
            {
                ["district"] = new() { new() { Id = Namchi, Name = "Namchi" }, new() { Id = Gangtok, Name = "Gangtok" } },
                ["processing-office"] = new()
                {
                    new() { Id = SdmNamchi, Name = "Office of the Sub Divisional Magistrate", ParentId = Namchi },
                    new() { Id = BdoGangtok, Name = "Office of the Block Development Officer", ParentId = Gangtok }
                },
                ["processing-location"] = new()
                {
                    new() { Id = Nmtg, Name = "Namthang BAC", Code = "BAC/NMTG", ParentId = SdmNamchi },
                    new() { Id = Temi, Name = "Temi-Tarku BAC", Code = "BAC/TEMI", ParentId = SdmNamchi },
                    new() { Id = Martam, Name = "Martam BAC", Code = "BAC/MAR", ParentId = BdoGangtok }
                }
            };

            public Task<IReadOnlyList<MasterListInfo>> GetListsAsync(CancellationToken cancellationToken = default) =>
                Task.FromResult<IReadOnlyList<MasterListInfo>>(new List<MasterListInfo>
                {
                    new() { Code = "district", Name = "District" },
                    new() { Code = "processing-office", Name = "Processing office", ParentCode = "district" },
                    new() { Code = "processing-location", Name = "Location code", ParentCode = "processing-office" }
                });

            public Task<IReadOnlyList<MasterItemInfo>> GetItemsAsync(string listCode, CancellationToken cancellationToken = default) =>
                Task.FromResult<IReadOnlyList<MasterItemInfo>>(_items.TryGetValue(listCode, out var items) ? items.ToList() : new List<MasterItemInfo>());
        }
    }
}
