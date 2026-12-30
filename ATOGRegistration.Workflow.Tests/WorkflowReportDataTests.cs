using ATOGRegistration.Workflow.Interfaces;
using ATOGRegistration.Workflow.Models.Dtos.Runtime;
using ATOGRegistration.Workflow.Tests.Infrastructure;
using static ATOGRegistration.Workflow.Tests.Infrastructure.TestWorkflows;

namespace ATOGRegistration.Workflow.Tests
{
    /// <summary>
    /// Report forms as data: what an officer saves in a step's report form (e.g. RC's property details and notice dates)
    /// is read by later steps as reports.&lt;formId&gt;.&lt;field&gt;.
    /// </summary>
    public class WorkflowReportDataTests : IDisposable
    {
        private const string SubjectId = "app-1";

        private readonly WorkflowTestHost _host = new();

        public WorkflowReportDataTests()
        {
            AddStandardUsers(_host.Directory);
            _host.Subjects.Add(SubjectId, Applicant);
        }

        public void Dispose() => _host.Dispose();

        /// <summary>RC records the notice (report form) → 20 days from the publication date → value check → SDM or DC.</summary>
        private const string Notice = """
        {
          "schemaVersion": 1,
          "nodes": [
            { "id": "trigger", "type": "applicationSubmitted", "name": "Application Submitted" },
            { "id": "rc", "type": "review", "name": "Issue Notice",
              "params": { "assign": { "by": "role", "roles": ["HQ Official"], "zoneLevel": "State" },
                          "stageFormId": "notice-record", "stageFormTitle": "Notice record",
                          "actions": [ { "key": "issued", "kind": "wired", "label": "Notice issued", "stageFormMode": "required" } ] } },
            { "id": "period", "type": "waitPeriod", "name": "Objection Period",
              "params": { "days": 20, "countFrom": "fields", "dateFields": ["reports.notice-record.publishedOn"] } },
            { "id": "value", "type": "condition", "name": "Sale deed value",
              "params": { "cases": [ { "key": "high", "label": "Above 20 lakh",
                                       "when": { "field": "reports.notice-record.saleDeedValue", "op": "gt", "value": 2000000 } } ] } },
            { "id": "sdm", "type": "end", "name": "To SDM", "params": { "outcome": "Completed" } },
            { "id": "dc", "type": "end", "name": "To DC", "params": { "outcome": "Completed" } }
          ],
          "connections": [
            { "from": "trigger", "output": "next", "to": "rc" },
            { "from": "rc", "output": "issued", "to": "period" },
            { "from": "period", "output": "elapsed", "to": "value" },
            { "from": "value", "output": "high", "to": "sdm" },
            { "from": "value", "output": "default", "to": "dc" }
          ]
        }
        """;

        private async Task SaveNoticeAsync(string answers)
        {
            var service = await _host.PublishServiceAsync(Notice);
            using var scope = _host.Scope();
            var engine = _host.Get<IWorkflowEngine>(scope);
            Assert.True((await engine.StartAsync(service, SubjectId, WorkflowTestHost.Actor(Applicant))).Success);
            var task = await _host.SingleOpenTaskAsync(SubjectId);
            var done = await engine.ExecuteActionAsync(
                new ExecuteActionRequest { TaskId = task.Id, ActionKey = "issued", StageFormData = answers }, WorkflowTestHost.Actor(Hq1));
            Assert.True(done.Success, done.Message);
        }

        [Fact]
        public async Task A_waiting_period_counts_from_a_date_in_a_report()
        {
            var published = DateTime.Today.AddDays(-2);
            await SaveNoticeAsync($$"""{ "publishedOn": "{{published:yyyy-MM-dd}}", "saleDeedValue": 2500000 }""");

            var task = await _host.SingleOpenTaskAsync(SubjectId);
            var expected = DateTime.SpecifyKind(published, DateTimeKind.Local).ToUniversalTime().AddDays(20);
            Assert.Equal(expected, task.ElapsesOn);
        }

        [Theory]
        [InlineData(2500000, "To SDM")]
        [InlineData(1500000, "To DC")]
        public async Task A_condition_routes_on_a_report_answer(int value, string end)
        {
            // Published long ago: the period is over on arrival and the condition runs at once
            await SaveNoticeAsync($$"""{ "publishedOn": "2020-01-01", "saleDeedValue": {{value}} }""");
            Assert.Equal(end, (await _host.InstanceAsync(SubjectId)).CurrentNodeName);
        }
    }
}
