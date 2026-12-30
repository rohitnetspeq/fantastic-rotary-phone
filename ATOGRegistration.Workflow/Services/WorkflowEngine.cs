using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging;
using ATOGRegistration.Workflow.Data;
using ATOGRegistration.Workflow.Interfaces;
using ATOGRegistration.Workflow.Interfaces.Adapters;
using ATOGRegistration.Workflow.Models.Constants;
using ATOGRegistration.Workflow.Models.Dtos;
using ATOGRegistration.Workflow.Models.Dtos.Adapters;
using ATOGRegistration.Workflow.Models.Dtos.Graph;
using ATOGRegistration.Workflow.Models.Dtos.Runtime;
using ATOGRegistration.Workflow.Models.Entities;
using ATOGRegistration.Workflow.Models.Enums;
using ATOGRegistration.Workflow.Services.Handlers;
using System.Text.Json;

using ATOGRegistration.Workflow.Services.Directory;

namespace ATOGRegistration.Workflow.Services
{
    /// <summary>
    /// Runs workflow instances. Every public operation is a single transaction: workflow tables, audit, outbox
    /// and the host status update (via IWorkflowSubjectProvider) commit or roll back together.
    /// </summary>
    public partial class WorkflowEngine : IWorkflowEngine
    {
        private readonly WorkflowDbContext _db;
        private readonly WorkflowDefinitionCache _definitions;
        private readonly WorkflowNodeHandlerRegistry _handlers;
        private readonly IWorkflowSubjectProvider _subjects;
        private readonly PostingAwareDirectory _directory;
        private readonly WorkflowPeople _people;
        private readonly IWorkflowStatusCatalog _statuses;
        private readonly IWorkflowSubjectFields? _subjectFields;
        private readonly IWorkflowSubjectAnswers? _subjectAnswers;
        private readonly IWorkflowFormCatalog _forms;
        private readonly IWorkflowZoneCatalog? _zones;
        private readonly IReadOnlyList<IWorkflowActionGuard> _guards;
        private readonly IReadOnlyList<IWorkflowOtpProvider> _otpProviders;
        private readonly IWorkflowExternalChecks? _externalChecks;
        private readonly ILogger<WorkflowEngine> _logger;

        public WorkflowEngine(
            WorkflowDbContext db,
            WorkflowDefinitionCache definitions,
            WorkflowNodeHandlerRegistry handlers,
            IWorkflowSubjectProvider subjects,
            PostingAwareDirectory directory,
            WorkflowPeople people,
            IWorkflowStatusCatalog statuses,
            IEnumerable<IWorkflowSubjectFields> subjectFields,
            IEnumerable<IWorkflowSubjectAnswers> subjectAnswers,
            IWorkflowFormCatalog forms,
            IEnumerable<IWorkflowZoneCatalog> zones,
            IEnumerable<IWorkflowActionGuard> guards,
            IEnumerable<IWorkflowOtpProvider> otpProviders,
            ILogger<WorkflowEngine> logger,
            IEnumerable<IWorkflowExternalChecks>? externalChecks = null)
        {
            _externalChecks = externalChecks?.FirstOrDefault();
            _otpProviders = otpProviders.ToList();
            _zones = zones.FirstOrDefault();
            _guards = guards.ToList();
            _forms = forms;
            _db = db;
            _definitions = definitions;
            _handlers = handlers;
            _subjects = subjects;
            _directory = directory;
            _people = people;
            _statuses = statuses;
            _subjectFields = subjectFields.FirstOrDefault();
            _subjectAnswers = subjectAnswers.FirstOrDefault();
            _logger = logger;
        }

        public Task<WorkflowResult<ActionOutcomeDto>> StartAsync(string serviceCode, string subjectId, WorkflowActor actor, CancellationToken cancellationToken = default) =>
            RunAsync(async () =>
            {
                var service = await _db.utblWfServices
                    .FirstOrDefaultAsync(s => s.Code == serviceCode && s.IsActive, cancellationToken)
                    ?? throw new WorkflowException(WorkflowErrorCode.NotFound, $"Application type '{serviceCode}' was not found or is inactive.");

                var existing = await _db.utblWfInstances
                    .FirstOrDefaultAsync(i => i.SubjectId == subjectId && i.CompletedOn == null, cancellationToken);
                if (existing != null)
                    return ToOutcome(existing, alreadyProcessed: true);

                var subject = await _subjects.GetSubjectAsync(subjectId, cancellationToken)
                    ?? throw new WorkflowException(WorkflowErrorCode.NotFound, "The application to start the workflow for was not found.");

                // The application's district may follow its own workflow
                var zone = await ResolveZoneAsync(subject, await _directory.Jurisdictions.RoutingMapAsync(service, cancellationToken), cancellationToken);
                var workflowCode = await ServiceWorkflowResolver.GetWorkflowCodeAsync(_db, service, zone.DistrictID, cancellationToken);
                var definitionId = await ServiceWorkflowResolver.GetPublishedDefinitionIdAsync(_db, workflowCode, cancellationToken);
                var workflow = await _definitions.GetAsync(definitionId, cancellationToken);
                var trigger = workflow.Trigger
                    ?? throw new WorkflowException(WorkflowErrorCode.InvalidState, $"Workflow '{workflow.Code}' has no 'Application Submitted' step.");

                var instance = new utblWfInstance
                {
                    ServiceId = service.Id,
                    DefinitionId = definitionId,
                    SubjectId = subject.SubjectId,
                    SubjectNumber = subject.SubjectNumber,
                    ApplicantUserId = subject.ApplicantUserId,
                    ApplicantType = ApplicantTypeOf(service, subject),
                    DistrictID = zone.DistrictID,
                    BlockID = zone.BlockID,
                    GPUID = zone.GPUID,
                    CurrentNodeId = trigger.Id,
                    CurrentNodeName = trigger.Name,
                    Status = WfStatus.Submitted,
                    StartedById = actor.UserId ?? subject.ApplicantUserId,
                    StartedOn = DateTime.UtcNow
                };
                _db.utblWfInstances.Add(instance);

                var run = new RunContext(instance, workflow, new WorkflowState(), actor, isNew: true) { Subject = subject };
                await SetJurisdictionAsync(run, zone.Values, cancellationToken);
                AddAudit(run, AuditEvents.Started, null, null, trigger.Id, actorType: ActorTypeFor(run, actor));

                await AdvanceAsync(run, trigger.Id, preferredAssigneeId: null, cancellationToken);
                return await FinishAsync(run, cancellationToken);
            });

        /// <summary>Most changes kept in one history entry, and the longest text kept per value.</summary>
        private const int MaxRecordedChanges = 100;
        private const int MaxChangeValueChars = 500;

        public Task<WorkflowResult<bool>> RecordChangesAsync(RecordChangesRequest request, WorkflowActor actor, CancellationToken cancellationToken = default) =>
            RunAsync(async () =>
            {
                var changes = request.Changes.Where(c => !string.IsNullOrWhiteSpace(c.Field)).Take(MaxRecordedChanges).Select(c => new FieldChange
                {
                    Field = Shorten(c.Field.Trim(), 200)!,
                    Title = Shorten(c.Title, 300),
                    Old = Shorten(c.Old, MaxChangeValueChars),
                    New = Shorten(c.New, MaxChangeValueChars)
                }).ToList();
                if (changes.Count == 0)
                    return false;

                var instance = await _db.utblWfInstances.AsNoTracking()
                    .Where(i => i.SubjectId == request.SubjectId)
                    .Select(i => new { i.Id, i.CurrentNodeId, i.ApplicantUserId })
                    .FirstOrDefaultAsync(cancellationToken);
                if (instance == null)
                    return false;

                _db.utblWfAuditLogs.Add(new utblWfAuditLog
                {
                    InstanceId = instance.Id,
                    EventType = AuditEvents.Edited,
                    FromNodeId = instance.CurrentNodeId,
                    ToNodeId = instance.CurrentNodeId,
                    ActionLabel = "Changed details",
                    ActorId = actor.UserId,
                    ActorName = actor.DisplayName,
                    ActorType = actor.UserId == null ? WfActorType.System
                        : actor.UserId == instance.ApplicantUserId ? WfActorType.Applicant : WfActorType.Official,
                    IPAddress = actor.IPAddress,
                    DataJson = WorkflowJson.Serialize(new AuditDataDto { Changes = changes }),
                    PerformedOn = DateTime.UtcNow
                });
                await _db.SaveChangesAsync(cancellationToken);
                return true;
            });

        private static string? Shorten(string? text, int max) =>
            text == null || text.Length <= max ? text : text[..(max - 1)] + "…";

        public async Task<WorkflowResult<ActionOutcomeDto>> ExecuteActionAsync(ExecuteActionRequest request, WorkflowActor actor, CancellationToken cancellationToken = default)
        {
            // A wrong one-time code fails the action (rolled back); the try is counted afterwards
            Guid? wrongOtp = null;
            var result = await RunAsync(async () =>
            {
                if (!string.IsNullOrWhiteSpace(request.IdempotencyKey))
                {
                    var processedInstanceId = await _db.utblWfTasks
                        .Where(t => t.IdempotencyKey == request.IdempotencyKey)
                        .Select(t => (Guid?)t.InstanceId)
                        .FirstOrDefaultAsync(cancellationToken);
                    if (processedInstanceId != null)
                    {
                        var processed = await _db.utblWfInstances.FirstAsync(i => i.Id == processedInstanceId, cancellationToken);
                        return ToOutcome(processed, alreadyProcessed: true);
                    }
                }

                var task = await LoadOpenTaskAsync(request.TaskId, cancellationToken);
                var run = await LoadRunAsync(task.Instance, actor, cancellationToken);
                var node = run.Workflow.GetNode(task.NodeId);

                // An officer's "stay" button while the application waits for an event (the applicant's task stays theirs)
                var waitOfficer = task.TaskType == WfTaskType.External && node.Type == NodeTypes.WaitForEvent && task.AssignedToId != actor.UserId;
                var action = (waitOfficer ? WorkflowWaitOfficers.Actions(node) : GetTaskActions(task, node)).FirstOrDefault(a => a.Key == request.ActionKey)
                    ?? throw new WorkflowException(WorkflowErrorCode.Validation, $"Action '{request.ActionKey}' is not available on this step.");
                if (action.Kind == ActionKinds.OpenPage)
                    throw new WorkflowException(WorkflowErrorCode.InvalidState, $"'{action.Label}' opens a page; it is not taken here.");
                if (CustomHandling.RequiresOwnEndpoint(action.Custom) && !request.FromOwnEndpoint)
                    throw new WorkflowException(WorkflowErrorCode.InvalidState, $"'{action.Label}' is taken through its own endpoint ({action.Custom!.ApiUrl}).");
                if (!await AllowsAsync(run, action.Condition, cancellationToken))
                    throw new WorkflowException(WorkflowErrorCode.Validation, $"'{action.Label}' is not available for this application.");

                if (waitOfficer)
                {
                    if (string.IsNullOrEmpty(actor.UserId) || !await WorkflowWaitOfficers.CanActAsync(_directory, node, run.Instance, await JurisdictionAsync(run, cancellationToken), actor.UserId, cancellationToken))
                        throw new WorkflowException(WorkflowErrorCode.Forbidden, "You are not one of the officers who may act while this application waits.");
                }
                else
                    await AuthorizeAsync(task, run, actor, cancellationToken);

                await GuardAsync(run, node, action, actor, cancellationToken);
                if (action.EnabledWhen != null && !await AllowsAsync(run, action.EnabledWhen, cancellationToken))
                    throw new WorkflowException(WorkflowErrorCode.Validation,
                        string.IsNullOrWhiteSpace(action.EnabledWhenMessage) ? $"'{action.Label}' is not available yet for this application." : action.EnabledWhenMessage.Trim());
                if (WorkflowActionCatalog.MissingDocumentReport(action.Document, run.State, action.Label) is { } missingReport)
                    throw new WorkflowException(WorkflowErrorCode.Validation, missingReport);

                if (action.Otp != null)
                {
                    var (problem, challengeId) = await CheckOtpAsync(task, action, actor, request.Otp, cancellationToken);
                    if (problem != null)
                    {
                        wrongOtp = challengeId;
                        throw new WorkflowException(WorkflowErrorCode.Validation, problem);
                    }
                }

                var remarksMode = WorkflowActionCatalog.RemarksMode(run.Workflow, node.Id, action);
                if (remarksMode == FieldModes.Hidden)
                    request.Remarks = null;
                if (action.RemarksMinLength is > 0 and var minimum && !string.IsNullOrWhiteSpace(request.Remarks) && request.Remarks.Trim().Length < minimum)
                    throw new WorkflowException(WorkflowErrorCode.Validation, $"Write meaningful remarks for '{action.Label}': at least {minimum} characters.");

                // Every document verified, or the documents marked sent back (their problems join the remarks, and
                // count as the remarks a return requires)
                await ApplyDocumentRulesAsync(run, node, action, request, cancellationToken);
                if (remarksMode == FieldModes.Required && string.IsNullOrWhiteSpace(request.Remarks))
                    throw new WorkflowException(WorkflowErrorCode.Validation, $"Remarks are required for '{action.Label}'.");

                run.ActionKey = action.Key;
                run.ActionLabel = action.Label;
                run.Remarks = request.Remarks;
                run.Document = CheckDocument(action.Document, action.Label, request.Document);
                // Who may fill the step's report form first: an officer not mapped to it is told so, not asked to fill it.
                // An optional form left empty needs no mapping.
                var stageFormMode = WorkflowActionCatalog.StageFormMode(node, action);
                var filled = !string.IsNullOrWhiteSpace(request.StageFormData) && request.StageFormData.Trim() != "{}";
                if (stageFormMode == FieldModes.Required || (stageFormMode == FieldModes.Optional && filled))
                    await AuthorizeStageFormAsync(node, action, actor, cancellationToken);
                run.StageForm = CheckStageForm(node, action, request.StageFormData);
                if (run.StageForm != null)
                {
                    run.StageForm.FormVersion = (await _forms.GetSchemaAsync(run.StageForm.FormId, null, cancellationToken))?.Version;
                    // Later steps may route on it (Conditions, Waiting Period dates): reports.<formId>.<field>
                    using var answers = JsonDocument.Parse(run.StageForm.DataJson);
                    run.State.Reports[run.StageForm.FormId] = answers.RootElement.Clone();
                }

                // A check with an outside system (e.g. land records), refused when required and it fails
                await RunExternalCheckAsync(run, task, node, action, actor, cancellationToken);

                // An officer's time booked with the action (refused when they are booked then)
                await BookAppointmentAsync(run, task, node, action, request, actor, cancellationToken);

                // The action's own field updates first: steps it leads to (e.g. an End) may set the same field later.
                // A jurisdiction change sets them once the new answers are in (they may copy data.district to a column).
                if (action.Kind != ActionKinds.Jurisdiction)
                    await QueueFieldsAsync(run, action.SetFields, cancellationToken);

                // Later buttons of the step may wait for it (actions.<key>); cleared when the step is entered again
                if (action.Kind is not (ActionKinds.Pull or ActionKinds.Release))
                    run.State.TakenActions[action.Key] = new TakenAction { NodeId = node.Id, TakenOn = DateTime.UtcNow };

                switch (action.Kind)
                {
                    case ActionKinds.Wired:
                        {
                            var target = run.Workflow.FindTarget(node.Id, action.Key)
                                ?? throw new WorkflowException(WorkflowErrorCode.InvalidState, $"Action '{action.Label}' is not connected to a next step.");
                            await MoveAsync(run, task, node, action, request, actor, target, cancellationToken);
                            break;
                        }
                    case ActionKinds.Sender:
                        {
                            var sender = run.State.ReturnStack.LastOrDefault()
                                ?? throw new WorkflowException(WorkflowErrorCode.Validation, "There is no previous step to return this application to.");
                            await MoveAsync(run, task, node, action, request, actor, sender.NodeId, cancellationToken);
                            break;
                        }
                    case ActionKinds.ChooseStep:
                        {
                            var allowed = GetChooseStepTargets(run, node, action);
                            if (string.IsNullOrEmpty(request.TargetNodeId) || allowed.All(s => s.NodeId != request.TargetNodeId))
                                throw new WorkflowException(WorkflowErrorCode.Validation, "Select one of the allowed steps to send the application to.");
                            await MoveAsync(run, task, node, action, request, actor, request.TargetNodeId, cancellationToken);
                            break;
                        }
                    case ActionKinds.Applicant:
                    case ActionKinds.Hold:
                        await ReturnToApplicantAsync(run, task, node, action, request, actor, cancellationToken);
                        break;
                    case ActionKinds.Resubmit:
                        await ResubmitAsync(run, task, node, action, request, actor, cancellationToken);
                        break;
                    case ActionKinds.Consult:
                        await ConsultAsync(run, task, node, action, request, actor, cancellationToken);
                        break;
                    case ActionKinds.Reply:
                        await ReplyAsync(run, task, node, action, request, actor, cancellationToken);
                        break;
                    case ActionKinds.Transfer:
                        await TransferAsync(run, task, node, action, request, actor, cancellationToken);
                        break;
                    case ActionKinds.Jurisdiction:
                        await ChangeJurisdictionAsync(run, task, node, action, request, actor, cancellationToken);
                        break;
                    case ActionKinds.Pull:
                        Pull(run, task, node, action, request, actor);
                        break;
                    case ActionKinds.Release:
                        Release(run, task, node, action, request);
                        break;
                    case ActionKinds.Stay:
                        // Recorded (remarks, report form, document, field updates, the actionTaken event); the task stays open,
                        // optionally under the button's own status (e.g. "Report prepared – awaiting signed copy")
                        if (action.StatusCode != null)
                            run.State.HostStatusCode = action.StatusCode;
                        AddAudit(run, AuditEvents.Action, task, node.Id, node.Id, action.Key, action.Label, request.Remarks, ActorTypeFor(run, actor));
                        break;
                    default:
                        throw new WorkflowException(WorkflowErrorCode.InvalidState, $"Unsupported action kind '{action.Kind}'.");
                }

                // "Also do" arrow of an action the engine routes (return, hold, mark-to…): notifications, field updates
                // (a jurisdiction change runs them itself, before it may move to another district's workflow)
                if (ActionKinds.HasSideOutput(action.Kind) && action.Kind != ActionKinds.Jurisdiction)
                    await RunSideEffectsAsync(run, node.Id, action.Key, cancellationToken);

                // The workflow's own notifications on this kind of button at any step (every return, transfer, pull…)
                RaiseEvent(run, WorkflowEvents.OfActionKind(action.Kind), node.Id, action.Label, request.Remarks,
                    action.Kind is ActionKinds.Transfer or ActionKinds.Sender or ActionKinds.Release ? actor.UserId : null);

                // For the host's own code (IWorkflowEventHandler), saved with the action
                EnqueueActionTaken(run, task, node, action, request.Remarks);

                return await FinishAsync(run, cancellationToken);
            });

            if (wrongOtp is { } challenge)
                await _db.utblWfOtpChallenges.Where(c => c.Id == challenge)
                    .ExecuteUpdateAsync(s => s.SetProperty(c => c.Attempts, c => c.Attempts + 1), cancellationToken);
            return result;
        }

        public Task<WorkflowResult<ActionOutcomeDto>> SignalEventAsync(EventSignalRequest request, WorkflowActor actor, CancellationToken cancellationToken = default) =>
            RunAsync(async () =>
            {
                var key = (request.EventKey ?? string.Empty).Trim().ToLowerInvariant();
                if (!WaitForEventHandler.IsValidEventKey(key))
                    throw new WorkflowException(WorkflowErrorCode.Validation, "Give the event key, e.g. payment.");

                var instance = await _db.utblWfInstances
                    .FirstOrDefaultAsync(i => i.SubjectId == request.SubjectId && i.CompletedOn == null, cancellationToken)
                    ?? throw new WorkflowException(WorkflowErrorCode.NotFound,
                        "This application has no workflow in progress. Events before submission are not recorded here; let the Wait for Event step check your data with 'Already done when'.");

                var run = await LoadRunAsync(instance, actor, cancellationToken);
                run.State.Events[key] = new ReceivedEvent { ReceivedOn = DateTime.UtcNow, Reference = request.Reference };
                run.ActionKey = key;
                run.Remarks = request.Remarks;

                // Is a step waiting for it right now?
                var openTasks = await _db.utblWfTasks
                    .Where(t => t.InstanceId == instance.Id && t.TaskType == WfTaskType.External
                        && (t.Status == WfTaskStatus.Pending || t.Status == WfTaskStatus.Claimed))
                    .ToListAsync(cancellationToken);
                var waiting = openTasks
                    .Select(t => (Task: t, Node: run.Workflow.FindNode(t.NodeId)))
                    .Where(x => x.Node?.Type == NodeTypes.WaitForEvent)
                    .Select(x => (x.Task, Settings: WorkflowJson.ReadParams<WaitForEventParams>(x.Node!.Params)))
                    .FirstOrDefault(x => string.Equals(x.Settings.EventKey, key, StringComparison.OrdinalIgnoreCase));

                var label = waiting.Task != null ? waiting.Settings.Label : key;
                var text = string.IsNullOrWhiteSpace(request.Reference) ? $"{label} received" : $"{label} received ({request.Reference})";

                if (waiting.Task == null)
                {
                    // Remembered: a Wait for Event step for it passes straight through later
                    AddAudit(run, AuditEvents.EventReceived, null, instance.CurrentNodeId, null, key, text, request.Remarks, ActorTypeFor(run, actor));
                    return await FinishAsync(run, cancellationToken);
                }

                CompleteTask(waiting.Task, actor, OutputKeys.Done, null, request.Remarks, null, request.Reference);
                var target = run.Workflow.FindTarget(waiting.Task.NodeId, OutputKeys.Done)
                    ?? throw new WorkflowException(WorkflowErrorCode.InvalidState, $"'{waiting.Task.NodeName}' has no 'done' connection.");
                AddAudit(run, AuditEvents.EventReceived, waiting.Task, waiting.Task.NodeId, target, key, text, request.Remarks, ActorTypeFor(run, actor));

                await AdvanceAsync(run, target, null, cancellationToken);
                return await FinishAsync(run, cancellationToken);
            });

        public Task<WorkflowResult<ActionOutcomeDto>> CompletePaymentAsync(SubjectSignalRequest request, WorkflowActor actor, CancellationToken cancellationToken = default) =>
            SignalEventAsync(new EventSignalRequest
            {
                SubjectId = request.SubjectId,
                EventKey = "payment",
                Reference = request.Reference,
                Remarks = request.Remarks
            }, actor, cancellationToken);

        public Task<WorkflowResult<ActionOutcomeDto>> CompleteGenerationAsync(SubjectSignalRequest request, WorkflowActor actor, CancellationToken cancellationToken = default) =>
            RunAsync(async () =>
            {
                var (run, task) = await LoadOpenSubjectTaskAsync(request.SubjectId, WfTaskType.Generate, actor, cancellationToken);
                var custom = WorkflowJson.ReadParams<GenerateDocumentParams>(run.Workflow.GetNode(task.NodeId).Params).Custom;
                if (CustomHandling.RequiresOwnEndpoint(custom) && !request.FromOwnEndpoint)
                    throw new WorkflowException(WorkflowErrorCode.InvalidState, $"This document is marked generated through its own endpoint ({custom!.ApiUrl}).");
                await AuthorizeAsync(task, run, actor, cancellationToken);
                CompleteTask(task, actor, OutputKeys.Generated, null, request.Remarks, null, request.Reference);
                run.ActionKey = OutputKeys.Generated;

                var target = run.Workflow.FindTarget(task.NodeId, OutputKeys.Generated)
                    ?? throw new WorkflowException(WorkflowErrorCode.InvalidState, "The generation step has no 'generated' connection.");
                AddAudit(run, AuditEvents.DocumentGenerated, task, task.NodeId, target, OutputKeys.Generated,
                    string.IsNullOrEmpty(request.Reference) ? "Document generated" : $"Document generated ({request.Reference})", request.Remarks);

                await AdvanceAsync(run, target, null, cancellationToken);
                return await FinishAsync(run, cancellationToken);
            });

        public Task<WorkflowResult<ActionOutcomeDto>> WithdrawAsync(SubjectSignalRequest request, WorkflowActor actor, CancellationToken cancellationToken = default) =>
            RunAsync(async () =>
            {
                var instance = await LoadActiveInstanceAsync(request.SubjectId, cancellationToken);
                if (instance.ApplicantUserId != actor.UserId)
                    throw new WorkflowException(WorkflowErrorCode.Forbidden, "Only the applicant can withdraw this application.");

                var run = await LoadRunAsync(instance, actor, cancellationToken);
                // The officer who had it is told when the workflow's notifications say so ("the officer who had it before")
                var officerTask = await WorkflowReassign.FindTaskAsync(_db.utblWfTasks, instance.Id, cancellationToken);
                await CancelOpenTasksAsync(instance.Id, cancellationToken);

                instance.Status = WfStatus.Withdrawn;
                instance.CompletedOn = DateTime.UtcNow;
                instance.CurrentNodeName = "Withdrawn";
                AddAudit(run, AuditEvents.Withdrawn, null, instance.CurrentNodeId, null, null, "Withdrawn", request.Remarks, WfActorType.Applicant);
                RaiseEvent(run, WorkflowEvents.Withdrawn, instance.CurrentNodeId, "Withdrawn", request.Remarks,
                    officerTask == null ? null : WorkflowReassign.HolderOf(officerTask));

                return await FinishAsync(run, cancellationToken);
            });

        public Task<WorkflowResult<ActionOutcomeDto>> ExecuteEndActionAsync(EndActionRequest request, WorkflowActor actor, CancellationToken cancellationToken = default) =>
            RunAsync(async () =>
            {
                if (string.IsNullOrEmpty(actor.UserId))
                    throw new WorkflowException(WorkflowErrorCode.Forbidden, "You must be signed in to act on this application.");

                var instance = await _db.utblWfInstances
                    .Where(i => i.SubjectId == request.SubjectId)
                    .OrderByDescending(i => i.StartedOn)
                    .FirstOrDefaultAsync(cancellationToken)
                    ?? throw new WorkflowException(WorkflowErrorCode.NotFound, "No workflow exists for this application.");
                if (instance.CompletedOn == null)
                    throw new WorkflowException(WorkflowErrorCode.InvalidState, "This application is still in progress. Use the actions of its current step.");

                var run = await LoadRunAsync(instance, actor, cancellationToken);
                var action = WorkflowActionCatalog.GetEndActions(run.Workflow, instance, run.State).FirstOrDefault(a => a.Key == request.ActionKey)
                    ?? throw new WorkflowException(WorkflowErrorCode.InvalidState, "This action is not available on this application.");
                if (CustomHandling.RequiresOwnEndpoint(action.Custom) && !request.FromOwnEndpoint)
                    throw new WorkflowException(WorkflowErrorCode.InvalidState, $"'{action.Label}' is taken through its own endpoint ({action.Custom!.ApiUrl}).");

                if (!await _directory.CanActAsync(actor.UserId, WorkflowActionCatalog.EndActionRule(action), new ZoneRef(), cancellationToken))
                    throw new WorkflowException(WorkflowErrorCode.Forbidden, "You are not allowed to take this action.");
                // A page action is recorded after the host page did its work, which may have changed what the
                // condition reads (e.g. Form B became Form A), so the condition only gates offering it
                var opensPage = WorkflowActionCatalog.OpensPage(action);
                var reopens = action.Behaviour == EndActionBehaviours.Reopen;
                if (!opensPage && !await AllowsAsync(run, action.Condition, cancellationToken))
                    throw new WorkflowException(WorkflowErrorCode.Validation, $"'{action.Label}' is not available for this application.");

                if (WorkflowActionCatalog.RemarksMode(action) == FieldModes.Required && string.IsNullOrWhiteSpace(request.Remarks))
                    throw new WorkflowException(WorkflowErrorCode.Validation, "Remarks are required.");
                if (!opensPage && WorkflowActionCatalog.MissingDocumentReport(action.Document, run.State, action.Label) is { } missingReport)
                    throw new WorkflowException(WorkflowErrorCode.Validation, missingReport);
                var document = opensPage ? null : CheckDocument(action.Document, action.Label, request.Document);

                if (reopens)
                {
                    // Undo: back to a step (default: the one that finished it), approval revoked
                    var (targetId, officerId) = ReopenTarget(run, action);
                    run.ActionKey = action.Key;
                    run.ActionLabel = action.Label;
                    run.Remarks = request.Remarks;
                    run.Document = document;
                    AddAudit(run, AuditEvents.Reopened, null, instance.CurrentNodeId, targetId, action.Key, action.Label, request.Remarks);
                    EnqueueEndActionTaken(run, action, request.Remarks);

                    instance.CompletedOn = null;
                    instance.IsApproved = false;
                    instance.ApprovedOn = null;
                    instance.ApprovedById = null;
                    run.State.ApplicantReturn = null;
                    run.State.HostStatusCode = null;

                    await QueueFieldsAsync(run, action.SetFields, cancellationToken);
                    await AdvanceAsync(run, targetId, officerId, cancellationToken);
                    return await FinishAsync(run, cancellationToken);
                }

                // A page action was carried out by the host page, and issuing changes nothing: record it and keep the
                // outcome as it is
                if (action.Behaviour == EndActionBehaviours.Issue)
                {
                    run.State.IssuedEndActions.Add(action.Key);
                    if (action.StatusCode != null)
                        run.State.HostStatusCode = action.StatusCode;
                }
                else if (!opensPage)
                {
                    instance.Status = action.Outcome;
                    instance.CurrentNodeName = action.Label;
                    instance.IsApproved = false;
                    instance.ApprovedOn = null;
                    instance.ApprovedById = null;
                    run.State.HostStatusCode = action.StatusCode;
                }
                else if (action.StatusCode != null)
                {
                    run.State.HostStatusCode = action.StatusCode;
                }
                run.ActionKey = action.Key;
                run.ActionLabel = action.Label;
                run.Remarks = request.Remarks;
                run.Document = document;
                AddAudit(run, AuditEvents.EndAction, null, instance.CurrentNodeId, null, action.Key, action.Label, request.Remarks);
                EnqueueEndActionTaken(run, action, request.Remarks);
                await QueueFieldsAsync(run, action.SetFields, cancellationToken);

                return await FinishAsync(run, cancellationToken);
            });

        public Task<WorkflowResult<ActionOutcomeDto>> RecallAsync(RecallRequest request, WorkflowActor actor, CancellationToken cancellationToken = default) =>
            RunAsync(async () =>
            {
                if (string.IsNullOrEmpty(actor.UserId))
                    throw new WorkflowException(WorkflowErrorCode.Forbidden, "You must be signed in to act on this application.");
                if (string.IsNullOrWhiteSpace(request.Remarks))
                    throw new WorkflowException(WorkflowErrorCode.Validation, "Give the reason for taking the application back.");

                var instance = await LoadActiveInstanceAsync(request.SubjectId, cancellationToken);
                var run = await LoadRunAsync(instance, actor, cancellationToken);
                var applicantTask = await _db.utblWfTasks
                    .FirstOrDefaultAsync(t => t.InstanceId == instance.Id && t.TaskType == WfTaskType.Applicant
                        && (t.Status == WfTaskStatus.Pending || t.Status == WfTaskStatus.Claimed), cancellationToken)
                    ?? throw new WorkflowException(WorkflowErrorCode.InvalidState, "This application is not with the applicant.");

                var target = WorkflowRecall.Find(run.Workflow, run.State, applicantTask)
                    ?? throw new WorkflowException(WorkflowErrorCode.InvalidState, "There is no officer step to take this application back to.");
                if (!await WorkflowRecall.CanRecallAsync(_directory, actor.UserId, target, run.Workflow, instance, cancellationToken))
                    throw new WorkflowException(WorkflowErrorCode.Forbidden, "Only the officer who sent it, or officers of that step, can take it back.");

                CancelTask(applicantTask);
                run.State.ApplicantReturn = null;
                if (target.StackIndex >= 0)
                    run.State.ReturnStack.RemoveRange(target.StackIndex, run.State.ReturnStack.Count - target.StackIndex);

                run.ActionKey = ActionKinds.Recall;
                run.Remarks = request.Remarks;
                AddAudit(run, AuditEvents.Recalled, applicantTask, applicantTask.NodeId, target.NodeId, ActionKinds.Recall, "Taken back from the applicant", request.Remarks);
                RaiseEvent(run, WorkflowEvents.Recalled, target.NodeId, "Taken back from the applicant", request.Remarks);
                await _subjects.SetEditableFieldsAsync(instance.SubjectId, Array.Empty<string>(), cancellationToken);

                await AdvanceAsync(run, target.NodeId, target.UserId, cancellationToken);
                return await FinishAsync(run, cancellationToken);
            });

        public Task<WorkflowResult<ActionOutcomeDto>> ReassignAsync(ReassignRequest request, WorkflowActor actor, CancellationToken cancellationToken = default) =>
            RunAsync(async () =>
            {
                if (string.IsNullOrEmpty(actor.UserId))
                    throw new WorkflowException(WorkflowErrorCode.Forbidden, "You must be signed in to act on this application.");
                if (string.IsNullOrWhiteSpace(request.TargetUserId))
                    throw new WorkflowException(WorkflowErrorCode.Validation, "Select the officer to reassign this application to.");

                var instance = await LoadActiveInstanceAsync(request.SubjectId, cancellationToken);
                var run = await LoadRunAsync(instance, actor, cancellationToken);
                var task = await WorkflowReassign.FindTaskAsync(_db.utblWfTasks, instance.Id, cancellationToken)
                    ?? throw new WorkflowException(WorkflowErrorCode.InvalidState, "This application is not waiting at an officer step.");
                var node = run.Workflow.GetNode(task.NodeId);
                var settings = WorkflowReassign.SettingsOf(node)
                    ?? throw new WorkflowException(WorkflowErrorCode.InvalidState, $"Applications at '{node.Name}' cannot be reassigned.");
                if (!await WorkflowReassign.CanReassignAsync(_directory, actor.UserId, settings, task, cancellationToken))
                    throw new WorkflowException(WorkflowErrorCode.Forbidden, $"You cannot reassign applications at '{node.Name}'.");

                var current = WorkflowReassign.HolderOf(task);
                if (current == request.TargetUserId)
                    throw new WorkflowException(WorkflowErrorCode.Validation, "The application is already with that officer.");
                if (!await _directory.CanActAsync(request.TargetUserId, RuleFromTask(task), ZoneFromTask(task), cancellationToken))
                    throw new WorkflowException(WorkflowErrorCode.Validation, "The selected officer cannot work on this step for this application.");

                // On a step officers pull from, the new officer has it as pulled; elsewhere it waits in their list
                var pulled = WorkflowJson.ReadParams<ReviewParams>(node.Params).RequirePull;
                task.AssignedToId = request.TargetUserId;
                task.ClaimedById = pulled ? request.TargetUserId : null;
                task.ClaimedOn = pulled ? DateTime.UtcNow : null;
                task.Status = pulled ? WfTaskStatus.Claimed : WfTaskStatus.Pending;
                if (pulled)
                    instance.Status = WfStatus.InProgress;

                var from = current == null ? null : (await _directory.GetUserAsync(current, cancellationToken))?.DisplayName ?? current;
                var to = (await _directory.GetUserAsync(request.TargetUserId, cancellationToken))?.DisplayName ?? request.TargetUserId;
                var remarks = string.IsNullOrWhiteSpace(request.Remarks) ? null : request.Remarks.Trim();
                run.ActionKey = ActionKinds.Reassign;
                run.Remarks = remarks;
                var label = from == null ? $"Reassigned to {to}" : $"Reassigned from {from} to {to}";
                AddAudit(run, AuditEvents.Reassigned, task, node.Id, node.Id, ActionKinds.Reassign, label, remarks);
                RaiseEvent(run, WorkflowEvents.Reassigned, node.Id, label, remarks, current);
                EnqueueTaskCreated(run, task);

                return await FinishAsync(run, cancellationToken);
            });

        public Task<WorkflowResult<ActionOutcomeDto>> ChangeApplicantAsync(ChangeApplicantRequest request, WorkflowActor actor, CancellationToken cancellationToken = default) =>
            RunAsync(async () =>
            {
                if (string.IsNullOrEmpty(actor.UserId))
                    throw new WorkflowException(WorkflowErrorCode.Forbidden, "You must be signed in to act on this application.");
                if (string.IsNullOrWhiteSpace(request.NewApplicantUserId))
                    throw new WorkflowException(WorkflowErrorCode.Validation, "Name the new applicant.");

                var instance = await LoadActiveInstanceAsync(request.SubjectId, cancellationToken);
                var run = await LoadRunAsync(instance, actor, cancellationToken);
                var previous = instance.ApplicantUserId;
                var next = request.NewApplicantUserId.Trim();
                if (previous == next)
                    return await FinishAsync(run, cancellationToken);

                instance.ApplicantUserId = next;
                // The applicant's open steps (corrections, payments, their own actions) wait for the new applicant
                var open = await _db.utblWfTasks
                    .Where(t => t.InstanceId == instance.Id && (t.TaskType == WfTaskType.Applicant || t.TaskType == WfTaskType.External)
                        && (t.Status == WfTaskStatus.Pending || t.Status == WfTaskStatus.Claimed) && t.AssignedToId == previous)
                    .ToListAsync(cancellationToken);
                foreach (var task in open)
                {
                    task.AssignedToId = next;
                    if (task.ClaimedById == previous)
                        task.ClaimedById = next;
                }

                var from = (await _directory.GetUserAsync(previous, cancellationToken))?.DisplayName ?? previous;
                var to = (await _directory.GetUserAsync(next, cancellationToken))?.DisplayName ?? next;
                var remarks = string.IsNullOrWhiteSpace(request.Remarks) ? null : request.Remarks.Trim();
                run.Remarks = remarks;
                AddAudit(run, AuditEvents.ApplicantChanged, open.FirstOrDefault(), instance.CurrentNodeId, instance.CurrentNodeId, null,
                    $"Applicant changed from {from} to {to}", remarks, WfActorType.Applicant);
                return await FinishAsync(run, cancellationToken);
            });

        public Task<WorkflowResult<ActionOutcomeDto>> TakeBackAsync(TakeBackRequest request, WorkflowActor actor, CancellationToken cancellationToken = default) =>
            RunAsync(async () =>
            {
                if (string.IsNullOrEmpty(actor.UserId))
                    throw new WorkflowException(WorkflowErrorCode.Forbidden, "You must be signed in to act on this application.");
                if (string.IsNullOrWhiteSpace(request.Remarks))
                    throw new WorkflowException(WorkflowErrorCode.Validation, "Give the reason for taking the application back.");

                var instance = await LoadActiveInstanceAsync(request.SubjectId, cancellationToken);
                var run = await LoadRunAsync(instance, actor, cancellationToken);
                var task = await WorkflowReassign.FindTaskAsync(_db.utblWfTasks, instance.Id, cancellationToken)
                    ?? throw new WorkflowException(WorkflowErrorCode.InvalidState, "This application is not with an officer.");
                var node = run.Workflow.GetNode(task.NodeId);
                var settings = WorkflowTakeBack.SettingsOf(node)
                    ?? throw new WorkflowException(WorkflowErrorCode.InvalidState, $"Applications at '{node.Name}' cannot be taken back.");
                var target = await WorkflowTakeBack.TargetAsync(run.Workflow, _db.utblWfTasks, instance, node, settings, cancellationToken)
                    ?? throw new WorkflowException(WorkflowErrorCode.InvalidState, "There is no officer step to take this application back to.");
                if (!await WorkflowTakeBack.CanTakeBackAsync(_directory, _db.utblWfTasks, actor.UserId, settings, task, target, instance, cancellationToken))
                    throw new WorkflowException(WorkflowErrorCode.Forbidden, $"You cannot take applications back from '{node.Name}'.");

                var holder = WorkflowReassign.HolderOf(task);
                var from = holder == null ? null : (await _directory.GetUserAsync(holder, cancellationToken))?.DisplayName ?? holder;
                await CancelChildTasksAsync(task.Id, cancellationToken);
                CancelTask(task);
                var index = run.State.ReturnStack.FindLastIndex(e => e.NodeId == target.Id);
                if (index >= 0)
                    run.State.ReturnStack.RemoveRange(index, run.State.ReturnStack.Count - index);

                var remarks = request.Remarks.Trim();
                run.ActionKey = ActionKinds.TakeBack;
                run.Remarks = remarks;
                var label = from == null ? $"Taken back to {target.Name}" : $"Taken back from {from} to {target.Name}";
                AddAudit(run, AuditEvents.TakenBack, task, node.Id, target.Id, ActionKinds.TakeBack, label, remarks);
                RaiseEvent(run, WorkflowEvents.TakenBack, node.Id, label, remarks, holder);

                // The supervisor has it at their step (eligible there: checked above)
                await AdvanceAsync(run, target.Id, actor.UserId, cancellationToken);
                return await FinishAsync(run, cancellationToken);
            });

        /// <summary>Where a reopened application goes: the action's step, or the officer step that finished it.</summary>
        private static (string NodeId, string? OfficerId) ReopenTarget(RunContext run, EndActionDefinition action)
        {
            var stack = run.State.ReturnStack;
            var nodeId = string.IsNullOrEmpty(action.TargetNodeId) ? stack.LastOrDefault()?.NodeId : action.TargetNodeId;
            if (nodeId == null || run.Workflow.FindNode(nodeId) == null)
                throw new WorkflowException(WorkflowErrorCode.InvalidState, "There is no step to reopen this application at.");

            var index = stack.FindLastIndex(e => e.NodeId == nodeId);
            if (index < 0)
                return (nodeId, null);

            var officer = stack[index].UserId;
            stack.RemoveRange(index, stack.Count - index);
            return (nodeId, officer);
        }

        public Task<WorkflowResult<ActionOutcomeDto>> AdminMoveAsync(AdminMoveRequest request, WorkflowActor actor, CancellationToken cancellationToken = default) =>
            RunAsync(async () =>
            {
                if (string.IsNullOrWhiteSpace(request.Reason))
                    throw new WorkflowException(WorkflowErrorCode.Validation, "A reason is required to move an application.");

                var instance = await _db.utblWfInstances
                    .Where(i => i.SubjectId == request.SubjectId)
                    .OrderByDescending(i => i.StartedOn)
                    .FirstOrDefaultAsync(cancellationToken)
                    ?? throw new WorkflowException(WorkflowErrorCode.NotFound, "No workflow exists for this application.");

                var run = await LoadRunAsync(instance, actor, cancellationToken);
                var target = run.Workflow.GetNode(request.NodeId);

                await CancelOpenTasksAsync(instance.Id, cancellationToken);
                instance.CompletedOn = null;
                run.State.ApplicantReturn = null;

                AddAudit(run, AuditEvents.AdminMoved, null, instance.CurrentNodeId, target.Id, null, $"Moved to {target.Name}", request.Reason);
                await AdvanceAsync(run, target.Id, null, cancellationToken);
                return await FinishAsync(run, cancellationToken);
            });

        // ------------------------------------------------------------------ action kinds

        /// <summary>Completes the task and moves the application to another step (wired, sender, chosen step).</summary>
        private async Task MoveAsync(RunContext run, utblWfTask task, WorkflowNode node, ActionDefinition action,
            ExecuteActionRequest request, WorkflowActor actor, string targetNodeId, CancellationToken cancellationToken)
        {
            var target = run.Workflow.GetNode(targetNodeId);
            // The step it goes to, past Notify / Update Fields steps on the way (they still run, from the target)
            var stepId = run.Workflow.FindStepAfter(target.Id) ?? target.Id;
            var picked = await NextOfficerAsync(run, node, action, request, actor, cancellationToken);

            if (action.FinalApproval)
                MarkApproved(run, actor);

            CompleteTask(task, actor, action.Key, stepId, request.Remarks, request.IdempotencyKey);
            await CancelChildTasksAsync(task.Id, cancellationToken);
            AddAudit(run, AuditEvents.Action, task, node.Id, stepId, action.Key,
                picked == null ? action.Label : $"{action.Label} (to {picked.Value.Name})", request.Remarks, ActorTypeFor(run, actor));

            // The officer picked for the next step wins over the one who had it before (return stack)
            var preferredAssignee = UpdateReturnStack(run.State, node, actor.UserId, stepId);
            await AdvanceAsync(run, target.Id, picked?.UserId ?? preferredAssignee, cancellationToken);
        }

        /// <summary>
        /// The officer the actor picked for the next step (ActionDefinition.PickNextOfficer): checked against that
        /// step's own rule for this application. Null when the button does not ask, or (optional) nobody was picked.
        /// </summary>
        private async Task<(string UserId, string Name)?> NextOfficerAsync(RunContext run, WorkflowNode node, ActionDefinition action,
            ExecuteActionRequest request, WorkflowActor actor, CancellationToken cancellationToken)
        {
            if (!WorkflowNextOfficer.Asks(action))
                return null;
            var step = WorkflowNextOfficer.TargetStep(run.Workflow, node, action, request.TargetNodeId);
            if (step == null)
                return null;
            if (string.IsNullOrWhiteSpace(request.NextOfficerId))
            {
                if (action.PickNextOfficer == FieldModes.Required)
                    throw new WorkflowException(WorkflowErrorCode.Validation, $"Choose the officer of '{step.Name}'.");
                return null;
            }

            var (rule, zone) = await WorkflowNextOfficer.RuleAsync(_directory, WorkflowNextOfficer.AssignOf(step)!, run.Instance,
                await JurisdictionAsync(run, cancellationToken), cancellationToken);
            var userId = request.NextOfficerId.Trim();
            if (userId == actor.UserId || !await _directory.CanActAsync(userId, rule, zone, cancellationToken))
                throw new WorkflowException(WorkflowErrorCode.Validation, $"The chosen officer cannot act at '{step.Name}' on this application.");
            var name = (await _directory.GetUserAsync(userId, cancellationToken))?.DisplayName ?? userId;
            return (userId, name);
        }

        private async Task ReturnToApplicantAsync(RunContext run, utblWfTask task, WorkflowNode node, ActionDefinition action,
            ExecuteActionRequest request, WorkflowActor actor, CancellationToken cancellationToken)
        {
            var paymentOnly = action.ApplicantMayChange == ApplicantChangeScopes.Payment;
            var fields = action.PickFields && !paymentOnly ? request.ReturnedFields ?? new List<string>() : new List<string>();
            // The documents marked with a problem are among what the applicant may change. A return of the whole form
            // (no fields picked, the button not limited to the documents) stays whole: they are in it already.
            if (!paymentOnly && run.ReturnDocumentFields is { Count: > 0 } documents && (action.ReturnCheckedDocuments || fields.Count > 0))
                fields = fields.Union(documents, StringComparer.OrdinalIgnoreCase).ToList();
            var fieldsJson = fields.Count > 0 ? WorkflowJson.Serialize(fields) : null;

            CompleteTask(task, actor, action.Key, null, request.Remarks, request.IdempotencyKey);
            task.ReturnedFieldsJson = fieldsJson;
            await CancelChildTasksAsync(task.Id, cancellationToken);

            run.State.ApplicantReturn = new ApplicantReturnInfo
            {
                NodeId = node.Id,
                UserId = actor.UserId,
                ResubmitTo = action.ResubmitTo,
                Restart = action.ResubmitMode == ResubmitModes.Start,
                PaymentOnly = paymentOnly
            };

            var applicantTask = NewTask(run, node, WfTaskType.Applicant);
            applicantTask.AssignedToId = run.Instance.ApplicantUserId;
            applicantTask.ReturnedFieldsJson = fieldsJson;
            AddTask(run, applicantTask);

            // Hold works like a return; only the status the applicant and officers see differs
            var onHold = action.Kind == ActionKinds.Hold;
            run.Instance.Status = onHold ? WfStatus.OnHold : WfStatus.ReturnedToApplicant;
            run.Instance.CurrentNodeName = onHold ? "On hold" : "Returned to applicant";
            run.State.HostStatusCode = action.StatusCode;
            AddAudit(run, AuditEvents.Action, task, node.Id, node.Id, action.Key, action.Label, request.Remarks);

            await _subjects.SetEditableFieldsAsync(run.Instance.SubjectId, fields, cancellationToken);
        }

        /// <summary>The host's guards (IWorkflowActionGuard) may refuse the action, e.g. while a fee is not settled.</summary>
        private async Task GuardAsync(RunContext run, WorkflowNode node, ActionDefinition action, WorkflowActor actor, CancellationToken cancellationToken)
        {
            if (_guards.Count == 0)
                return;
            var context = new WorkflowActionGuardContext
            {
                InstanceId = run.Instance.Id,
                SubjectId = run.Instance.SubjectId,
                SubjectNumber = run.Instance.SubjectNumber,
                NodeId = node.Id,
                NodeName = node.Name,
                Action = action,
                ActorId = actor.UserId,
                FeeAssessment = node.Type == NodeTypes.Review ? WorkflowJson.ReadParams<ReviewParams>(node.Params).FeeAssessment : null
            };
            foreach (var guard in _guards)
            {
                if (await guard.CheckAsync(context, cancellationToken) is { } refused)
                    throw new WorkflowException(WorkflowErrorCode.Validation, refused);
            }
        }

        public Task<WorkflowResult<ActionOutcomeDto>> ReturnForPaymentAsync(SubjectSignalRequest request, WorkflowActor actor, CancellationToken cancellationToken = default) =>
            RunAsync(async () =>
            {
                var instance = await LoadActiveInstanceAsync(request.SubjectId, cancellationToken);
                var run = await LoadRunAsync(instance, actor, cancellationToken);

                // Already with the applicant, or waiting for the fee after approval (they upload another receipt there)
                var open = await _db.utblWfTasks
                    .Where(t => t.InstanceId == instance.Id && t.ParentTaskId == null
                        && (t.Status == WfTaskStatus.Pending || t.Status == WfTaskStatus.Claimed || t.Status == WfTaskStatus.Waiting))
                    .OrderByDescending(t => t.CreatedOn)
                    .ToListAsync(cancellationToken);
                var task = open.FirstOrDefault(t => t.TaskType == WfTaskType.Official);
                if (task == null || open.Any(t => t.TaskType == WfTaskType.Applicant))
                    return ToOutcome(instance);

                var node = run.Workflow.GetNode(task.NodeId);
                var remarks = string.IsNullOrWhiteSpace(request.Remarks)
                    ? "The bank receipt was not accepted. Upload a valid bank receipt to continue."
                    : request.Remarks.Trim();

                CompleteTask(task, actor, ActionKinds.Hold, null, remarks, null);
                await CancelChildTasksAsync(task.Id, cancellationToken);

                // Comes back to the same step, and to the officer who had pulled it
                run.State.ApplicantReturn = new ApplicantReturnInfo
                {
                    NodeId = node.Id,
                    UserId = task.ClaimedById ?? task.AssignedToId,
                    PaymentOnly = true
                };
                var applicantTask = NewTask(run, node, WfTaskType.Applicant);
                applicantTask.AssignedToId = instance.ApplicantUserId;
                AddTask(run, applicantTask);

                instance.Status = WfStatus.ReturnedToApplicant;
                instance.CurrentNodeName = "Returned to applicant (payment)";
                run.State.HostStatusCode = null;
                AddAudit(run, AuditEvents.Action, task, node.Id, node.Id, ActionKinds.Hold, "Returned for the payment", remarks, WfActorType.System);

                await _subjects.SetEditableFieldsAsync(instance.SubjectId, Array.Empty<string>(), cancellationToken);
                return await FinishAsync(run, cancellationToken);
            });

        private async Task ResubmitAsync(RunContext run, utblWfTask task, WorkflowNode node, ActionDefinition action,
            ExecuteActionRequest request, WorkflowActor actor, CancellationToken cancellationToken)
        {
            var info = run.State.ApplicantReturn
                ?? throw new WorkflowException(WorkflowErrorCode.InvalidState, "This application is not waiting for a resubmission.");

            // Steps that check everything again after a resubmission (changed files lose their checks anyway)
            await ClearDocumentChecksAsync(run, settings => !settings.KeepOnResubmit, cancellationToken);

            if (info.Restart)
            {
                // Follows the workflow from the start, as a fresh submission: no officer is preferred, nothing to return to
                var trigger = run.Workflow.Trigger
                    ?? throw new WorkflowException(WorkflowErrorCode.InvalidState, $"Workflow '{run.Workflow.Code}' has no 'Application Submitted' step.");
                CompleteTask(task, actor, action.Key, trigger.Id, request.Remarks, request.IdempotencyKey);
                run.State.ApplicantReturn = null;
                run.State.ReturnStack.Clear();
                AddAudit(run, AuditEvents.Action, task, node.Id, trigger.Id, action.Key, $"{action.Label} (starts again)", request.Remarks, WfActorType.Applicant);
                await AdvanceAsync(run, trigger.Id, null, cancellationToken);
                return;
            }

            var target = info.ResubmitTo ?? info.NodeId;

            CompleteTask(task, actor, action.Key, target, request.Remarks, request.IdempotencyKey);
            run.State.ApplicantReturn = null;
            AddAudit(run, AuditEvents.Action, task, node.Id, target, action.Key, action.Label, request.Remarks, WfActorType.Applicant);

            // Goes back to the officer who returned it (if still eligible)
            await AdvanceAsync(run, target, info.UserId, cancellationToken);
        }

        private async Task ConsultAsync(RunContext run, utblWfTask task, WorkflowNode node, ActionDefinition action,
            ExecuteActionRequest request, WorkflowActor actor, CancellationToken cancellationToken)
        {
            if (string.IsNullOrEmpty(request.TargetUserId) || request.TargetUserId == actor.UserId)
                throw new WorkflowException(WorkflowErrorCode.Validation, "Select the officer to mark this application to.");

            var rule = new AssignmentRule { Roles = action.AllowedRoles };
            if (!await _directory.CanActAsync(request.TargetUserId, rule, new ZoneRef(), cancellationToken))
                throw new WorkflowException(WorkflowErrorCode.Validation, "The selected officer cannot be marked on this application.");

            // The parent waits and comes back to the same officer
            task.Status = WfTaskStatus.Waiting;
            if (task.AssignedToId == null)
            {
                task.ClaimedById = actor.UserId;
                task.ClaimedOn ??= DateTime.UtcNow;
            }

            var consult = NewTask(run, node, WfTaskType.Consult);
            consult.AssignedToId = request.TargetUserId;
            consult.ParentTaskId = task.Id;
            consult.Remarks = request.Remarks;
            AddTask(run, consult);

            AddAudit(run, AuditEvents.Consulted, task, node.Id, node.Id, action.Key, action.Label, request.Remarks);
        }

        private async Task ReplyAsync(RunContext run, utblWfTask task, WorkflowNode node, ActionDefinition action,
            ExecuteActionRequest request, WorkflowActor actor, CancellationToken cancellationToken)
        {
            CompleteTask(task, actor, action.Key, null, request.Remarks, request.IdempotencyKey);

            if (task.ParentTaskId != null)
            {
                var parent = await _db.utblWfTasks.FirstAsync(t => t.Id == task.ParentTaskId, cancellationToken);
                if (parent.Status == WfTaskStatus.Waiting)
                    parent.Status = parent.ClaimedById != null ? WfTaskStatus.Claimed : WfTaskStatus.Pending;
            }

            AddAudit(run, AuditEvents.ConsultReplied, task, node.Id, node.Id, action.Key, action.Label, request.Remarks);
        }

        private async Task TransferAsync(RunContext run, utblWfTask task, WorkflowNode node, ActionDefinition action,
            ExecuteActionRequest request, WorkflowActor actor, CancellationToken cancellationToken)
        {
            if (string.IsNullOrEmpty(request.TargetUserId) || request.TargetUserId == actor.UserId)
                throw new WorkflowException(WorkflowErrorCode.Validation, "Select the officer to transfer this task to.");

            var (rule, zone) = await TransferRuleAsync(_directory, task, action, cancellationToken);
            if (!await _directory.CanActAsync(request.TargetUserId, rule, zone, cancellationToken))
                throw new WorkflowException(WorkflowErrorCode.Validation, "The selected officer cannot be given this task.");

            task.AssignedToId = request.TargetUserId;
            task.ClaimedById = null;
            task.ClaimedOn = null;
            task.Status = WfTaskStatus.Pending;

            AddAudit(run, AuditEvents.Transferred, task, node.Id, node.Id, action.Key, action.Label, request.Remarks);
            EnqueueTaskCreated(run, task);
        }

        /// <summary>The officer takes the application from the pool; it is theirs until they act on it.</summary>
        private void Pull(RunContext run, utblWfTask task, WorkflowNode node, ActionDefinition action, ExecuteActionRequest request, WorkflowActor actor)
        {
            task.AssignedToId = actor.UserId;
            task.ClaimedById = actor.UserId;
            task.ClaimedOn ??= DateTime.UtcNow;
            task.Status = WfTaskStatus.Claimed;

            run.Instance.Status = WfStatus.InProgress;
            AddAudit(run, AuditEvents.Pulled, task, node.Id, node.Id, action.Key, action.Label, request.Remarks);
        }

        /// <summary>The officer who pulled the application puts it back in the pool for any eligible officer.</summary>
        private void Release(RunContext run, utblWfTask task, WorkflowNode node, ActionDefinition action, ExecuteActionRequest request)
        {
            task.AssignedToId = null;
            task.ClaimedById = null;
            task.ClaimedOn = null;
            task.Status = WfTaskStatus.Pending;

            run.Instance.Status = WfStatus.UnderReview;
            AddAudit(run, AuditEvents.Released, task, node.Id, node.Id, action.Key, action.Label, request.Remarks);
        }

        // ------------------------------------------------------------------ transaction

        private async Task<WorkflowResult<T>> RunAsync<T>(Func<Task<T>> work)
        {
            // Join a transaction the host already opened on this context; otherwise own one
            var ownTransaction = _db.Database.CurrentTransaction == null;
            IDbContextTransaction? transaction = ownTransaction ? await _db.Database.BeginTransactionAsync() : null;

            try
            {
                var data = await work();
                if (transaction != null)
                    await transaction.CommitAsync();
                return WorkflowResult<T>.Ok(data);
            }
            catch (WorkflowException ex)
            {
                await RollbackAsync(transaction);
                return WorkflowResult<T>.Fail(ex.Code, ex.Message);
            }
            catch (DbUpdateConcurrencyException)
            {
                await RollbackAsync(transaction);
                return WorkflowResult<T>.Fail(WorkflowErrorCode.Conflict, "This application was just updated by someone else. Refresh and try again.");
            }
            catch (DbUpdateException ex)
            {
                await RollbackAsync(transaction);
                _logger.LogError(ex, "Workflow change could not be saved");
                return WorkflowResult<T>.Fail(WorkflowErrorCode.Conflict, "The change could not be saved because of a conflicting update. Refresh and try again.");
            }
            catch
            {
                await RollbackAsync(transaction);
                throw;
            }
            finally
            {
                if (transaction != null)
                    await transaction.DisposeAsync();
            }
        }

        private async Task RollbackAsync(IDbContextTransaction? transaction)
        {
            if (transaction != null)
                await transaction.RollbackAsync();
            _db.ChangeTracker.Clear();
        }
    }
}
