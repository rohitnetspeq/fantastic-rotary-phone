namespace ATOGRegistration.Workflow.Models.Constants
{
    /// <summary>Built-in step types. Hosts may register additional handlers with their own type names.</summary>
    public static class NodeTypes
    {
        public const string ApplicationSubmitted = "applicationSubmitted";
        public const string Review = "review";
        public const string ApplicantAction = "applicantAction";
        /// <summary>Waits for something outside the workflow (payment, inspection report, NOC…) reported by the web application.</summary>
        public const string WaitForEvent = "waitForEvent";
        /// <summary>Waits a number of days (e.g. a 20-day objection period); chosen officers may end it early.</summary>
        public const string WaitPeriod = "waitPeriod";
        public const string GenerateDocument = "generateDocument";
        public const string Condition = "condition";
        public const string Notify = "notify";
        /// <summary>Sets fields of the application record, then continues.</summary>
        public const string UpdateFields = "updateFields";
        public const string End = "end";
    }

    /// <summary>How an action on a step decides where the application goes next.</summary>
    public static class ActionKinds
    {
        /// <summary>Follows the connection drawn from this action's output handle.</summary>
        public const string Wired = "wired";
        /// <summary>Back to the step (and officer) that sent the application here. Its arrow is optional (see HasSideOutput).</summary>
        public const string Sender = "sender";
        /// <summary>Back to the applicant for correction; on resubmit it returns to this step. Its arrow is optional (see HasSideOutput).</summary>
        public const string Applicant = "applicant";
        /// <summary>The officer picks the target step at runtime from an allowed list.</summary>
        public const string ChooseStep = "chooseStep";
        /// <summary>Ad-hoc mark-to another officer for remarks; comes back to the same officer.</summary>
        public const string Consult = "consult";
        /// <summary>Hands the task to another eligible officer at the same step.</summary>
        public const string Transfer = "transfer";

        /// <summary>
        /// The officer changes the application's district / block / GPU or processing location (office and location
        /// code). The form answers are updated, the open task goes to the officers of the new jurisdiction, the status
        /// stays. Its arrow is optional (see HasSideOutput).
        /// </summary>
        public const string Jurisdiction = "jurisdiction";

        // Implicit actions on system-created tasks
        public const string Resubmit = "resubmit";
        public const string Reply = "reply";

        /// <summary>Officer takes an application from the pool (steps with "officers must pull"); status becomes In progress.</summary>
        public const string Pull = "pull";

        /// <summary>The officer who pulled an application puts it back in the pool (steps with "may release").</summary>
        public const string Release = "release";

        /// <summary>Officer takes back an application that is with the applicant (undo a return or hold).</summary>
        public const string Recall = "recall";

        /// <summary>
        /// A supervisor (ReviewParams.Reassign) hands an application waiting at an officer step, pulled or not, to an
        /// officer eligible for that step.
        /// </summary>
        public const string Reassign = "reassign";

        /// <summary>
        /// A supervisor (ReviewParams.TakeBack) takes an application from the officer of a lower step to their own step,
        /// to return it or give it to another officer from there.
        /// </summary>
        public const string TakeBack = "takeBack";

        /// <summary>Override on a finished application, offered by its End step (AfterEndActions).</summary>
        public const string EndAction = "endAction";

        /// <summary>Opens a host page that takes over (e.g. convert to another form). The workflow does not move the application.</summary>
        public const string OpenPage = "openPage";

        /// <summary>
        /// Puts the application on hold (remarks required): like <see cref="Applicant"/>, it goes back to the applicant,
        /// who makes the requested changes and resubmits, but the status is On hold. Its arrow is optional (see HasSideOutput).
        /// </summary>
        public const string Hold = "hold";

        /// <summary>
        /// Records something without moving the application: remarks, the step's or its own report form, a document,
        /// field updates, its custom handling, and the workflow.actionTaken event (e.g. a fee waiver handled by the
        /// host). The task stays where it is. On review steps and as an officer action of a Wait for Event step. Its
        /// arrow is optional (see HasSideOutput).
        /// </summary>
        public const string Stay = "stay";

        public static bool IsKnown(string kind) =>
            kind is Wired or Sender or Applicant or ChooseStep or Consult or Transfer or Jurisdiction or Resubmit or Reply or Pull or Release or OpenPage or Hold or Stay;

        /// <summary>
        /// Actions whose destination the engine decides (not an arrow). Their output handle is optional: an arrow
        /// from it leads to Notify / Update Fields steps that run when the action is taken ("also do").
        /// </summary>
        public static bool HasSideOutput(string? kind) =>
            kind is Sender or Applicant or Hold or ChooseStep or Consult or Transfer or Jurisdiction or Stay;
    }

    /// <summary>Who a Notify step tells (NotifyParams.To).</summary>
    public static class NotifyRecipients
    {
        public const string Applicant = "applicant";

        /// <summary>The person who took the action that led here (e.g. the officer who forwarded it).</summary>
        public const string Actor = "actor";

        /// <summary>
        /// The officer the application goes to next: the officer of the step after this one (the one picked, or who it
        /// was assigned to), else everyone eligible there while it waits in the pool. On an "also do" arrow, whoever
        /// has it now (e.g. after a transfer).
        /// </summary>
        public const string NextOfficer = "nextOfficer";

        /// <summary>The officer of an earlier step (<see cref="ATOGRegistration.Workflow.Models.Dtos.Graph.NotifyParams.StepNodeId"/>), e.g. the inspector who verified it.</summary>
        public const string StepOfficer = "stepOfficer";

        /// <summary>Users with roles / a permission, optionally only those covering the application's jurisdiction.</summary>
        public const string Role = "role";

        /// <summary>One named user.</summary>
        public const string User = "user";

        /// <summary>
        /// Workflow notifications on events only: the officer who had the application before (reassigned or taken back
        /// from them; for a transfer or send-back, the officer who acted).
        /// </summary>
        public const string PreviousOfficer = "previousOfficer";

        public static readonly string[] All = { Applicant, Actor, NextOfficer, StepOfficer, Role, User, PreviousOfficer };
    }

    /// <summary>
    /// Happenings a workflow's own notifications (WorkflowGraph.Notifications) can be sent on: actions with no arrow to a
    /// Notify step (reassign, take back, recall, pull, release, resubmit, reply, withdraw), and the routed buttons by
    /// kind, at any step (return, hold, send back, transfer, mark-to, change of jurisdiction).
    /// </summary>
    public static class WorkflowEvents
    {
        public const string Returned = "returned";
        public const string Held = "held";
        public const string SentBack = "sentBack";
        public const string Transferred = "transferred";
        public const string Consulted = "consulted";
        public const string Replied = "replied";
        public const string JurisdictionChanged = "jurisdictionChanged";
        public const string Pulled = "pulled";
        public const string Released = "released";
        public const string Reassigned = "reassigned";
        public const string TakenBack = "takenBack";
        public const string Recalled = "recalled";
        public const string Resubmitted = "resubmitted";
        public const string Withdrawn = "withdrawn";

        public static readonly string[] All =
        {
            Returned, Held, SentBack, Transferred, Consulted, Replied, JurisdictionChanged, Pulled, Released, Reassigned,
            TakenBack, Recalled, Resubmitted, Withdrawn
        };

        /// <summary>The event a button of this kind raises when taken (null: none, e.g. wired buttons have arrows).</summary>
        public static string? OfActionKind(string? kind) => kind switch
        {
            ActionKinds.Applicant => Returned,
            ActionKinds.Hold => Held,
            ActionKinds.Sender => SentBack,
            ActionKinds.Transfer => Transferred,
            ActionKinds.Consult => Consulted,
            ActionKinds.Reply => Replied,
            ActionKinds.Pull => Pulled,
            ActionKinds.Release => Released,
            ActionKinds.Resubmit => Resubmitted,
            _ => null
        };
    }

    /// <summary>
    /// Where a Notify step finds the applicant's email and mobile when it names form questions for them
    /// (NotifyParams.ApplicantEmailField / ApplicantMobileField), e.g. forms filled by a VLE or an officer for a citizen.
    /// </summary>
    public static class NotifyApplicantContact
    {
        /// <summary>The form's answers; the account's email / mobile only where the form has none. The default.</summary>
        public const string FormFirst = "formFirst";

        /// <summary>Only the form's answers: never the account that filed it (e.g. the VLE's own number).</summary>
        public const string FormOnly = "formOnly";

        /// <summary>Both the form's answers and the account's.</summary>
        public const string Both = "both";

        public static readonly string[] All = { FormFirst, FormOnly, Both };
    }

    /// <summary>How a Notify step's message goes out (the host delivers it; each channel still needs switching on there).</summary>
    public static class NotifyChannels
    {
        public const string Email = "email";
        public const string Sms = "sms";

        /// <summary>The Sikkim GO app and portal.</summary>
        public const string App = "app";

        public static readonly string[] All = { Email, Sms, App };

        /// <summary>No channels chosen means every channel.</summary>
        public static bool Includes(IReadOnlyCollection<string>? channels, string channel) =>
            channels == null || channels.Count == 0 || channels.Contains(channel, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>What an applicant sent back by a return or hold may change (ActionDefinition.ApplicantMayChange).</summary>
    public static class ApplicantChangeScopes
    {
        /// <summary>The form: all of it, or the fields the officer ticked (PickFields). The default.</summary>
        public const string Form = "form";

        /// <summary>Nothing but the fee (e.g. upload another bank receipt); the form stays read-only.</summary>
        public const string Payment = "payment";

        public static bool IsKnown(string? scope) => scope is null or Form or Payment;
    }

    /// <summary>What a button at a step that verifies offline payments does to waiting bank receipts.</summary>
    public static class ReceiptOutcomes
    {
        public const string Accept = "accept";
        public const string Reject = "reject";
        public const string Leave = "leave";

        public static bool IsKnown(string? outcome) => outcome is null or Accept or Reject or Leave;
    }

    /// <summary>The characters a one-time code is made of (ActionOtpParams.Characters).</summary>
    public static class OtpCharacterSets
    {
        public const string Digits = "digits";
        public const string Letters = "letters";
        public const string Alphanumeric = "alphanumeric";

        public static bool IsKnown(string? set) => set is null or "" or Digits or Letters or Alphanumeric;

        /// <summary>The alphabet: letters and digits that cannot be mistaken for each other (no O/0, I/1/L).</summary>
        public static string Alphabet(string set) => set switch
        {
            Letters => "ABCDEFGHJKMNPQRSTUVWXYZ",
            Alphanumeric => "ABCDEFGHJKMNPQRSTUVWXYZ23456789",
            _ => "0123456789"
        };
    }

    /// <summary>How a dialog field (remarks, document) is offered on an action.</summary>
    public static class FieldModes
    {
        public const string Hidden = "hidden";
        public const string Optional = "optional";
        public const string Required = "required";

        public static bool IsKnown(string? mode) => mode is null or Hidden or Optional or Required;
    }

    public static class EndActionBehaviours
    {
        /// <summary>Sets the outcome (reject/cancel) with remarks.</summary>
        public const string Status = "status";
        /// <summary>Opens a host page that takes over.</summary>
        public const string OpenPage = "openPage";
        /// <summary>Undo: the application goes back to a step (default: the one that finished it), remarks required.</summary>
        public const string Reopen = "reopen";
        /// <summary>
        /// Changes some answers after the end: the host's form page opens with only EditableFields open (default page
        /// <see cref="EditPageUrl"/>); the changes and the action are recorded in the history.
        /// </summary>
        public const string Edit = "edit";
        /// <summary>
        /// Issues the licence / documents: nothing changes in the workflow; the action is recorded and reported
        /// (workflow.actionTaken with its key), which records a licence or issues a document set to "when a workflow
        /// button is taken" with that key. Offered until it is taken once.
        /// </summary>
        public const string Issue = "issue";

        /// <summary>The host's own form edit page, for edit actions without a PageUrl.</summary>
        public const string EditPageUrl = "/Forms/Edit?id={formId}&applicationId={subjectId}";
    }

    /// <summary>AppointmentParams.Mode</summary>
    public static class AppointmentModes
    {
        public const string Date = "date";
        public const string DateTime = "dateTime";
    }

    /// <summary>AppointmentParams.Officer: whose time a booking takes.</summary>
    public static class AppointmentOfficers
    {
        public const string Actor = "actor";
        public const string NextOfficer = "nextOfficer";
    }

    /// <summary>Where the value of a field update comes from (FieldUpdate.Source).</summary>
    public static class FieldSources
    {
        /// <summary>A fixed value (Value).</summary>
        public const string Value = "value";
        /// <summary>Clears the field (NULL).</summary>
        public const string Empty = "empty";
        /// <summary>Current date and time (UTC), plus Offset Unit.</summary>
        public const string Now = "now";
        /// <summary>Today's date (server's local calendar), plus Offset Unit.</summary>
        public const string Today = "today";
        /// <summary>An answer in the submitted form (Value = "data.fieldName").</summary>
        public const string Data = "data";
        /// <summary>The user id of the person acting.</summary>
        public const string Actor = "actor";
        /// <summary>The name of the person acting.</summary>
        public const string ActorName = "actorName";
        /// <summary>The remarks typed with the action.</summary>
        public const string Remarks = "remarks";
        /// <summary>The application number.</summary>
        public const string Number = "number";

        public static bool IsKnown(string? source) =>
            source is Value or Empty or Now or Today or Data or Actor or ActorName or Remarks or Number;
    }

    public static class OutputKeys
    {
        public const string Next = "next";
        public const string Resubmitted = "resubmitted";
        public const string Expired = "expired";
        public const string Done = "done";
        public const string Generated = "generated";
        /// <summary>A Waiting Period step's days have passed.</summary>
        public const string Elapsed = "elapsed";
        public const string Default = "default";

        /// <summary>Optional output of an End step: Notify / Update Fields steps run after the application finishes.</summary>
        public const string Finished = "finished";
    }

    public static class AssignBy
    {
        public const string Role = "role";
        public const string Permission = "permission";
        public const string User = "user";
        public const string PreviousActor = "previousActor";
        public const string Applicant = "applicant";
    }

    /// <summary>Status of a transfer waiting for approval (utblWfTransferRequest.Status).</summary>
    public static class TransferRequestStatuses
    {
        public const string Pending = "Pending";
        public const string Approved = "Approved";
        public const string Rejected = "Rejected";
        public const string Cancelled = "Cancelled";
    }

    /// <summary>Who approves a jurisdiction transfer (TransferApprovalParams.Mode).</summary>
    public static class TransferApprovalModes
    {
        public const string None = "none";
        public const string Role = "role";
        public const string User = "user";
        public const string Chosen = "chosen";

        public static bool IsKnown(string? mode) => mode is null or None or Role or User or Chosen;
    }

    /// <summary>
    /// What a "Change jurisdiction" action does when the new district follows another workflow
    /// (utblWfService.OnJurisdictionChange, utblWfServiceDistrictWorkflow.OnJurisdictionChange).
    /// </summary>
    public static class JurisdictionChangeModes
    {
        /// <summary>The application carries on in its current workflow (default).</summary>
        public const string Keep = "keep";

        /// <summary>It moves to the new district's workflow: the step with the same id there, else its first step.</summary>
        public const string Switch = "switch";

        public static bool IsKnown(string? mode) => mode is null or Keep or Switch;
    }

    /// <summary>Where an application returned to the applicant goes when they resubmit (ActionDefinition.ResubmitMode).</summary>
    public static class ResubmitModes
    {
        /// <summary>Back to the returning step (or ResubmitTo), to the officer who returned it while still eligible.</summary>
        public const string Step = "step";

        /// <summary>Starts the workflow again from Application Submitted, as a fresh submission.</summary>
        public const string Start = "start";

        public static bool IsKnown(string? mode) => mode is null or Step or Start;
    }

    /// <summary>Who a transfer action may hand the task to (TransferTargetParams.By).</summary>
    public static class TransferTargets
    {
        /// <summary>The officers eligible for this step (its roles, permission, zone and posting).</summary>
        public const string Step = "step";
        public const string Role = "role";
        public const string Permission = "permission";
        public const string User = "user";

        public static bool IsKnown(string? by) => by is null or Step or Role or Permission or User;
    }

    /// <summary>Where the department / section of an assignment comes from (AssignmentParams.OrgUnitFrom).</summary>
    public static class OrgUnitSources
    {
        public const string Any = "any";
        public const string Fixed = "fixed";
        /// <summary>The applicant's own unit (their primary posting), e.g. leave requests go to their section head.</summary>
        public const string Applicant = "applicant";
        /// <summary>The unit above the applicant's, e.g. the department of their section.</summary>
        public const string ApplicantParent = "applicantParent";

        public static bool IsKnown(string? value) => value is null or Any or Fixed or Applicant or ApplicantParent;
    }

    public static class AssignStrategies
    {
        public const string Pool = "pool";
        public const string Direct = "direct";
        public const string LeastLoaded = "leastLoaded";
        public const string RoundRobin = "roundRobin";
    }

    public static class ApplicantActionKinds
    {
        public const string Correction = "correction";
        public const string Upload = "upload";
        public const string Acknowledge = "acknowledge";

        /// <summary>
        /// Fill in the next part of the application (e.g. sale deed, NOCs): its fields are marked "Filled later" in the
        /// form, hidden when applying, and unlocked here (EditableFields, at least one).
        /// </summary>
        public const string Provide = "provide";
    }

    /// <summary>Where a Waiting Period counts from (WaitPeriodParams.CountFrom).</summary>
    public static class WaitPeriodStarts
    {
        /// <summary>When the application reaches the step.</summary>
        public const string Arrival = "arrival";
        /// <summary>The latest of the dates in DateFields (e.g. notice issued, notice published).</summary>
        public const string Fields = "fields";
    }

    public static class DeadlineBehaviours
    {
        public const string Remind = "remind";
        public const string Expire = "expire";
    }

    public static class AuditEvents
    {
        public const string Started = "Started";
        public const string Action = "Action";
        public const string Claimed = "Claimed";
        public const string Released = "Released";
        public const string Transferred = "Transferred";
        public const string Consulted = "Consulted";
        public const string ConsultReplied = "ConsultReplied";
        public const string EventReceived = "EventReceived";
        public const string DocumentGenerated = "DocumentGenerated";
        public const string Withdrawn = "Withdrawn";
        public const string AdminMoved = "AdminMoved";
        public const string Completed = "Completed";
        public const string NoEligibleAssignee = "NoEligibleAssignee";
        public const string Migrated = "Migrated";
        public const string Pulled = "Pulled";
        public const string Recalled = "Recalled";
        public const string Reopened = "Reopened";
        public const string EndAction = "EndAction";
        public const string VersionUpgraded = "VersionUpgraded";
        /// <summary>The application form was saved with changed answers (AuditDataDto.Changes).</summary>
        public const string Edited = "Edited";
        public const string Reassigned = "Reassigned";
        public const string TakenBack = "TakenBack";
        public const string AppointmentBooked = "AppointmentBooked";
        public const string ExternalChecked = "ExternalChecked";
        public const string JurisdictionChanged = "JurisdictionChanged";
        public const string TransferRequested = "TransferRequested";
        public const string TransferRejected = "TransferRejected";

        /// <summary>The application was handed to another applicant (IWorkflowEngine.ChangeApplicantAsync).</summary>
        public const string ApplicantChanged = "ApplicantChanged";
    }

    public static class OutboxEvents
    {
        public const string TaskCreated = "workflow.taskCreated";
        public const string StatusChanged = "workflow.statusChanged";
        public const string Notify = "workflow.notify";
        public const string TaskOverdue = "workflow.taskOverdue";

        /// <summary>
        /// An officer or the applicant took a step's button (ActionTakenPayload). Not notified; for the host's own
        /// IWorkflowEventHandler, e.g. update another system when "Database updated" is pressed.
        /// </summary>
        public const string ActionTaken = "workflow.actionTaken";

        /// <summary>A message to named users (MessageEventPayload), e.g. a transfer awaiting their approval.</summary>
        public const string Message = "workflow.message";
    }
}
