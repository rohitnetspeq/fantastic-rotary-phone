using Microsoft.EntityFrameworkCore;
using ATOGRegistration.Workflow.Data;
using ATOGRegistration.Workflow.Interfaces;
using ATOGRegistration.Workflow.Models.Constants;
using ATOGRegistration.Workflow.Models.Dtos;
using ATOGRegistration.Workflow.Models.Dtos.Directory;
using ATOGRegistration.Workflow.Models.Dtos.Runtime;
using ATOGRegistration.Workflow.Models.Enums;
using ATOGRegistration.Workflow.Tests.Infrastructure;
using System.Text.Json;
using static ATOGRegistration.Workflow.Tests.Infrastructure.TestWorkflows;

namespace ATOGRegistration.Workflow.Tests
{
    /// <summary>
    /// Samples 10–12 (docs/existing-app-workflows): land registration, marriage certificate and teaching staff leave run
    /// along each of their routes.
    /// </summary>
    public class WorkflowExistingSystemSampleTests : IDisposable
    {
        private const string SubjectId = "app-1";
        private const string Ro = "ro", Ri = "ri", Rc = "rc", Sdm = "sdm", Dc = "dc", Rs = "rs";
        private const string Operator = "operator", MarriageOfficer = "mo";
        private const string Hod = "hod", Principal = "principal", Deo = "deo", Admin = "admin";

        private readonly WorkflowTestHost _host = new();

        public WorkflowExistingSystemSampleTests()
        {
            AddStandardUsers(_host.Directory, "ATOGRegistration ");
            foreach (var (user, role) in new[] { (Ro, "RO"), (Ri, "RI"), (Rc, "RC"), (Sdm, "SDM"), (Dc, "DC"), (Rs, "RS"),
                         (Operator, "Operator"), (MarriageOfficer, "Marriage Officer") })
                _host.Directory.AddUser(user, "ATOGRegistration " + role, WfZoneLevel.District, 10);
            // The samples' roles are the names created on Sikkim GO ("ATOGRegistration RO", …); ATOGRegistration SuperAdmin is not prefixed
            _host.Directory.AddUser(Hod, "ATOGRegistration HOD").AddUser(Principal, "ATOGRegistration Principal").AddUser(Deo, "ATOGRegistration DEO").AddUser(Admin, "ATOGRegistration SuperAdmin");
        }

        public void Dispose() => _host.Dispose();

        private static string DefinitionOf(string file)
        {
            using var sample = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Samples", file)));
            return sample.RootElement.GetProperty("definition").GetRawText();
        }

        private async Task StartAsync(string file, string dataJson)
        {
            _host.Subjects.Add(SubjectId, Applicant, dataJson: dataJson);
            var service = await _host.PublishServiceAsync(DefinitionOf(file));
            using var scope = _host.Scope();
            var started = await _host.Get<IWorkflowEngine>(scope).StartAsync(service, SubjectId, WorkflowTestHost.Actor(Applicant));
            Assert.True(started.Success, started.Message);
        }

        private async Task ActAsync(string userId, string actionKey, string? remarks = null, string? stageForm = null, string? target = null)
        {
            var task = await _host.SingleOpenTaskAsync(SubjectId);
            using var scope = _host.Scope();
            var done = await _host.Get<IWorkflowEngine>(scope).ExecuteActionAsync(
                new ExecuteActionRequest { TaskId = task.Id, ActionKey = actionKey, Remarks = remarks, StageFormData = stageForm, TargetNodeId = target },
                WorkflowTestHost.Actor(userId));
            Assert.True(done.Success, $"{userId} {actionKey} at {task.NodeId}: {done.Message}");
        }

        private async Task SignalAsync(string eventKey)
        {
            using var scope = _host.Scope();
            var done = await _host.Get<IWorkflowEngine>(scope).SignalEventAsync(new EventSignalRequest { SubjectId = SubjectId, EventKey = eventKey }, WorkflowActor.System);
            Assert.True(done.Success, done.Message);
        }

        private async Task<string> AtAsync() => (await _host.InstanceAsync(SubjectId)).CurrentNodeId;

        private async Task<List<string>> NotificationsAsync()
        {
            using var scope = _host.Scope();
            return await _host.Get<WorkflowDbContext>(scope).utblWfOutbox.AsNoTracking()
                .Where(o => o.EventType == OutboxEvents.Notify).OrderBy(o => o.Id).Select(o => o.PayloadJson).ToListAsync();
        }

        // ------------------------------------------------------------------ 10. land registration

        private const string Land = "10_sample_10_land_registration.json";

        /// <summary>
        /// Submission to the objection period: documents, RC/RI/RO, sale deed, notice. The S.V. and affidavit fees are
        /// fee stages paid with the applicant's submissions (payment module), not workflow steps.
        /// </summary>
        private async Task LandToObjectionPeriodAsync(long saleDeedValue)
        {
            await StartAsync(Land, $$"""{ "saleDeedValue": {{saleDeedValue}} }""");
            Assert.Equal("roSv", await AtAsync());
            await ActAsync(Ro, "issue");
            await ActAsync(Applicant, "resubmitted"); // spot verification documents
            await ActAsync(Rc, "verified", stageForm: """{ "vernacularName": "Lower Tadong", "plotNumber": "123", "area": 2400 }""");
            await ActAsync(Ri, "verified");
            await ActAsync(Ro, "approve");
            await ActAsync(Applicant, "resubmitted"); // sale deed, witnesses, identifiers
            Assert.Equal("rcDeed", await AtAsync());
            await ActAsync(Rc, "verified");
            await ActAsync(Sdm, "approve");

            var issued = DateTime.Today.AddDays(-3);
            var published = DateTime.Today.AddDays(-1);
            await ActAsync(Rc, "issued", stageForm: $$"""{ "issuedOn": "{{issued:yyyy-MM-dd}}", "publishedOn": "{{published:yyyy-MM-dd}}" }""");

            // Counted from the later of the two notice dates
            var timer = await _host.SingleOpenTaskAsync(SubjectId);
            Assert.Equal("objectionPeriod", timer.NodeId);
            Assert.Equal(DateTime.SpecifyKind(published, DateTimeKind.Local).ToUniversalTime().AddDays(20), timer.ElapsesOn);
        }

        /// <summary>From the NOCs to the end: registration fees, database, photographs, signatures, digital signing.</summary>
        private async Task LandFromNocsAsync(string approver, string approverUser)
        {
            await ActAsync(Applicant, "resubmitted"); // NOCs
            await ActAsync(Rc, "ok");
            Assert.Equal(approver, await AtAsync());
            await ActAsync(approverUser, "approve");
            // The fees are a fee stage on the applicant's step (the host collects them before the step is submitted)
            Assert.Equal((WfStatus.ReturnedToApplicant, "regFeesPay"), ((await _host.InstanceAsync(SubjectId)).Status, await AtAsync()));
            await ActAsync(Applicant, "resubmitted");
            await ActAsync(Ro, "updated");
            await ActAsync(Rc, "done");
            await ActAsync(Sdm, "signed");
            await ActAsync(Rs, "executed");
            using (var scope = _host.Scope())
            {
                var generated = await _host.Get<IWorkflowEngine>(scope).CompleteGenerationAsync(
                    new SubjectSignalRequest { SubjectId = SubjectId, Reference = "PARCHA-1" }, WorkflowTestHost.Actor(Ro));
                Assert.True(generated.Success, generated.Message);
            }
            var instance = await _host.InstanceAsync(SubjectId);
            Assert.Equal((WfStatus.Completed, "registered", true), (instance.Status, instance.CurrentNodeId, instance.IsApproved));
        }

        [Fact]
        public async Task Land_with_an_objection_goes_to_SDM_above_20_lakh()
        {
            await LandToObjectionPeriodAsync(2500000);

            // RC records an objection; the applicant clarifies twice before RC is satisfied
            await ActAsync(Rc, "objection", "Objection by the eastern boundary holder");
            await ActAsync(Rc, "forward", stageForm: """{ "objectorName": "P. Sharma", "receivedOn": "2026-11-02", "objection": "Boundary dispute" }""");
            Assert.Contains("objection was received", (await NotificationsAsync()).Last());
            await ActAsync(Applicant, "resubmitted");
            await ActAsync(Rc, "more", "Attach the survey map");
            await ActAsync(Applicant, ActionKinds.Resubmit);
            Assert.Equal("rcClarify", await AtAsync());
            await ActAsync(Rc, "resolved", "Survey map settles the boundary");

            Assert.Equal("nocs", await AtAsync());
            await LandFromNocsAsync("sdmApprove", Sdm);
        }

        [Fact]
        public async Task Land_without_objection_goes_to_DC_at_or_below_20_lakh()
        {
            await LandToObjectionPeriodAsync(1500000);

            using (var scope = _host.Scope())
            {
                await _host.Get<WorkflowDbContext>(scope).utblWfTasks.Where(t => t.IsTimer)
                    .ExecuteUpdateAsync(s => s.SetProperty(t => t.ElapsesOn, DateTime.UtcNow.AddMinutes(-1)));
                Assert.Equal(1, await _host.Get<IWorkflowEngine>(scope).ElapseWaitingPeriodsAsync());
            }

            Assert.Equal("nocs", await AtAsync());
            await LandFromNocsAsync("dcApprove", Dc);
        }

        // ------------------------------------------------------------------ 11. marriage certificate

        private const string Marriage = "11_sample_11_marriage_certificate.json";
        private const string PvrLetter = """{ "acts": ["hindu"], "pvrSummary": "Issued" }""";

        [Fact]
        public async Task Intended_marriage_waits_a_month_handles_an_objection_and_is_approved()
        {
            await StartAsync(Marriage, """{ "marriageStatus": "intended" }""");
            await SignalAsync("marriage-fee");
            await ActAsync(Operator, "ok", stageForm: PvrLetter);
            await ActAsync(Applicant, "resubmitted"); // PVR report and witnesses

            var notice = await _host.SingleOpenTaskAsync(SubjectId);
            Assert.Equal("notice", notice.NodeId);
            Assert.InRange(notice.ElapsesOn!.Value, DateTime.UtcNow.AddDays(30).AddMinutes(-5), DateTime.UtcNow.AddDays(30));

            await ActAsync(Operator, "objection", "Objection filed offline");
            await ActAsync(Operator, "forward", stageForm: """{ "objectorName": "Relative", "objection": "Bride is under age" }""");
            await ActAsync(Applicant, "resubmitted"); // response with the birth certificate
            await ActAsync(Operator, "satisfied");
            await ActAsync(Applicant, "resubmitted"); // witnesses confirmed
            Assert.Equal("opVerify", await AtAsync());

            // Marriage Officer returns it to the Operator once (applicant told), then lets it proceed
            await ActAsync(Operator, "ok");
            await ActAsync(MarriageOfficer, "back", "Verify the second witness");
            Assert.Equal("opVerify", await AtAsync());
            Assert.Contains("returned application", (await NotificationsAsync()).Last());
            await ActAsync(Operator, "ok");
            await ActAsync(MarriageOfficer, "proceed");

            await ActAsync(Operator, "scheduled", stageForm: """{ "verificationOn": "2026-12-01T11:00", "marriageOfficer": "MO Gangtok" }""");
            Assert.Contains("visit the Marriage Officer", (await NotificationsAsync()).Last());
            await ActAsync(Operator, "forward", stageForm: """{ "signedCertificate": [{ "name": "cert.pdf" }] }""");
            await ActAsync(MarriageOfficer, "approve");

            var instance = await _host.InstanceAsync(SubjectId);
            Assert.Equal((WfStatus.Approved, "issued"), (instance.Status, instance.CurrentNodeId));
            Assert.Contains("ready to download", (await NotificationsAsync()).Last());
        }

        [Fact]
        public async Task Already_married_skips_the_notice_period()
        {
            await StartAsync(Marriage, """{ "marriageStatus": "married" }""");
            await SignalAsync("marriage-fee");
            await ActAsync(Operator, "ok", stageForm: PvrLetter);
            await ActAsync(Applicant, "resubmitted");
            Assert.Equal("opVerify", await AtAsync());
        }

        // ------------------------------------------------------------------ 12. teaching staff leave

        private const string Leave = "12_sample_12_teaching_staff_leave.json";

        [Fact]
        public async Task Leave_employee_route_goes_straight_to_the_principal()
        {
            await StartAsync(Leave, """{ "employeeCode": "EMP-0001", "leaveType": "CL", "employeeType": "Regular" }""");
            Assert.Equal("principal", await AtAsync());
            await ActAsync(Principal, "approve");
            Assert.Equal(WfStatus.Approved, (await _host.InstanceAsync(SubjectId)).Status);
        }

        [Fact]
        public async Task Leave_department_route_goes_to_the_HOD_of_the_applicants_department_then_the_principal()
        {
            using (var scope = _host.Scope())
            {
                var org = _host.Get<IWorkflowOrganisation>(scope);
                // The departments as the sync copies them from the master list
                var db = _host.Get<WorkflowDbContext>(scope);
                var englishUnit = new Models.Entities.utblWfOrgUnit { Code = "ENG", Name = "English", MasterCode = "department", MasterItemId = "1" };
                var lepchaUnit = new Models.Entities.utblWfOrgUnit { Code = "LEP", Name = "Lepcha", MasterCode = "department", MasterItemId = "2" };
                db.utblWfOrgUnits.AddRange(englishUnit, lepchaUnit);
                await db.SaveChangesAsync();
                var (english, lepcha) = (englishUnit.Id, lepchaUnit.Id);
                async Task Post(string user, int unit) => Assert.True((await org.SavePostingsAsync(user,
                    new SaveUserPostingsRequest { Postings = { new UserPostingDto { OrgUnitId = unit } } }, "admin")).Success);
                await Post(Applicant, english);
                await Post(Hod, english);
                _host.Directory.AddUser("hod-lepcha", "ATOGRegistration HOD");
                await Post("hod-lepcha", lepcha);
            }

            await StartAsync(Leave, """{ "employeeCode": "EMP-0099", "leaveType": "ML", "employeeType": "Contractual" }""");
            Assert.Equal("hod", await AtAsync());

            // Only the HOD of the applicant's own department may act
            var task = await _host.SingleOpenTaskAsync(SubjectId);
            using (var scope = _host.Scope())
            {
                var other = await _host.Get<IWorkflowEngine>(scope).ExecuteActionAsync(
                    new ExecuteActionRequest { TaskId = task.Id, ActionKey = "approve" }, WorkflowTestHost.Actor("hod-lepcha"));
                Assert.Equal(WorkflowErrorCode.Forbidden, other.ErrorCode);
            }
            await ActAsync(Hod, "approve");
            await ActAsync(Principal, "approve");
            Assert.Equal((WfStatus.Approved, "approved"), ((await _host.InstanceAsync(SubjectId)).Status, await AtAsync()));
        }

        [Fact]
        public async Task Leave_with_no_route_is_flagged_and_routed_by_an_administrator()
        {
            await StartAsync(Leave, """{ "employeeCode": "EMP-0099", "leaveType": "EL", "employeeType": "Regular" }""");
            Assert.Equal("unrouted", await AtAsync());
            Assert.Contains("matched no approval route", (await NotificationsAsync()).Single());

            await ActAsync(Admin, "route", target: "principal");
            await ActAsync(Principal, "approve");
            Assert.Equal(WfStatus.Approved, (await _host.InstanceAsync(SubjectId)).Status);
        }
    }
}
