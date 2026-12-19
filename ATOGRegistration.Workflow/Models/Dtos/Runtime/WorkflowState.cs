namespace ATOGRegistration.Workflow.Models.Dtos.Runtime
{
    /// <summary>Per-instance routing memory, stored as utblWfInstance.StateJson.</summary>
    public class WorkflowState
    {
        /// <summary>
        /// Officer steps the application came through, most recent last. Moving forward pushes the current step;
        /// moving to a step already on the stack (Return to Sender, a wired return, or a chosen earlier step)
        /// truncates the stack at that step and hands the task back to the officer who handled it then.
        /// </summary>
        public List<ReturnStackEntry> ReturnStack { get; set; } = new();

        /// <summary>Steps visited so far, in first-visit order (for "Send to step…" with Allowed = visited).</summary>
        public List<string> Visited { get; set; } = new();

        /// <summary>Set while the application is with the applicant for correction.</summary>
        public ApplicantReturnInfo? ApplicantReturn { get; set; }

        public Dictionary<string, string> Vars { get; set; } = new();

        /// <summary>Events the web application reported (payment, report…), by lower-case key; conditions read them as events.&lt;key&gt;.</summary>
        public Dictionary<string, ReceivedEvent> Events { get; set; } = new();

        /// <summary>
        /// The latest answers of each report form (a step's form) saved on this application, by form id; conditions
        /// and Waiting Periods read them as reports.&lt;formId&gt;.&lt;field&gt;.
        /// </summary>
        public Dictionary<string, System.Text.Json.JsonElement> Reports { get; set; } = new();

        /// <summary>
        /// Buttons taken at the step the application is at now (since it last arrived there), by action key; cleared
        /// when it arrives at that step again. Conditions read them as actions.&lt;key&gt; = true, e.g. "Forward to RO"
        /// enabled once "Upload signed verification" was taken.
        /// </summary>
        public Dictionary<string, TakenAction> TakenActions { get; set; } = new();

        /// <summary>Custom status (utblWfStatuses) set by the current step, an applicant return/hold or the last after-end action.</summary>
        public int? HostStatusCode { get; set; }

        /// <summary>Keys of the "issue" after-end actions already taken (each is offered once).</summary>
        public List<string> IssuedEndActions { get; set; } = new();
    }

    public class TakenAction
    {
        public string NodeId { get; set; } = string.Empty;
        public DateTime TakenOn { get; set; }
    }

    public class ReceivedEvent
    {
        public DateTime ReceivedOn { get; set; }
        public string? Reference { get; set; }
    }

    public class ReturnStackEntry
    {
        public string NodeId { get; set; } = string.Empty;
        public string? UserId { get; set; }
    }

    public class ApplicantReturnInfo
    {
        /// <summary>The step that returned the application.</summary>
        public string NodeId { get; set; } = string.Empty;

        /// <summary>The officer who returned it; gets the task back on resubmission when still eligible.</summary>
        public string? UserId { get; set; }

        /// <summary>Optional override of where resubmission goes.</summary>
        public string? ResubmitTo { get; set; }

        /// <summary>The resubmission starts the workflow again (ResubmitModes.Start) instead of going back.</summary>
        public bool Restart { get; set; }

        /// <summary>The applicant may change nothing but the fee (ApplicantChangeScopes.Payment); the form is read-only.</summary>
        public bool PaymentOnly { get; set; }
    }
}
