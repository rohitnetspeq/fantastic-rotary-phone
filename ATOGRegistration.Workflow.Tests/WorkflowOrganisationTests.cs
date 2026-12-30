using Microsoft.EntityFrameworkCore;
using ATOGRegistration.Workflow.Data;
using Microsoft.Extensions.DependencyInjection;
using ATOGRegistration.Workflow.Interfaces;
using ATOGRegistration.Workflow.Interfaces.Adapters;
using ATOGRegistration.Workflow.Models.Constants;
using ATOGRegistration.Workflow.Models.Dtos;
using ATOGRegistration.Workflow.Models.Dtos.Directory;
using ATOGRegistration.Workflow.Models.Dtos.Runtime;
using ATOGRegistration.Workflow.Tests.Infrastructure;

namespace ATOGRegistration.Workflow.Tests
{
    /// <summary>
    /// Departments / sections and designations (copied from the master lists) and postings: a leave request goes to the
    /// Section Officer of the applicant's own section, then to the Under Secretary of the department above it; senior
    /// applicants go straight to the Principal Director.
    /// </summary>
    public class WorkflowOrganisationTests : IDisposable
    {
        private const string SubjectId = "leave-1";
        private const string Clerk = "clerk", SeniorApplicant = "senior", Unposted = "newjoinee";
        private const string SoAccounts = "so-accts", SoEstablishment = "so-estab", UsAdmin = "us-admin", Director = "pd";

        private const string Definition = """
        {
          "code": "LEAVE_WF",
          "nodes": [
            { "id": "trigger", "type": "applicationSubmitted", "name": "Leave applied" },
            { "id": "who", "type": "condition", "name": "Senior applicant?",
              "params": { "cases": [ { "key": "senior", "when": { "all": [ { "field": "applicant.designationLevel", "op": "gte", "value": 8 } ] } } ] } },
            { "id": "section", "type": "review", "name": "Section Officer",
              "params": {
                "assign": { "by": "role", "roles": ["Officer"], "orgUnitFrom": "applicant", "designationIds": [__SO__] },
                "actions": [ { "key": "fwd", "kind": "wired", "label": "Recommend" } ] } },
            { "id": "dept", "type": "review", "name": "Under Secretary",
              "params": {
                "assign": { "by": "role", "roles": ["Officer"], "orgUnitFrom": "applicantParent", "designationIds": [__US__] },
                "actions": [ { "key": "ok", "kind": "wired", "label": "Sanction" } ] } },
            { "id": "director", "type": "review", "name": "Principal Director",
              "params": {
                "assign": { "by": "role", "roles": ["Officer"], "designationIds": [__PD__] },
                "actions": [ { "key": "ok", "kind": "wired", "label": "Sanction" } ] } },
            { "id": "sanctioned", "type": "end", "name": "Sanctioned", "params": { "outcome": "Approved" } }
          ],
          "connections": [
            { "from": "trigger", "output": "next", "to": "who" },
            { "from": "who", "output": "senior", "to": "director" },
            { "from": "who", "output": "default", "to": "section" },
            { "from": "section", "output": "fwd", "to": "dept" },
            { "from": "dept", "output": "ok", "to": "sanctioned" },
            { "from": "director", "output": "ok", "to": "sanctioned" }
          ]
        }
        """;

        private readonly FakeMasters _masters = new();
        private readonly WorkflowTestHost _host;
        private int _admin, _accounts, _establishment, _so, _us, _pd, _clerkDesignation;

        public WorkflowOrganisationTests()
        {
            _host = new WorkflowTestHost(configure: (services, _) => services.AddSingleton<IWorkflowMasterCatalog>(_masters));
            foreach (var officer in new[] { SoAccounts, SoEstablishment, UsAdmin, Director })
                _host.Directory.AddUser(officer, "Officer");
            foreach (var employee in new[] { Clerk, SeniorApplicant, Unposted })
                _host.Directory.AddUser(employee, "Employee");
        }

        public void Dispose() => _host.Dispose();

        private async Task SetUpOrganisationAsync()
        {
            using var scope = _host.Scope();
            var org = _host.Get<IWorkflowOrganisation>(scope);

            var synced = await org.SyncFromMastersAsync();
            Assert.True(synced.Success, synced.Message);
            Assert.Equal(4, synced.Data!.DesignationsAdded);

            var units = (await org.ListUnitsAsync()).ToDictionary(u => u.Code, u => u.Id);
            var designations = (await org.ListDesignationsAsync()).ToDictionary(d => d.Code, d => d.Id);
            (_admin, _accounts, _establishment) = (units["ADMIN"], units["ACCTS"], units["ESTAB"]);
            (_clerkDesignation, _so, _us, _pd) = (designations["CLERK"], designations["SO"], designations["US"], designations["PD"]);

            async Task Post(string user, int? unit, int? designation) =>
                Assert.True((await org.SavePostingsAsync(user, new SaveUserPostingsRequest
                {
                    Postings = { new UserPostingDto { OrgUnitId = unit, DesignationId = designation } }
                }, "admin")).Success);

            await Post(Clerk, _accounts, _clerkDesignation);
            await Post(SeniorApplicant, _establishment, _us);
            await Post(SoAccounts, _accounts, _so);
            await Post(SoEstablishment, _establishment, _so);
            await Post(UsAdmin, _admin, _us);
            await Post(Director, null, _pd);
        }

        private async Task StartAsync(string applicant)
        {
            await SetUpOrganisationAsync();
            _host.Subjects.Add(SubjectId, applicant);
            var service = await _host.PublishServiceAsync(Definition
                .Replace("__SO__", _so.ToString()).Replace("__US__", _us.ToString()).Replace("__PD__", _pd.ToString()));
            using var scope = _host.Scope();
            var started = await _host.Get<IWorkflowEngine>(scope).StartAsync(service, SubjectId, WorkflowTestHost.Actor(applicant));
            Assert.True(started.Success, started.Message);
        }

        private async Task<bool> CanActAsync(string userId)
        {
            using var scope = _host.Scope();
            var task = (await _host.Get<IWorkflowQueryService>(scope).GetActionableTaskAsync(SubjectId, userId)).Data;
            return task?.CanAct == true;
        }

        private async Task<WorkflowResult<ActionOutcomeDto>> ActAsync(string userId, string actionKey)
        {
            var task = await _host.SingleOpenTaskAsync(SubjectId);
            using var scope = _host.Scope();
            return await _host.Get<IWorkflowEngine>(scope).ExecuteActionAsync(
                new ExecuteActionRequest { TaskId = task.Id, ActionKey = actionKey }, WorkflowTestHost.Actor(userId));
        }

        [Fact]
        public async Task Clerk_leave_goes_to_their_section_officer_then_the_department_under_secretary()
        {
            await StartAsync(Clerk);
            Assert.Equal("section", (await _host.InstanceAsync(SubjectId)).CurrentNodeId);

            // Only the Section Officer of Accounts (the clerk's section), not the one of Establishment
            Assert.True(await CanActAsync(SoAccounts));
            Assert.False(await CanActAsync(SoEstablishment));
            Assert.False(await CanActAsync(UsAdmin));
            Assert.Equal(WorkflowErrorCode.Forbidden, (await ActAsync(SoEstablishment, "fwd")).ErrorCode);

            Assert.True((await ActAsync(SoAccounts, "fwd")).Success);

            // Then the Under Secretary of Administration, the department above Accounts
            Assert.True(await CanActAsync(UsAdmin));
            Assert.False(await CanActAsync(SoAccounts));
            Assert.True((await ActAsync(UsAdmin, "ok")).Success);
            Assert.True((await _host.InstanceAsync(SubjectId)).IsApproved);
        }

        [Fact]
        public async Task Senior_applicant_goes_straight_to_the_principal_director()
        {
            await StartAsync(SeniorApplicant);
            Assert.Equal("director", (await _host.InstanceAsync(SubjectId)).CurrentNodeId);
            Assert.True(await CanActAsync(Director));
            Assert.False(await CanActAsync(UsAdmin));
        }

        [Fact]
        public async Task Applicant_without_a_posting_falls_back_to_role_and_designation_and_says_so()
        {
            await StartAsync(Unposted);

            Assert.True(await CanActAsync(SoAccounts));
            Assert.True(await CanActAsync(SoEstablishment));
            Assert.False(await CanActAsync(UsAdmin)); // the designation still applies

            using var scope = _host.Scope();
            var notes = await _host.Get<WorkflowDbContext>(scope).utblWfAuditLogs.AsNoTracking()
                .Where(a => a.EventType == AuditEvents.NoEligibleAssignee).Select(a => a.ActionLabel).ToListAsync();
            Assert.Contains(notes, n => n!.Contains("no department / section"));
        }

        [Fact]
        public async Task Organisation_rules_are_enforced()
        {
            await SetUpOrganisationAsync();
            using var scope = _host.Scope();
            var org = _host.Get<IWorkflowOrganisation>(scope);

            Assert.Equal(WorkflowErrorCode.NotFound, (await org.SavePostingsAsync("nobody", new SaveUserPostingsRequest(), null)).ErrorCode);

            // The unit tree lists sections under their department, and filtering by a department includes its sections
            var units = await org.ListUnitsAsync();
            Assert.Equal(new[] { "Administration", "Administration › Accounts", "Administration › Establishment" }, units.Select(u => u.Path));
            var inAdmin = await org.ListUsersAsync(new PostedUserQuery { OrgUnitId = _admin });
            Assert.Equal(5, inAdmin.TotalCount);

            // Every user is listed; "not mapped" shows the one without a posting
            Assert.Equal(7, (await org.ListUsersAsync(new PostedUserQuery())).TotalCount);
            Assert.Equal(new[] { Unposted }, (await org.ListUsersAsync(new PostedUserQuery { Unmapped = true })).Items.Select(u => u.UserId));

            // Quick mapping: department for two users at once; their designation stays
            var mapped = await org.SetPrimaryPostingsAsync(new SetPrimaryPostingsRequest
            {
                UserIds = { Unposted, Clerk }, ChangeUnit = true, OrgUnitId = _establishment
            }, "admin");
            Assert.True(mapped.Success, mapped.Message);
            var clerk = Assert.Single(await org.GetPostingsAsync(Clerk));
            Assert.Equal((_establishment, _clerkDesignation, true), (clerk.OrgUnitId, clerk.DesignationId, clerk.IsPrimary));
            Assert.Equal(_establishment, Assert.Single(await org.GetPostingsAsync(Unposted)).OrgUnitId);

            // Clearing both parts removes the posting
            await org.SetPrimaryPostingsAsync(new SetPrimaryPostingsRequest { UserIds = { Unposted }, ChangeUnit = true }, "admin");
            Assert.Empty(await org.GetPostingsAsync(Unposted));
        }

        [Fact]
        public async Task Departments_and_designations_follow_the_master_lists()
        {
            // A unit kept before the masters: the sync adopts it by its code, so steps and postings keep its id
            int oldAccounts;
            using (var scope = _host.Scope())
            {
                var db = _host.Get<WorkflowDbContext>(scope);
                var unit = new Models.Entities.utblWfOrgUnit { Code = "accts", Name = "Old accounts" };
                db.utblWfOrgUnits.Add(unit);
                db.utblWfOrgUnits.Add(new Models.Entities.utblWfOrgUnit { Code = "LEGACY", Name = "Not in the masters" });
                await db.SaveChangesAsync();
                oldAccounts = unit.Id;
            }
            await SetUpOrganisationAsync();
            Assert.Equal(oldAccounts, _accounts);

            using (var scope = _host.Scope())
            {
                var org = _host.Get<IWorkflowOrganisation>(scope);
                var units = await org.ListUnitsAsync();
                Assert.Equal(new[] { "Administration", "Administration › Accounts", "Administration › Establishment", "Not in the masters" },
                    units.Select(u => u.Path));
                Assert.Equal(new[] { "Department", "Section", "Section" }, units.Take(3).Select(u => u.Kind));
                var levels = (await org.ListDesignationsAsync()).ToDictionary(d => d.Id, d => d.Level);
                Assert.Equal(((int?)5, (int?)8), (levels[_so], levels[_us])); // the "level" attribute, text or number

                // Renamed, removed in the masters
                _masters.Items["section"][0] = new MasterItemInfo { Id = "11", Code = "ACCTS", Name = "Accounts & Budget", ParentId = "1", SortOrder = 1 };
                _masters.Items["section"].RemoveAt(1);
                _masters.Items["designation"].RemoveAll(d => d.Code == "CLERK");
                var synced = await org.SyncFromMastersAsync();
                Assert.Equal((0, 1, 1, 1), (synced.Data!.UnitsAdded, synced.Data.UnitsUpdated, synced.Data.UnitsDeactivated, synced.Data.DesignationsDeactivated));
                Assert.Contains(synced.Data.Notes, n => n.Contains("1 department(s) / section(s) are not in the masters"));
            }

            using (var scope = _host.Scope())
            {
                var org = _host.Get<IWorkflowOrganisation>(scope);
                var units = (await org.ListUnitsAsync()).ToDictionary(u => u.Id);
                Assert.Equal(("Accounts & Budget", true), (units[_accounts].Name, units[_accounts].IsActive));
                Assert.False(units[_establishment].IsActive); // kept: postings and steps may still name it
                Assert.False((await org.ListDesignationsAsync()).Single(d => d.Id == _clerkDesignation).IsActive);
                Assert.DoesNotContain(await org.ListUnitsAsync(includeInactive: false), u => u.Id == _establishment);
            }
        }

        /// <summary>The host's master lists: Department › Section, and Designation with a "level" attribute.</summary>
        private sealed class FakeMasters : IWorkflowMasterCatalog
        {
            public Dictionary<string, List<MasterItemInfo>> Items { get; } = new()
            {
                ["department"] = new() { new() { Id = "1", Code = "ADMIN", Name = "Administration" } },
                ["section"] = new()
                {
                    new() { Id = "11", Code = "ACCTS", Name = "Accounts", ParentId = "1", SortOrder = 1 },
                    new() { Id = "12", Code = "ESTAB", Name = "Establishment", ParentId = "1", SortOrder = 2 }
                },
                ["designation"] = new()
                {
                    new() { Id = "101", Code = "CLERK", Name = "Clerk", AttributesJson = "{\"level\": 1}" },
                    new() { Id = "102", Code = "SO", Name = "Section Officer", AttributesJson = "{\"level\": \"5\"}" },
                    new() { Id = "103", Code = "US", Name = "Under Secretary", AttributesJson = "{\"level\": 8}" },
                    new() { Id = "104", Code = "PD", Name = "Principal Director", AttributesJson = "{\"level\": 10, \"x\": true}" }
                },
                ["district"] = new() { new() { Id = "10", Name = "Namchi" } }
            };

            public Task<IReadOnlyList<MasterListInfo>> GetListsAsync(CancellationToken cancellationToken = default) =>
                Task.FromResult<IReadOnlyList<MasterListInfo>>(new List<MasterListInfo>
                {
                    new() { Code = "district", Name = "District" },
                    new() { Code = "department", Name = "Department" },
                    new() { Code = "section", Name = "Section", ParentCode = "department" },
                    new() { Code = "designation", Name = "Designation" }
                });

            public Task<IReadOnlyList<MasterItemInfo>> GetItemsAsync(string listCode, CancellationToken cancellationToken = default) =>
                Task.FromResult<IReadOnlyList<MasterItemInfo>>(Items.TryGetValue(listCode, out var items) ? items.ToList() : new List<MasterItemInfo>());
        }
    }
}
