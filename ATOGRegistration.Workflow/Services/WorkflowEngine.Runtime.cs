using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using ATOGRegistration.Workflow.Interfaces;
using ATOGRegistration.Workflow.Models.Constants;
using ATOGRegistration.Workflow.Models.Dtos;
using ATOGRegistration.Workflow.Models.Dtos.Adapters;
using ATOGRegistration.Workflow.Models.Dtos.Graph;
using ATOGRegistration.Workflow.Models.Dtos.Notifications;
using ATOGRegistration.Workflow.Models.Dtos.Runtime;
using ATOGRegistration.Workflow.Models.Entities;
using ATOGRegistration.Workflow.Models.Enums;
using ATOGRegistration.Workflow.Services.Directory;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace ATOGRegistration.Workflow.Services
{
    public partial class WorkflowEngine
    {
        private const int MaxAutomaticSteps = 50;

        private static readonly WfTaskStatus[] OpenStatuses = { WfTaskStatus.Pending, WfTaskStatus.Claimed, WfTaskStatus.Waiting };

        /// <summary>Everything about the instance being processed in the current operation.</summary>
        private sealed class RunContext
        {
            public RunContext(utblWfInstance instance, CompiledWorkflow workflow, WorkflowState state, WorkflowActor actor, bool isNew = false)
            {
                Instance = instance;
                Workflow = workflow;
                State = state;
                Actor = actor;
                IsNew = isNew;
                OriginalStatus = instance.Status;
                OriginalStage = instance.CurrentNodeName;
                OriginalApproved = instance.IsApproved;
                OriginalHostStatus = state.HostStatusCode;
                OriginalStatusId = instance.StatusId;
            }

            public utblWfInstance Instance { get; }
            /// <summary>Changes only when "Change jurisdiction" moves the application to another district's workflow.</summary>
            public CompiledWorkflow Workflow { get; set; }
            public WorkflowState State { get; }
            public WorkflowActor Actor { get; }
            public bool IsNew { get; }
            public WfStatus OriginalStatus { get; }
            public string? OriginalStage { get; }
            public bool OriginalApproved { get; }
            public int? OriginalHostStatus { get; }
            public int? OriginalStatusId { get; }
            public WorkflowSubject? Subject { get; set; }

            /// <summary>The application's jurisdiction values (level id ? value id), loaded when needed.</summary>
            public Dictionary<int, long>? Jurisdiction { get; set; }

            /// <summary>A return that sends back the documents marked with a problem (ActionDefinition.ReturnCheckedDocuments).</summary>
            public List<string>? ReturnDocumentFields { get; set; }

            /// <summary>The applicant's posting for conditions (applicant.*), loaded when a condition needs it.</summary>
            public JsonObject? Applicant { get; set; }

            /// <summary>Existing record being moved onto the workflow: no notifications, no approver recorded.</summary>
            public bool IsMigration { get; set; }

            /// <summary>Field updates for the application record, written in FinishAsync (last value per field wins).</summary>
            public List<SubjectFieldValue> FieldValues { get; } = new();

            /// <summary>Action taken in this operation, passed to the host with the status change.</summary>
            public string? ActionKey { get; set; }
            public string? ActionLabel { get; set; }
            public string? Remarks { get; set; }

            /// <summary>Document attached with the action; recorded on the action's history entry.</summary>
            public ActionDocumentRef? Document { get; set; }

            /// <summary>The step's form filled with the action; recorded on the action's history entry.</summary>
            public StageFormEntry? StageForm { get; set; }

            /// <summary>What an action changed (e.g. the jurisdiction, old ? new), saved on its history entry.</summary>
            public List<FieldChange>? Changes { get; set; }

            /// <summary>Events of this operation the workflow's own notifications may be sent on (FinishAsync).</summary>
            public List<RaisedEvent> Events { get; } = new();
        }

        /// <summary>An event (WorkflowEvents) at a step of a workflow, with the label and remarks its notifications use.</summary>
        private sealed record RaisedEvent(CompiledWorkflow Workflow, string Event, string? NodeId, string? Label, string? Remarks, string? PreviousOfficerId);

        // ------------------------------------------------------------------ loading

        private async Task<utblWfTask> LoadOpenTaskAsync(Guid taskId, CancellationToken cancellationToken)
        {
            var task = await _db.utblWfTasks
                .Include(t => t.Instance)
                .FirstOrDefaultAsync(t => t.Id == taskId, cancellationToken)
                ?? throw new WorkflowException(WorkflowErrorCode.NotFound, "Task not found.");

            return task.Status switch
            {
                WfTaskStatus.Pending or WfTaskStatus.Claimed => task,
                WfTaskStatus.Waiting => throw new WorkflowException(WorkflowErrorCode.InvalidState, "This task is waiting for remarks from the officer it was marked to."),
                _ => throw new WorkflowException(WorkflowErrorCode.Conflict, "This task has already been completed.")
            };
        }

        private async Task<utblWfInstance> LoadActiveInstanceAsync(string subjectId, CancellationToken cancellationToken) =>
            await _db.utblWfInstances.FirstOrDefaultAsync(i => i.SubjectId == subjectId && i.CompletedOn == null, cancellationToken)
            ?? throw new WorkflowException(WorkflowErrorCode.NotFound, "No active workflow exists for this application.");

        private async Task<(RunContext Run, utblWfTask Task)> LoadOpenSubjectTaskAsync(string subjectId, WfTaskType taskType, WorkflowActor actor, CancellationToken cancellationToken)
        {
            var instance = await LoadActiveInstanceAsync(subjectId, cancellationToken);
            var task = await _db.utblWfTasks
                .Where(t => t.InstanceId == instance.Id && t.TaskType == taskType
                    && (t.Status == WfTaskStatus.Pending || t.Status == WfTaskStatus.Claimed))
                .FirstOrDefaultAsync(cancellationToken)
                ?? throw new WorkflowException(WorkflowErrorCode.InvalidState, taskType == WfTaskType.Generate
                    ? "This application is not waiting for certificate/licence generation."
                    : "This application is not waiting for that.");

            return (await LoadRunAsync(instance, actor, cancellationToken), task);
        }

        private async Task<RunContext> LoadRunAsync(utblWfInstance instance, WorkflowActor actor, CancellationToken cancellationToken)
        {
            var workflow = await _definitions.GetAsync(instance.DefinitionId, cancellationToken);
            var state = WorkflowJson.Deserialize<WorkflowState>(instance.StateJson) ?? new WorkflowState();
            return new RunContext(instance, workflow, state, actor);
        }

        private IReadOnlyList<ActionDefinition> GetTaskActions(utblWfTask task, WorkflowNode node) =>
            new WorkflowActionCatalog(_handlers).GetTaskActions(task, node);

        private static List<StepOptionDto> GetChooseStepTargets(RunContext run, WorkflowNode node, ActionDefinition action) =>
            WorkflowActionCatalog.GetChooseStepTargets(run.Workflow, run.State, node, action);

        // ------------------------------------------------------------------ authorization

        private async Task AuthorizeAsync(utblWfTask task, RunContext run, WorkflowActor actor, CancellationToken cancellationToken)
        {
            if (string.IsNullOrEmpty(actor.UserId))
                throw new WorkflowException(WorkflowErrorCode.Forbidden, "You must be signed in to act on this application.");

            if (task.TaskType is WfTaskType.Applicant or WfTaskType.External or WfTaskType.Consult)
            {
                if (task.AssignedToId != actor.UserId)
                    throw new WorkflowException(WorkflowErrorCode.Forbidden, "This task is not assigned to you.");
                return;
            }

            if (task.AssignedToId != null)
            {
                if (task.AssignedToId != actor.UserId)
                    throw new WorkflowException(WorkflowErrorCode.Forbidden, "This task is assigned to another officer.");
                return;
            }

            if (task.ClaimedById != null)
            {
                if (task.ClaimedById != actor.UserId)
                    throw new WorkflowException(WorkflowErrorCode.Forbidden, "This task has been claimed by another officer.");
                return;
            }

            if (!await _directory.CanActAsync(actor.UserId, RuleFromTask(task), ZoneFromTask(task), cancellationToken))
                throw new WorkflowException(WorkflowErrorCode.Forbidden, "You are not eligible to act on this application at this step.");

            // Acting on a pool task claims it implicitly
            task.ClaimedById = actor.UserId;
            task.ClaimedOn = DateTime.UtcNow;
        }

        internal static AssignmentRule RuleFromTask(utblWfTask task) => new()
        {
            Roles = SplitRoles(task.AssignedRoles),
            PermissionKey = task.AssignedPermission,
            ZoneLevel = task.ZoneLevel,
            JurisdictionLevelId = task.JurisdictionLevelId,
            OrgUnitIds = SplitIds(task.AssignedOrgUnits),
            DesignationIds = SplitIds(task.AssignedDesignations)
        };

        /// <summary>
        /// Who a transfer action may hand the task to: by default the officers eligible for this step; otherwise the
        /// action's own roles / permission (covering the application at its jurisdiction level) or one user.
        /// </summary>
        internal static async Task<(AssignmentRule Rule, ZoneRef Zone)> TransferRuleAsync(PostingAwareDirectory directory, utblWfTask task, ActionDefinition action,
            CancellationToken cancellationToken)
        {
            var to = action.TransferTo;
            return to?.By switch
            {
                TransferTargets.Role or TransferTargets.Permission => (await directory.Jurisdictions.AtLevelAsync(new AssignmentRule
                {
                    Roles = to.Roles,
                    PermissionKey = to.By == TransferTargets.Permission ? to.Permission : null,
                    ZoneLevel = to.ZoneLevel
                }, to.JurisdictionLevel, cancellationToken), await WorkflowReassign.ZoneAsync(directory, task, cancellationToken)),
                TransferTargets.User => (new AssignmentRule { UserId = to.UserId }, new ZoneRef()),
                _ => (RuleFromTask(task), ZoneFromTask(task))
            };
        }

        internal static string? JoinIds(IReadOnlyCollection<int> ids) =>
            ids.Count == 0 ? null : "|" + string.Join("|", ids) + "|";

        internal static IReadOnlyList<int> SplitIds(string? ids) =>
            string.IsNullOrEmpty(ids)
                ? Array.Empty<int>()
                : ids.Split('|', StringSplitOptions.RemoveEmptyEntries).Select(x => int.TryParse(x, out var id) ? id : 0).Where(id => id > 0).ToList();

        internal static ZoneRef ZoneFromTask(utblWfTask task) => new()
        {
            DistrictID = task.DistrictID,
            BlockID = task.BlockID,
            GPUID = task.GPUID,
            Values = task.JurisdictionLevelId is > 0 && task.JurisdictionValueId != null
                ? new Dictionary<int, long> { [task.JurisdictionLevelId.Value] = task.JurisdictionValueId.Value }
                : new Dictionary<int, long>()
        };

        internal static ZoneRef ZoneFromInstance(utblWfInstance instance) => new()
        {
            DistrictID = instance.DistrictID,
            BlockID = instance.BlockID,
            GPUID = instance.GPUID
        };

        /// <summary>Sets the jurisdiction of an instance (and nothing else).</summary>
        internal static void SetZone(utblWfInstance instance, ZoneRef zone)
        {
            instance.DistrictID = zone.DistrictID;
            instance.BlockID = zone.BlockID;
            instance.GPUID = zone.GPUID;
        }

        internal static string? JoinRoles(IReadOnlyCollection<string> roles) =>
            roles.Count == 0 ? null : "|" + string.Join("|", roles) + "|";

        internal static IReadOnlyList<string> SplitRoles(string? roles) =>
            string.IsNullOrEmpty(roles) ? Array.Empty<string>() : roles.Split('|', StringSplitOptions.RemoveEmptyEntries);

        // ------------------------------------------------------------------ advancing

        private async Task AdvanceAsync(RunContext run, string nodeId, string? preferredAssigneeId, CancellationToken cancellationToken)
        {
            for (var step = 0; step < MaxAutomaticSteps; step++)
            {
                var node = run.Workflow.GetNode(nodeId);
                var handler = _handlers.Get(node.Type);

                run.Instance.CurrentNodeId = node.Id;
                run.Instance.CurrentNodeName = node.Name;
                if (IsOfficerStep(node) && !run.State.Visited.Contains(node.Id))
                    run.State.Visited.Add(node.Id);
                // Buttons taken here on an earlier visit count no more (actions.<key>)
                foreach (var key in run.State.TakenActions.Where(t => t.Value.NodeId == node.Id).Select(t => t.Key).ToList())
                    run.State.TakenActions.Remove(key);

                var result = await handler.EnterAsync(new NodeExecutionContext(this, run, node, preferredAssigneeId, cancellationToken));

                switch (result.Kind)
                {
                    case NodeResultKind.Wait:
                        run.Instance.Status = result.Status;
                        run.State.HostStatusCode = HostStatusOf(node);
                        return;

                    case NodeResultKind.End:
                        if (result.Status is WfStatus.Approved or WfStatus.Completed)
                            MarkApproved(run, run.Actor);
                        await QueueFieldsAsync(run, WorkflowJson.ReadParams<EndParams>(node.Params).SetFields, cancellationToken);
                        await CancelOpenTasksAsync(run.Instance.Id, cancellationToken);
                        run.Instance.Status = result.Status;
                        run.Instance.CompletedOn = DateTime.UtcNow;
                        run.State.ApplicantReturn = null;
                        run.State.HostStatusCode = HostStatusOf(node);
                        AddAudit(run, AuditEvents.Completed, null, node.Id, null, null, node.Name, null, WfActorType.System);
                        await RunSideEffectsAsync(run, node.Id, OutputKeys.Finished, cancellationToken);
                        return;

                    default:
                        nodeId = run.Workflow.FindTarget(node.Id, result.Output!)
                            ?? throw new WorkflowException(WorkflowErrorCode.InvalidState, $"Step '{node.Name}' has no connection for output '{result.Output}'.");
                        // A Condition only routes, and Notify / Update Fields only run on the way: the officer picked for
                        // the next step, or who returned a resubmission, is still preferred (used only if eligible there)
                        if (node.Type is not (NodeTypes.Condition or NodeTypes.Notify or NodeTypes.UpdateFields))
                            preferredAssigneeId = null;
                        break;
                }
            }

            throw new WorkflowException(WorkflowErrorCode.InvalidState, "The workflow ran too many automatic steps without waiting for anyone. Check the workflow for loops.");
        }

        /// <summary>
        /// Runs the Notify / Update Fields steps an optional output leads to ("also do" arrows from actions that are
        /// not wired, and the "finished" arrow of an End). The application stays where the action put it.
        /// </summary>
        private async Task RunSideEffectsAsync(RunContext run, string nodeId, string output, CancellationToken cancellationToken)
        {
            var nextId = run.Workflow.FindTarget(nodeId, output);
            for (var step = 0; nextId != null && step < MaxAutomaticSteps; step++)
            {
                var node = run.Workflow.GetNode(nextId);
                if (node.Type is not (NodeTypes.Notify or NodeTypes.UpdateFields))
                    return; // the validator refuses this; never move the application from here

                var result = await _handlers.Get(node.Type).EnterAsync(new NodeExecutionContext(this, run, node, null, cancellationToken));
                nextId = result.Kind == NodeResultKind.Continue ? run.Workflow.FindTarget(node.Id, result.Output!) : null;
            }
        }

        /// <summary>Records an event for the workflow's own notifications (sent when the operation finishes).</summary>
        private static void RaiseEvent(RunContext run, string? eventKey, string? nodeId, string? label, string? remarks, string? previousOfficerId = null)
        {
            if (eventKey != null)
                run.Events.Add(new RaisedEvent(run.Workflow, eventKey, nodeId, label, remarks, previousOfficerId));
        }

        /// <summary>
        /// The workflow's notifications on the events of this operation (WorkflowGraph.Notifications): each message is
        /// sent like a Notify step's, with the event's label and remarks.
        /// </summary>
        private async Task SendEventNotificationsAsync(RunContext run, CancellationToken cancellationToken)
        {
            if (run.Events.Count == 0)
                return;

            var handler = _handlers.Get(NodeTypes.Notify);
            foreach (var raised in run.Events)
            {
                // The rules of the workflow it happened in (a jurisdiction change may move it to another district's)
                foreach (var rule in raised.Workflow.Graph.Notifications.Where(r => !r.Disabled && r.Messages.Count > 0
                    && r.Events.Contains(raised.Event, StringComparer.OrdinalIgnoreCase)
                    && (r.NodeIds.Count == 0 || (raised.NodeId != null && r.NodeIds.Contains(raised.NodeId)))))
                {
                    var node = new WorkflowNode
                    {
                        Id = raised.NodeId ?? string.Empty,
                        Type = NodeTypes.Notify,
                        Name = string.IsNullOrWhiteSpace(rule.Name) ? "Workflow notification" : rule.Name,
                        Params = JsonSerializer.SerializeToElement(NotifyParams.Of(rule.Messages), WorkflowJson.Options)
                    };
                    await handler.EnterAsync(new NodeExecutionContext(this, run, node, null, cancellationToken)
                    {
                        EventLabel = raised.Label,
                        EventRemarks = raised.Remarks,
                        PreviousOfficerId = raised.PreviousOfficerId
                    });
                }
            }
            run.Events.Clear();
        }

        /// <summary>
        /// Moving to a step already on the return stack truncates the stack there and returns that step's officer
        /// (so returns go back to the same person). Moving elsewhere from an officer step pushes that step.
        /// </summary>
        internal static string? UpdateReturnStack(WorkflowState state, WorkflowNode fromNode, string? actorId, string targetNodeId)
        {
            if (targetNodeId == fromNode.Id)
                return actorId;

            var index = state.ReturnStack.FindLastIndex(e => e.NodeId == targetNodeId);
            if (index >= 0)
            {
                var preferred = state.ReturnStack[index].UserId;
                state.ReturnStack.RemoveRange(index, state.ReturnStack.Count - index);
                return preferred;
            }

            if (IsOfficerStep(fromNode))
                state.ReturnStack.Add(new ReturnStackEntry { NodeId = fromNode.Id, UserId = actorId });

            return null;
        }

        private static int? HostStatusOf(WorkflowNode node) =>
            WorkflowJson.ReadParams<HostStatusParams>(node.Params).StatusCode;

        private static bool IsOfficerStep(WorkflowNode node) =>
            node.Type is NodeTypes.Review or NodeTypes.GenerateDocument;

        private static void MarkApproved(RunContext run, WorkflowActor actor)
        {
            if (run.Instance.IsApproved)
                return;

            run.Instance.IsApproved = true;
            run.Instance.ApprovedOn = DateTime.UtcNow;
            run.Instance.ApprovedById = run.IsMigration ? null : actor.UserId;
        }

        // ------------------------------------------------------------------ tasks

        private utblWfTask NewTask(RunContext run, WorkflowNode node, WfTaskType type) => new()
        {
            InstanceId = run.Instance.Id,
            NodeId = node.Id,
            NodeName = node.Name,
            TaskType = type,
            Status = WfTaskStatus.Pending,
            DistrictID = run.Instance.DistrictID,
            BlockID = run.Instance.BlockID,
            GPUID = run.Instance.GPUID,
            CreatedOn = DateTime.UtcNow
        };

        private void AddTask(RunContext run, utblWfTask task)
        {
            _db.utblWfTasks.Add(task);
            EnqueueTaskCreated(run, task);
        }

        private async Task<utblWfTask> CreateTaskAsync(RunContext run, WorkflowNode node, TaskSpec spec, string? preferredAssigneeId, CancellationToken cancellationToken)
        {
            var task = NewTask(run, node, spec.TaskType);
            task.ReturnedFieldsJson = spec.ReturnedFieldsJson;
            task.IsTimer = spec.IsTimer;
            task.ElapsesOn = spec.ElapsesOn;
            if (spec.SlaHours is > 0)
                task.DueOn = task.CreatedOn.AddHours(spec.SlaHours.Value);

            if (spec.TaskType is WfTaskType.Applicant or WfTaskType.External)
            {
                // An external event the applicant does not act on (e.g. an inspection report) is waited for by nobody
                task.AssignedToId = spec.TaskType == WfTaskType.Applicant || spec.AssignToApplicant ? run.Instance.ApplicantUserId : null;
                AddTask(run, task);
                return task;
            }

            await AssignAsync(run, node, task, spec.Assign ?? new AssignmentParams(), preferredAssigneeId, cancellationToken);
            AddTask(run, task);
            return task;
        }

        /// <summary>Sets who may act on an officer task from the step's assignment, and the assignee when it picks one.</summary>
        private async Task AssignAsync(RunContext run, WorkflowNode node, utblWfTask task, AssignmentParams assign, string? preferredAssigneeId, CancellationToken cancellationToken)
        {
            // Department / section and designation, resolved for this application (e.g. the applicant's own section)
            var units = await _directory.Postings.ResolveUnitsAsync(assign, run.Instance.ApplicantUserId, cancellationToken);
            if (units == null)
            {
                AddAudit(run, AuditEvents.NoEligibleAssignee, task, node.Id, node.Id, null,
                    assign.OrgUnitFrom is OrgUnitSources.Applicant or OrgUnitSources.ApplicantParent
                        ? "The applicant has no department / section in the Organisation screen, so any officer with the role and jurisdiction can act."
                        : "The step's departments / sections no longer exist, so any officer with the role and jurisdiction can act.",
                    null, WfActorType.System);
                units = Array.Empty<int>();
            }

            var rule = new AssignmentRule
            {
                Roles = assign.Roles,
                PermissionKey = string.IsNullOrWhiteSpace(assign.Permission) ? null : assign.Permission,
                ZoneLevel = assign.ZoneLevel,
                OrgUnitIds = units,
                DesignationIds = assign.DesignationIds.Distinct().ToList()
            };
            task.AssignedRoles = JoinRoles(assign.Roles);
            task.AssignedPermission = rule.PermissionKey;
            task.ZoneLevel = assign.ZoneLevel;
            task.AssignedOrgUnits = JoinIds(rule.OrgUnitIds);
            task.AssignedDesignations = JoinIds(rule.DesignationIds);

            // The step's jurisdiction level and the application's value of it (with the values above it, for coverage)
            var levelId = await _directory.Jurisdictions.LevelIdAsync(assign.JurisdictionLevel, assign.ZoneLevel, cancellationToken);
            if (levelId is > 0 && !await _directory.Jurisdictions.UsesMappingsAsync(levelId.Value, cancellationToken))
                levelId = null; // an existing level with no values yet: the earlier zone checks
            rule.JurisdictionLevelId = levelId;
            task.JurisdictionLevelId = levelId;
            task.JurisdictionValueId = levelId is > 0 && (await JurisdictionAsync(run, cancellationToken)).TryGetValue(levelId.Value, out var valueId) ? valueId : null;
            task.JurisdictionPath = await _directory.Jurisdictions.PathAsync(task.JurisdictionValueId, cancellationToken);
            if (levelId != null && task.JurisdictionValueId == null)
                AddAudit(run, AuditEvents.NoEligibleAssignee, task, node.Id, node.Id, null,
                    levelId < 0
                        ? $"The step's jurisdiction level \"{assign.JurisdictionLevel}\" does not exist: only officers mapped to the whole state can act."
                        : "The application has no value for the step's jurisdiction level: only officers mapped to the whole state can act.",
                    null, WfActorType.System);
            var zone = ZoneFromTask(task);

            var assignee = assign.By switch
            {
                AssignBy.User => assign.UserId,
                AssignBy.PreviousActor => await GetLastOfficerAsync(run, assign.NodeId, cancellationToken),
                _ => null
            };

            if (assignee == null && preferredAssigneeId != null
                && await _directory.CanActAsync(preferredAssigneeId, rule, zone, cancellationToken))
            {
                assignee = preferredAssigneeId;
            }

            if (assignee == null && assign.Strategy == AssignStrategies.Direct)
                assignee = await PickAssigneeAsync(run, rule, zone, assign.Pick, node.Id, cancellationToken);

            if (assignee == null && (await _directory.FindEligibleUsersAsync(rule, zone, cancellationToken)).Count == 0)
            {
                AddAudit(run, AuditEvents.NoEligibleAssignee, task, node.Id, node.Id, null,
                    "No officer is currently eligible for this step; the task is waiting in the pool.", null, WfActorType.System);
            }

            task.AssignedToId = assignee;
        }

        private async Task<string> GetLastOfficerAsync(RunContext run, string? nodeId, CancellationToken cancellationToken)
        {
            var userId = await _db.utblWfTasks
                .Where(t => t.InstanceId == run.Instance.Id && t.NodeId == nodeId
                    && t.Status == WfTaskStatus.Completed && t.CompletedById != null
                    && (t.TaskType == WfTaskType.Official || t.TaskType == WfTaskType.Generate))
                .OrderByDescending(t => t.CompletedOn)
                .Select(t => t.CompletedById)
                .FirstOrDefaultAsync(cancellationToken);

            return userId ?? throw new WorkflowException(WorkflowErrorCode.InvalidState,
                $"No officer has worked on step '{run.Workflow.FindNode(nodeId)?.Name ?? nodeId}' yet, so it cannot be assigned to the previous officer.");
        }

        private async Task<string?> PickAssigneeAsync(RunContext run, AssignmentRule rule, ZoneRef zone, string pick, string nodeId, CancellationToken cancellationToken)
        {
            var eligible = await _directory.FindEligibleUsersAsync(rule, zone, cancellationToken);
            if (eligible.Count == 0)
                return null;

            var ids = eligible.Select(u => u.UserId).ToList();

            if (pick == AssignStrategies.RoundRobin)
            {
                var lastAssigned = await _db.utblWfTasks
                    .Where(t => t.NodeId == nodeId && t.Instance.ServiceId == run.Instance.ServiceId
                        && t.AssignedToId != null && ids.Contains(t.AssignedToId))
                    .GroupBy(t => t.AssignedToId!)
                    .Select(g => new { UserId = g.Key, Last = g.Max(t => t.CreatedOn) })
                    .ToDictionaryAsync(x => x.UserId, x => x.Last, cancellationToken);

                return ids.OrderBy(id => lastAssigned.GetValueOrDefault(id, DateTime.MinValue)).First();
            }

            var openCounts = await _db.utblWfTasks
                .Where(t => OpenStatuses.Contains(t.Status) && t.AssignedToId != null && ids.Contains(t.AssignedToId))
                .GroupBy(t => t.AssignedToId!)
                .Select(g => new { UserId = g.Key, Count = g.Count() })
                .ToDictionaryAsync(x => x.UserId, x => x.Count, cancellationToken);

            return ids.OrderBy(id => openCounts.GetValueOrDefault(id)).First();
        }

        private static void CompleteTask(utblWfTask task, WorkflowActor actor, string actionKey, string? targetNodeId,
            string? remarks, string? idempotencyKey, string? externalRef = null)
        {
            task.Status = WfTaskStatus.Completed;
            task.CompletedById = actor.UserId;
            task.CompletedOn = DateTime.UtcNow;
            task.ActionKey = actionKey;
            task.TargetNodeId = targetNodeId;
            task.Remarks = remarks;
            task.IdempotencyKey = string.IsNullOrWhiteSpace(idempotencyKey) ? null : idempotencyKey;
            task.ExternalRef = externalRef;
        }

        private async Task CancelChildTasksAsync(Guid parentTaskId, CancellationToken cancellationToken)
        {
            var children = await _db.utblWfTasks
                .Where(t => t.ParentTaskId == parentTaskId && OpenStatuses.Contains(t.Status))
                .ToListAsync(cancellationToken);
            foreach (var child in children)
                CancelTask(child);
        }

        private async Task CancelOpenTasksAsync(Guid instanceId, CancellationToken cancellationToken)
        {
            var open = await _db.utblWfTasks
                .Where(t => t.InstanceId == instanceId && OpenStatuses.Contains(t.Status))
                .ToListAsync(cancellationToken);
            foreach (var task in open)
                CancelTask(task);
        }

        private static void CancelTask(utblWfTask task)
        {
            task.Status = WfTaskStatus.Cancelled;
            task.CompletedOn = DateTime.UtcNow;
        }

        // ------------------------------------------------------------------ audit / outbox / finish

        private void AddAudit(RunContext run, string eventType, utblWfTask? task, string? fromNodeId, string? toNodeId,
            string? actionKey = null, string? actionLabel = null, string? remarks = null, WfActorType actorType = WfActorType.Official)
        {
            // The attached document and step form go on the action's own entry (not on the steps it leads to)
            string? dataJson = null;
            if ((run.Document != null || run.StageForm != null || run.Changes != null) && actionKey != null && actionKey == run.ActionKey)
            {
                dataJson = WorkflowJson.Serialize(new AuditDataDto { Document = run.Document, StageForm = run.StageForm, Changes = run.Changes });
                run.Document = null;
                run.StageForm = null;
                run.Changes = null;
            }

            _db.utblWfAuditLogs.Add(new utblWfAuditLog
            {
                InstanceId = run.Instance.Id,
                TaskId = task?.Id,
                EventType = eventType,
                FromNodeId = fromNodeId,
                ToNodeId = toNodeId,
                ActionKey = actionKey,
                ActionLabel = actionLabel,
                ActorId = actorType == WfActorType.System ? null : run.Actor.UserId,
                ActorName = actorType == WfActorType.System ? "System" : run.Actor.DisplayName,
                ActorType = actorType,
                Remarks = remarks,
                IPAddress = run.Actor.IPAddress,
                DataJson = dataJson,
                PerformedOn = DateTime.UtcNow
            });
        }

        /// <summary>
        /// The document of an action as configured: dropped when the action has none, required when it must have one.
        /// Only a site-relative path is accepted (the host stored the file and checked it exists).
        /// </summary>
        private static ActionDocumentRef? CheckDocument(ActionDocumentParams? config, string actionLabel, ActionDocumentRef? document)
        {
            var mode = WorkflowActionCatalog.DocumentMode(config);
            if (mode == FieldModes.Hidden)
                return null;

            if (document == null || string.IsNullOrWhiteSpace(document.Path))
            {
                if (mode == FieldModes.Required)
                    throw new WorkflowException(WorkflowErrorCode.Validation,
                        $"Attach the {(string.IsNullOrWhiteSpace(config!.Label) ? "document" : config.Label)} for '{actionLabel}'.");
                return null;
            }

            var path = document.Path.Trim();
            if (!path.StartsWith('/') || path.StartsWith("//") || path.Contains("..") || path.Contains("://") || path.Length > 500)
                throw new WorkflowException(WorkflowErrorCode.Validation, "The attached document is not valid.");

            var name = string.IsNullOrWhiteSpace(document.FileName) ? Path.GetFileName(path) : document.FileName.Trim();
            return new ActionDocumentRef { Path = path, FileName = name.Length > 255 ? name[..255] : name };
        }

        /// <summary>
        /// The form must be a report form; hosts may also map it to the roles that fill it (the officer acting must hold
        /// one), so it cannot be filled, or an action needing it taken, by anyone else.
        /// </summary>
        private async Task AuthorizeStageFormAsync(WorkflowNode node, ActionDefinition action, WorkflowActor actor, CancellationToken cancellationToken)
        {
            var form = WorkflowActionCatalog.FormOf(node, action);
            if (form == null || string.IsNullOrEmpty(actor.UserId))
                return;

            var title = string.IsNullOrWhiteSpace(form.Value.Title) ? "report form" : form.Value.Title;
            var roles = await _forms.GetStageFormRolesAsync(form.Value.FormId, cancellationToken);
            if (roles == null)
                throw new WorkflowException(WorkflowErrorCode.InvalidState, $"The {title} of '{action.Label}' is not set up as a report form. Ask an administrator.");
            if (roles.Count == 0)
                return;

            var mine = (await _directory.GetUserAccessAsync(actor.UserId, cancellationToken)).Roles;
            if (!roles.Any(r => mine.Contains(r, StringComparer.OrdinalIgnoreCase)))
                throw new WorkflowException(WorkflowErrorCode.Forbidden,
                    $"You are not mapped to fill the {title} (it is filled by {string.Join(", ", roles)}), so you cannot take '{action.Label}'.");
        }

        /// <summary>Largest step form answers kept in the history (files are stored by the host, not inline).</summary>
        private const int MaxStageFormChars = 200_000;

        /// <summary>
        /// The answers of the form the action asks for (its own, or the step's): dropped when not asked, required (at least
        /// one answer) when the action needs them. Must be a JSON object without inline files.
        /// </summary>
        private static StageFormEntry? CheckStageForm(WorkflowNode node, ActionDefinition action, string? dataJson)
        {
            var mode = WorkflowActionCatalog.StageFormMode(node, action);
            var form = WorkflowActionCatalog.FormOf(node, action);
            if (mode == FieldModes.Hidden || form == null)
                return null;

            var hasAnswers = false;
            if (!string.IsNullOrWhiteSpace(dataJson))
            {
                if (dataJson.Length > MaxStageFormChars || dataJson.Contains(";base64,", StringComparison.OrdinalIgnoreCase))
                    throw new WorkflowException(WorkflowErrorCode.Validation, "The form is too large, or its files were not uploaded.");
                try
                {
                    using var parsed = JsonDocument.Parse(dataJson);
                    if (parsed.RootElement.ValueKind != JsonValueKind.Object)
                        throw new WorkflowException(WorkflowErrorCode.Validation, "The form answers are not valid.");
                    hasAnswers = parsed.RootElement.EnumerateObject().Any();
                }
                catch (JsonException)
                {
                    throw new WorkflowException(WorkflowErrorCode.Validation, "The form answers are not valid.");
                }
            }

            if (!hasAnswers)
            {
                if (mode == FieldModes.Required)
                    throw new WorkflowException(WorkflowErrorCode.Validation,
                        $"Fill in the {(string.IsNullOrWhiteSpace(form.Value.Title) ? "form" : form.Value.Title)} for '{action.Label}'.");
                return null;
            }

            return new StageFormEntry { FormId = form.Value.FormId, Title = form.Value.Title, DataJson = dataJson! };
        }

        private static WfActorType ActorTypeFor(RunContext run, WorkflowActor actor) =>
            actor.UserId == null ? WfActorType.System
            : actor.UserId == run.Instance.ApplicantUserId ? WfActorType.Applicant
            : WfActorType.Official;

        private void EnqueueOutbox(RunContext run, string eventType, object payload)
        {
            _db.utblWfOutbox.Add(new utblWfOutbox
            {
                InstanceId = run.Instance.Id,
                EventType = eventType,
                PayloadJson = WorkflowJson.Serialize(payload),
                NextAttemptOn = DateTime.UtcNow,
                CreatedOn = DateTime.UtcNow
            });
        }

        private void EnqueueActionTaken(RunContext run, utblWfTask task, WorkflowNode node, ActionDefinition action, string? remarks)
        {
            if (run.IsMigration)
                return;

            var review = node.Type == NodeTypes.Review ? WorkflowJson.ReadParams<ReviewParams>(node.Params) : null;
            EnqueueOutbox(run, OutboxEvents.ActionTaken, new ActionTakenPayload
            {
                InstanceId = run.Instance.Id,
                TaskId = task.Id,
                SubjectId = run.Instance.SubjectId,
                SubjectNumber = run.Instance.SubjectNumber,
                WorkflowCode = run.Workflow.Code,
                WorkflowVersion = run.Workflow.Version,
                NodeId = node.Id,
                NodeName = node.Name,
                ActionKey = action.Key,
                ActionLabel = action.Label,
                ActionKind = action.Kind,
                Rejects = WorkflowActionCatalog.Rejects(run.Workflow, node.Id, action),
                VerifiesOfflinePayments = review?.VerifiesOfflinePayments == true,
                OfflinePaymentPurpose = string.IsNullOrWhiteSpace(review?.OfflinePaymentPurpose) ? null : review.OfflinePaymentPurpose.Trim(),
                // Only as the button is set: receipts are otherwise verified with "Verify BR"
                ReceiptOutcome = action.ReceiptOutcome,
                ActorId = run.Actor.UserId,
                ActorName = run.Actor.DisplayName,
                Remarks = remarks,
                TakenOn = DateTime.UtcNow
            });
        }

        /// <summary>
        /// An after-end action taken (on the End step the application finished on): reported like a step's button, so
        /// a licence or document issued "when a workflow button is taken" follows its key. No task; no receipts.
        /// </summary>
        private void EnqueueEndActionTaken(RunContext run, EndActionDefinition action, string? remarks)
        {
            if (run.IsMigration)
                return;

            var nodeId = run.Instance.CurrentNodeId ?? string.Empty;
            EnqueueOutbox(run, OutboxEvents.ActionTaken, new ActionTakenPayload
            {
                InstanceId = run.Instance.Id,
                SubjectId = run.Instance.SubjectId,
                SubjectNumber = run.Instance.SubjectNumber,
                WorkflowCode = run.Workflow.Code,
                WorkflowVersion = run.Workflow.Version,
                NodeId = nodeId,
                NodeName = run.Workflow.FindNode(nodeId)?.Name,
                ActionKey = action.Key,
                ActionLabel = action.Label,
                ActionKind = ActionKinds.EndAction,
                ActorId = run.Actor.UserId,
                ActorName = run.Actor.DisplayName,
                Remarks = remarks,
                TakenOn = DateTime.UtcNow
            });
        }

        private void EnqueueTaskCreated(RunContext run, utblWfTask task)
        {
            if (run.IsMigration)
                return;

            EnqueueOutbox(run, OutboxEvents.TaskCreated, new TaskEventPayload
            {
                TaskId = task.Id,
                InstanceId = run.Instance.Id,
                SubjectId = run.Instance.SubjectId,
                SubjectNumber = run.Instance.SubjectNumber,
                NodeName = task.NodeName,
                TaskType = task.TaskType,
                AssignedToId = task.AssignedToId,
                Roles = SplitRoles(task.AssignedRoles).ToList(),
                Permission = task.AssignedPermission,
                ZoneLevel = task.ZoneLevel,
                DistrictID = task.DistrictID,
                BlockID = task.BlockID,
                GPUID = task.GPUID,
                JurisdictionLevelId = task.JurisdictionLevelId,
                JurisdictionValueId = task.JurisdictionValueId,
                OrgUnitIds = SplitIds(task.AssignedOrgUnits).ToList(),
                DesignationIds = SplitIds(task.AssignedDesignations).ToList(),
                DueOn = task.DueOn,
                Remarks = task.Remarks
            });
        }

        private async Task<ActionOutcomeDto> FinishAsync(RunContext run, CancellationToken cancellationToken)
        {
            var instance = run.Instance;
            instance.StateJson = WorkflowJson.Serialize(run.State);
            instance.LastActionOn = DateTime.UtcNow;

            var shown = await _statuses.ResolveAsync(instance.Status, run.State.HostStatusCode, instance.ServiceId, cancellationToken);
            instance.StatusId = shown.Id;

            var statusChanged = run.IsNew
                || instance.Status != run.OriginalStatus
                || instance.CurrentNodeName != run.OriginalStage
                || instance.IsApproved != run.OriginalApproved
                || run.State.HostStatusCode != run.OriginalHostStatus
                || instance.StatusId != run.OriginalStatusId;

            var change = new WorkflowStatusChange
            {
                SubjectId = instance.SubjectId,
                InstanceId = instance.Id,
                Status = instance.Status,
                StageName = instance.CurrentNodeName,
                IsApproved = instance.IsApproved,
                ActorId = run.Actor.UserId,
                ActionKey = run.ActionKey,
                Remarks = run.Remarks,
                IsMigration = run.IsMigration,
                HostStatusCode = run.State.HostStatusCode,
                StatusId = shown.Id,
                StatusName = shown.Name,
                StatusColor = shown.Color
            };

            if (!run.IsMigration)
                await SendEventNotificationsAsync(run, cancellationToken);
            if (statusChanged && !run.IsMigration)
                EnqueueOutbox(run, OutboxEvents.StatusChanged, change);
            await CancelLaterAppointmentsAsync(run, cancellationToken);

            await _db.SaveChangesAsync(cancellationToken);

            if (statusChanged)
                await _subjects.OnStatusChangedAsync(change, _db.Database.CurrentTransaction?.GetDbTransaction(), cancellationToken);

            // Field updates of steps/actions; migration only re-states where a record is, so it sets nothing
            // ("data.<question>" = an answer of the application's form, otherwise a column of the application record)
            if (run.FieldValues.Count > 0 && !run.IsMigration)
            {
                var transaction = _db.Database.CurrentTransaction?.GetDbTransaction();
                var answers = run.FieldValues
                    .Where(f => IsFormAnswer(f.Field))
                    .Select(f => new SubjectFieldValue { Field = f.Field[DataPrefix.Length..], Value = f.Value })
                    .ToList();
                var columns = run.FieldValues.Where(f => !IsFormAnswer(f.Field)).ToList();

                if (columns.Count > 0)
                {
                    if (_subjectFields == null)
                        throw new WorkflowException(WorkflowErrorCode.InvalidState,
                            "This workflow sets application fields, but this web application does not allow it (no IWorkflowSubjectFields).");
                    await _subjectFields.ApplyAsync(instance.SubjectId, columns, transaction, cancellationToken);
                }
                if (answers.Count > 0)
                {
                    if (_subjectAnswers == null)
                        throw new WorkflowException(WorkflowErrorCode.InvalidState,
                            "This workflow sets form answers, but this web application does not allow it (no IWorkflowSubjectAnswers).");
                    await _subjectAnswers.ApplyAnswersAsync(instance.SubjectId, answers, run.Actor, transaction, cancellationToken);
                }
            }

            return ToOutcome(instance);
        }

        /// <summary>Resolves field updates (dates, form answers, actor…) now and queues them for FinishAsync.</summary>
        private async Task QueueFieldsAsync(RunContext run, IEnumerable<FieldUpdate> updates, CancellationToken cancellationToken)
        {
            foreach (var update in updates.Where(u => !string.IsNullOrWhiteSpace(u.Field)))
            {
                object? value = update.Source switch
                {
                    FieldSources.Empty => null,
                    FieldSources.Now => Shift(DateTime.UtcNow, update),
                    FieldSources.Today => Shift(DateTime.Now.Date, update),
                    FieldSources.Data => await ReadFormValueAsync(run, update, cancellationToken),
                    FieldSources.Actor => run.Actor.UserId,
                    FieldSources.ActorName => run.Actor.DisplayName,
                    FieldSources.Remarks => run.Remarks,
                    FieldSources.Number => run.Instance.SubjectNumber,
                    _ => update.Value
                };

                run.FieldValues.RemoveAll(f => string.Equals(f.Field, update.Field, StringComparison.OrdinalIgnoreCase));
                run.FieldValues.Add(new SubjectFieldValue { Field = update.Field.Trim(), Value = value });
            }
        }

        private const string DataPrefix = "data.";

        private static bool IsFormAnswer(string field) =>
            field.Length > DataPrefix.Length && field.StartsWith(DataPrefix, StringComparison.OrdinalIgnoreCase);

        private static DateTime Shift(DateTime value, FieldUpdate update)
        {
            var offset = update.Offset ?? 0;
            return update.Unit switch
            {
                "hours" => value.AddHours(offset),
                "days" => value.AddDays(offset),
                "months" => value.AddMonths(offset),
                "years" => value.AddYears(offset),
                _ => value
            };
        }

        private async Task<object?> ReadFormValueAsync(RunContext run, FieldUpdate update, CancellationToken cancellationToken)
        {
            var path = update.Value?.ValueKind == JsonValueKind.String ? update.Value.Value.GetString() : null;
            var subject = await GetSubjectAsync(run, cancellationToken);
            if (string.IsNullOrWhiteSpace(path) || string.IsNullOrWhiteSpace(subject?.DataJson))
                return null;
            if (path.StartsWith("data.", StringComparison.OrdinalIgnoreCase))
                path = path[5..];

            using var data = JsonDocument.Parse(subject.DataJson);
            return ConditionEvaluator.Resolve(data.RootElement, path)?.Clone();
        }

        private static ActionOutcomeDto ToOutcome(utblWfInstance instance, bool alreadyProcessed = false) => new()
        {
            InstanceId = instance.Id,
            Status = instance.Status,
            CurrentNodeId = instance.CurrentNodeId,
            CurrentNodeName = instance.CurrentNodeName,
            IsApproved = instance.IsApproved,
            AlreadyProcessed = alreadyProcessed
        };

        /// <summary>Who applied: the application type's setting, or the host's answer when it accepts both.</summary>
        internal static WfApplicantType ApplicantTypeOf(utblWfService service, WorkflowSubject subject) =>
            service.ApplicantType != WfApplicantType.Both ? service.ApplicantType
            : subject.ApplicantType is WfApplicantType.Official or WfApplicantType.Citizen ? subject.ApplicantType.Value
            : WfApplicantType.Citizen;

        // ------------------------------------------------------------------ zones and conditions

        /// <summary>
        /// <see cref="ResolveZone"/> with every jurisdiction level the routing map names (District, Office, Location, Range,
        /// Beat, …), the levels above filled in (a location code gives its office and district).
        /// </summary>
        private Task<ZoneRef> ResolveZoneAsync(WorkflowSubject subject, string? routingMapJson, CancellationToken cancellationToken) =>
            _directory.Jurisdictions.ResolveZoneAsync(subject, routingMapJson, cancellationToken);

        /// <summary>The application's jurisdiction values (level id ? value id), loaded once per operation.</summary>
        private async Task<Dictionary<int, long>> JurisdictionAsync(RunContext run, CancellationToken cancellationToken) =>
            run.Jurisdiction ??= await _directory.Jurisdictions.InstanceValuesAsync(run.Instance.Id, cancellationToken);

        /// <summary>Stores the application's values (with its run) and keeps them for this operation.</summary>
        private async Task SetJurisdictionAsync(RunContext run, IReadOnlyDictionary<int, long> values, CancellationToken cancellationToken)
        {
            run.Jurisdiction = new Dictionary<int, long>(values);
            await _directory.Jurisdictions.SetInstanceValuesAsync(run.Instance.Id, values, cancellationToken);
        }

        /// <summary>
        /// Zone ids from the host record, overridden by the service routing map (paths into the form data): district,
        /// block, gpu. Every other level is read by WorkflowJurisdictionAccess.ResolveAsync.
        /// </summary>
        internal static ZoneRef ResolveZone(WorkflowSubject subject, string? routingMapJson)
        {
            var zone = new ZoneRef { DistrictID = subject.DistrictID, BlockID = subject.BlockID, GPUID = subject.GPUID };
            if (string.IsNullOrWhiteSpace(routingMapJson) || string.IsNullOrWhiteSpace(subject.DataJson))
                return zone;

            var map = new Dictionary<string, string>(
                WorkflowJson.Deserialize<Dictionary<string, string>>(routingMapJson) ?? new(),
                StringComparer.OrdinalIgnoreCase);

            using var data = JsonDocument.Parse(subject.DataJson);

            long? Read(string key)
            {
                if (!map.TryGetValue(key, out var path) || string.IsNullOrWhiteSpace(path))
                    return null;
                if (path.StartsWith("data.", StringComparison.OrdinalIgnoreCase))
                    path = path[5..];

                var value = ConditionEvaluator.Resolve(data.RootElement, path);
                return value?.ValueKind switch
                {
                    JsonValueKind.Number when value.Value.TryGetInt64(out var n) => n,
                    JsonValueKind.String when long.TryParse(value.Value.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var s) => s,
                    _ => null
                };
            }

            zone.DistrictID = Read("district") ?? zone.DistrictID;
            zone.BlockID = Read("block") ?? zone.BlockID;
            zone.GPUID = Read("gpu") ?? zone.GPUID;
            return zone;
        }

        private async Task<WorkflowSubject?> GetSubjectAsync(RunContext run, CancellationToken cancellationToken) =>
            run.Subject ??= await _subjects.GetSubjectAsync(run.Instance.SubjectId, cancellationToken);

        private async Task<JsonObject> GetApplicantAsync(RunContext run, CancellationToken cancellationToken) =>
            run.Applicant ??= await _directory.Postings.ApplicantContextAsync(run.Instance.ApplicantUserId, cancellationToken);

        private async Task<bool> EvaluateAsync(RunContext run, ConditionExpression condition, CancellationToken cancellationToken) =>
            ConditionEvaluator.Evaluate(condition, await ConditionContextAsync(run, cancellationToken));

        private async Task<JsonElement?> ResolveAsync(RunContext run, string path, CancellationToken cancellationToken) =>
            ConditionEvaluator.Resolve(await ConditionContextAsync(run, cancellationToken), path);

        private async Task<JsonElement> ConditionContextAsync(RunContext run, CancellationToken cancellationToken)
        {
            var subject = await GetSubjectAsync(run, cancellationToken);
            var applicant = await GetApplicantAsync(run, cancellationToken);
            return WorkflowConditionContext.Build(run.Instance, run.State, subject, applicant,
                await _directory.Jurisdictions.ConditionValuesAsync(await JurisdictionAsync(run, cancellationToken), cancellationToken));
        }

        /// <summary>Action visibility: no condition, or the condition holds for this application.</summary>
        private async Task<bool> AllowsAsync(RunContext run, ConditionExpression? condition, CancellationToken cancellationToken)
        {
            var subject = condition == null ? null : await GetSubjectAsync(run, cancellationToken);
            var applicant = condition == null ? null : await GetApplicantAsync(run, cancellationToken);
            var jurisdiction = condition == null ? null
                : await _directory.Jurisdictions.ConditionValuesAsync(await JurisdictionAsync(run, cancellationToken), cancellationToken);
            return WorkflowConditionContext.Allows(condition, () => WorkflowConditionContext.Build(run.Instance, run.State, subject, applicant, jurisdiction));
        }

        /// <summary>The handler-facing view of the running operation.</summary>
        private sealed class NodeExecutionContext : INodeExecutionContext
        {
            private readonly WorkflowEngine _engine;
            private readonly RunContext _run;
            private readonly CancellationToken _cancellationToken;

            public NodeExecutionContext(WorkflowEngine engine, RunContext run, WorkflowNode node, string? preferredAssigneeId, CancellationToken cancellationToken)
            {
                _engine = engine;
                _run = run;
                Node = node;
                PreferredAssigneeId = preferredAssigneeId;
                _cancellationToken = cancellationToken;
            }

            public utblWfInstance Instance => _run.Instance;
            public WorkflowNode Node { get; }
            public CompiledWorkflow Workflow => _run.Workflow;
            public WorkflowState State => _run.State;
            public WorkflowActor Actor => _run.Actor;
            public string? ActionLabel => EventLabel ?? _run.ActionLabel;
            public string? Remarks => EventRemarks ?? _run.Remarks;
            public string? PreferredAssigneeId { get; }

            /// <summary>A workflow notification on an event: its label and remarks, and who had the application before.</summary>
            public string? EventLabel { get; init; }
            public string? EventRemarks { get; init; }
            public string? PreviousOfficerId { get; init; }

            public T GetParams<T>() where T : new() => WorkflowJson.ReadParams<T>(Node.Params);

            public Task<WorkflowSubject?> GetSubjectAsync() => _engine.GetSubjectAsync(_run, _cancellationToken);

            public Task<bool> EvaluateAsync(ConditionExpression condition) => _engine.EvaluateAsync(_run, condition, _cancellationToken);

            public Task<JsonElement?> ResolveAsync(string path) => _engine.ResolveAsync(_run, path, _cancellationToken);

            public Task<utblWfTask> CreateTaskAsync(TaskSpec spec) =>
                _engine.CreateTaskAsync(_run, Node, spec, PreferredAssigneeId, _cancellationToken);

            public void EnqueueOutbox(string eventType, object payload) => _engine.EnqueueOutbox(_run, eventType, payload);

            public Task SetFieldsAsync(IEnumerable<FieldUpdate> updates) => _engine.QueueFieldsAsync(_run, updates, _cancellationToken);
        }
    }
}
