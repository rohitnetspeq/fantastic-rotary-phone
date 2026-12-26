using Microsoft.EntityFrameworkCore;
using ATOGRegistration.Workflow.Data;
using ATOGRegistration.Workflow.Interfaces;
using ATOGRegistration.Workflow.Models.Constants;
using ATOGRegistration.Workflow.Models.Dtos.Notifications;
using ATOGRegistration.Workflow.Models.Dtos.Reports;
using ATOGRegistration.Workflow.Models.Dtos.Runtime;
using ATOGRegistration.Workflow.Models.Entities;
using ATOGRegistration.Workflow.Models.Enums;
using ATOGRegistration.Workflow.Services.Background;
using ATOGRegistration.Workflow.Tests.Infrastructure;
using static ATOGRegistration.Workflow.Tests.Infrastructure.TestWorkflows;

namespace ATOGRegistration.Workflow.Tests
{
    public class WorkflowBackgroundTests : IDisposable
    {
        private WorkflowTestHost _host = new();

        public WorkflowBackgroundTests() => Setup(_host);

        public void Dispose() => _host.Dispose();

        private static void Setup(WorkflowTestHost host)
        {
            AddStandardUsers(host.Directory);
            host.Subjects.Add("app-1", Applicant, blockId: 1, districtId: 10);
            host.Subjects.Add("app-2", Applicant, blockId: 1, districtId: 10);
        }

        private async Task StartAsync(params string[] subjectIds)
        {
            var service = await _host.PublishServiceAsync(ThreeLevelLicence);
            foreach (var id in subjectIds)
            {
                using var scope = _host.Scope();
                var started = await _host.Get<IWorkflowEngine>(scope).StartAsync(service, id, WorkflowTestHost.Actor(Applicant));
                Assert.True(started.Success, started.Message);
            }
        }

        private async Task ActAsync(string subjectId, string userId, string actionKey, string? remarks = null)
        {
            var task = (await _host.OpenTasksAsync(subjectId)).First();
            using var scope = _host.Scope();
            var result = await _host.Get<IWorkflowEngine>(scope).ExecuteActionAsync(
                new ExecuteActionRequest { TaskId = task.Id, ActionKey = actionKey, Remarks = remarks }, WorkflowTestHost.Actor(userId));
            Assert.True(result.Success, result.Message);
        }

        private async Task<int> ProcessOutboxAsync()
        {
            using var scope = _host.Scope();
            return await _host.Get<WorkflowOutboxProcessor>(scope).ProcessAsync();
        }

        private async Task<int> ScanSlaAsync()
        {
            using var scope = _host.Scope();
            return await _host.Get<WorkflowSlaMonitor>(scope).ScanAsync();
        }

        private async Task<List<utblWfOutbox>> OutboxAsync()
        {
            using var scope = _host.Scope();
            return await _host.Get<WorkflowDbContext>(scope).utblWfOutbox.AsNoTracking().OrderBy(o => o.Id).ToListAsync();
        }

        private async Task UpdateAsync(Func<WorkflowDbContext, Task> change)
        {
            using var scope = _host.Scope();
            var db = _host.Get<WorkflowDbContext>(scope);
            await change(db);
            await db.SaveChangesAsync();
        }

        // ------------------------------------------------------------------ notifications

        [Fact]
        public async Task New_pool_task_notifies_eligible_officers_and_marks_events_done()
        {
            await StartAsync("app-1");

            await ProcessOutboxAsync();

            var sent = Assert.Single(_host.Notifier.Sent);
            Assert.Equal(OutboxEvents.TaskCreated, sent.EventType);
            Assert.Equal("Application APP-app-1 is waiting at Block Verification", sent.Title);
            Assert.Equal(new[] { Inspector1, Inspector2 }, sent.Recipients.Select(r => r.UserId).OrderBy(x => x));
            Assert.Equal("TEST_SERVICE", sent.ServiceName);
            Assert.All(await OutboxAsync(), o => Assert.Equal(WfOutboxStatus.Done, o.Status));
        }

        [Fact]
        public async Task Return_to_applicant_tells_the_applicant_with_remarks()
        {
            await StartAsync("app-1");
            await ActAsync("app-1", Inspector1, "toApp", "Photo unclear");
            _host.Notifier.Sent.Clear();

            await ProcessOutboxAsync();

            var toApplicant = _host.Notifier.Sent.Single(n => n.EventType == OutboxEvents.StatusChanged);
            Assert.True(toApplicant.ToApplicant);
            Assert.Equal(Applicant, Assert.Single(toApplicant.Recipients).UserId);
            Assert.Equal("Application APP-app-1 has been returned to you for correction. Remarks: Photo unclear", toApplicant.Message);

            // The first pool task was already completed by the time it was processed: nobody is told about it
            Assert.DoesNotContain(_host.Notifier.Sent, n => n.EventType == OutboxEvents.TaskCreated);
        }

        [Fact]
        public async Task Taking_a_button_queues_an_action_taken_event_for_host_handlers()
        {
            await StartAsync("app-1");
            var taskId = (await _host.SingleOpenTaskAsync("app-1")).Id;
            await ActAsync("app-1", Inspector1, "fwd", "Checked");

            var row = Assert.Single((await OutboxAsync()).Where(o => o.EventType == OutboxEvents.ActionTaken));
            var taken = System.Text.Json.JsonSerializer.Deserialize<ActionTakenPayload>(row.PayloadJson,
                new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web))!;
            Assert.Equal(("app-1", "TEST_SERVICE_WF", "lvl1", "fwd", "Verify & Forward"),
                (taken.SubjectId, taken.WorkflowCode, taken.NodeId, taken.ActionKey, taken.ActionLabel));
            Assert.Equal((taskId, Inspector1, "Checked"), (taken.TaskId, taken.ActorId, taken.Remarks));

            // Nobody is notified about it; with no handler for it the event is simply done
            await ProcessOutboxAsync();
            Assert.DoesNotContain(_host.Notifier.Sent, n => n.EventType == OutboxEvents.ActionTaken);
            Assert.Equal(WfOutboxStatus.Done, (await OutboxAsync()).Single(o => o.Id == row.Id).Status);
        }

        [Fact]
        public async Task Failed_delivery_is_retried_with_backoff_then_dead_lettered()
        {
            await StartAsync("app-1");
            _host.Notifier.FailWith = "SMTP down";

            await ProcessOutboxAsync();
            var row = (await OutboxAsync()).Single(o => o.EventType == OutboxEvents.TaskCreated);
            Assert.Equal((WfOutboxStatus.Pending, 1, "SMTP down"), (row.Status, row.Attempts, row.LastError));
            Assert.True(row.NextAttemptOn > DateTime.UtcNow);

            // Not due yet: nothing happens
            Assert.Equal(0, await ProcessOutboxAsync());

            for (var attempt = 2; attempt <= 8; attempt++)
            {
                await UpdateAsync(async db => (await db.utblWfOutbox.SingleAsync(o => o.Id == row.Id)).NextAttemptOn = DateTime.UtcNow.AddSeconds(-1));
                await ProcessOutboxAsync();
            }

            row = (await OutboxAsync()).Single(o => o.Id == row.Id);
            Assert.Equal((WfOutboxStatus.DeadLetter, 8), (row.Status, row.Attempts));
        }

        [Fact]
        public async Task Leased_and_stale_events_are_handled_safely()
        {
            await StartAsync("app-1");
            var rows = await OutboxAsync();

            // Another instance holds the lease on the first; the second is older than MaxEventAgeHours
            await UpdateAsync(async db =>
            {
                var leased = await db.utblWfOutbox.SingleAsync(o => o.Id == rows[0].Id);
                leased.Status = WfOutboxStatus.Processing;
                leased.LockedUntil = DateTime.UtcNow.AddMinutes(5);
                foreach (var old in await db.utblWfOutbox.Where(o => o.Id != rows[0].Id).ToListAsync())
                    old.CreatedOn = DateTime.UtcNow.AddDays(-4);
            });

            await ProcessOutboxAsync();

            var after = await OutboxAsync();
            Assert.Equal(WfOutboxStatus.Processing, after[0].Status);
            Assert.All(after.Skip(1), o => Assert.StartsWith("Skipped", o.LastError));
            Assert.Empty(_host.Notifier.Sent);

            // Lease expired (instance crashed): picked up again
            await UpdateAsync(async db => (await db.utblWfOutbox.SingleAsync(o => o.Id == rows[0].Id)).LockedUntil = DateTime.UtcNow.AddSeconds(-1));
            await ProcessOutboxAsync();
            Assert.Equal(WfOutboxStatus.Done, (await OutboxAsync())[0].Status);
        }

        [Fact]
        public async Task Without_a_notifier_events_are_completed_quietly()
        {
            _host.Dispose();
            _host = new WorkflowTestHost(withNotifier: false);
            Setup(_host);
            await StartAsync("app-1");

            await ProcessOutboxAsync();

            Assert.All(await OutboxAsync(), o => Assert.Equal(WfOutboxStatus.Done, o.Status));
        }

        // ------------------------------------------------------------------ SLA

        [Fact]
        public async Task Overdue_tasks_get_limited_spaced_reminders()
        {
            await StartAsync("app-1");
            await ProcessOutboxAsync();
            _host.Notifier.Sent.Clear();

            var taskId = (await _host.SingleOpenTaskAsync("app-1")).Id;
            await UpdateAsync(async db => (await db.utblWfTasks.SingleAsync(t => t.Id == taskId)).DueOn = DateTime.UtcNow.AddHours(-1));

            Assert.Equal(1, await ScanSlaAsync());
            Assert.Equal(0, await ScanSlaAsync()); // not again within the reminder interval

            await ProcessOutboxAsync();
            var reminder = Assert.Single(_host.Notifier.Sent);
            Assert.Equal("Overdue: application APP-app-1 at Block Verification", reminder.Title);
            Assert.Equal(2, reminder.Recipients.Count);

            for (var i = 0; i < 4; i++)
            {
                await UpdateAsync(async db => (await db.utblWfTasks.SingleAsync(t => t.Id == taskId)).LastReminderOn = DateTime.UtcNow.AddHours(-25));
                await ScanSlaAsync();
            }

            var task = await _host.SingleOpenTaskAsync("app-1");
            Assert.Equal(3, task.ReminderCount); // MaxReminders
            Assert.Equal(3, (await OutboxAsync()).Count(o => o.EventType == OutboxEvents.TaskOverdue));
        }

        [Fact]
        public async Task Assigned_overdue_task_reminds_only_its_officer()
        {
            await StartAsync("app-1");
            await ActAsync("app-1", Inspector1, "fwd"); // District Verification assigns the SWO directly
            var taskId = (await _host.SingleOpenTaskAsync("app-1")).Id;
            await UpdateAsync(async db => (await db.utblWfTasks.SingleAsync(t => t.Id == taskId)).DueOn = DateTime.UtcNow.AddHours(-1));
            await ProcessOutboxAsync();
            _host.Notifier.Sent.Clear();

            await ScanSlaAsync();
            await ProcessOutboxAsync();

            Assert.Equal(Swo, Assert.Single(Assert.Single(_host.Notifier.Sent).Recipients).UserId);
        }

        // ------------------------------------------------------------------ KPIs

        [Fact]
        public async Task Kpis_summarise_status_waiting_work_and_throughput()
        {
            await StartAsync("app-1", "app-2");
            await ActAsync("app-2", Inspector1, "rej", "Incomplete");

            var taskId = (await _host.SingleOpenTaskAsync("app-1")).Id;
            await UpdateAsync(async db => (await db.utblWfTasks.SingleAsync(t => t.Id == taskId)).DueOn = DateTime.UtcNow.AddHours(-1));

            WorkflowKpiDto kpis;
            using (var scope = _host.Scope())
                kpis = await _host.Get<IWorkflowReportService>(scope).GetKpisAsync(new WorkflowKpiQuery { ServiceCode = "TEST_SERVICE", BlockID = 1 });

            var s = kpis.Summary;
            Assert.Equal((2, 1, 1, 1, 1), (s.Total, s.InProgress, s.UnderReview, s.Rejected, s.Finished));
            Assert.Equal((1, 1, 1), (s.OpenTasks, s.OverdueTasks, s.UnassignedTasks));
            Assert.NotNull(s.AverageDaysToFinish);

            Assert.Contains(kpis.ByStatus, c => c.Label == "Rejected" && c.Count == 1);
            var step = Assert.Single(kpis.ByStep);
            Assert.Equal(("Block Verification", 1, 1), (step.Label, step.Count, step.Overdue));
            Assert.Empty(kpis.ByOfficer);

            Assert.Equal(30, kpis.Trend.Count);
            var today = kpis.Trend[^1];
            Assert.Equal((DateTime.UtcNow.ToString("yyyy-MM-dd"), 2, 1), (today.Label, today.Started, today.Finished));

            using (var scope = _host.Scope())
            {
                var otherBlock = await _host.Get<IWorkflowReportService>(scope).GetKpisAsync(new WorkflowKpiQuery { BlockID = 2 });
                Assert.Equal(0, otherBlock.Summary.Total);
            }
        }
    }
}
