namespace ATOGRegistration.Workflow
{
    /// <summary>Background processing settings (configuration section "Workflow:Worker").</summary>
    public class WorkflowWorkerOptions
    {
        public const string SectionName = "Workflow:Worker";

        /// <summary>Turns the background worker off without removing the registration.</summary>
        public bool Enabled { get; set; } = true;

        public int OutboxIntervalSeconds { get; set; } = 15;
        public int OutboxBatchSize { get; set; } = 50;

        /// <summary>Attempts before an event is moved to dead letter.</summary>
        public int MaxAttempts { get; set; } = 8;

        /// <summary>Events older than this are not delivered (e.g. a backlog when notifications are first switched on).</summary>
        public int MaxEventAgeHours { get; set; } = 72;

        public int SlaIntervalSeconds { get; set; } = 300;

        /// <summary>Hours between overdue reminders for the same task.</summary>
        public int ReminderIntervalHours { get; set; } = 24;

        /// <summary>Overdue reminders per task, including the first one.</summary>
        public int MaxReminders { get; set; } = 3;

        /// <summary>Most officers told about one unassigned (pool) task.</summary>
        public int MaxPoolRecipients { get; set; } = 25;

        /// <summary>
        /// Hours between syncs of the jurisdiction values (the host's districts / blocks / GPUs, the processing locations);
        /// the first runs shortly after start. 0: only from the Jurisdictions screen.
        /// </summary>
        public int JurisdictionSyncHours { get; set; } = 6;
    }
}
