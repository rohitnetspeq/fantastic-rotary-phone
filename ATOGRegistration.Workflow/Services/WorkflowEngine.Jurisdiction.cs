using Microsoft.EntityFrameworkCore;
using ATOGRegistration.Workflow.Models.Constants;
using ATOGRegistration.Workflow.Models.Dtos;
using ATOGRegistration.Workflow.Models.Dtos.Adapters;
using ATOGRegistration.Workflow.Models.Dtos.Graph;
using ATOGRegistration.Workflow.Models.Dtos.Notifications;
using ATOGRegistration.Workflow.Models.Dtos.Runtime;
using ATOGRegistration.Workflow.Models.Entities;
using ATOGRegistration.Workflow.Models.Enums;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace ATOGRegistration.Workflow.Services
{
    public partial class WorkflowEngine
    {
        /// <summary>
        /// "Change jurisdiction" (transfer): the application moves to other values of any levels the action allows
        /// (District, Range, Beat, Office, Location…, across hierarchies). The form answers the routing map names are
        /// updated, open officer tasks go to the officers of the new values (the one who has it keeps it while still
        /// eligible), and the status stays. With an approval rule the transfer waits for the approver instead. When the
        /// new district follows another workflow and the setting says "switch", it continues there at the same step (by
        /// id), else at the start. The history lists old ? new.
        /// </summary>
        private async Task ChangeJurisdictionAsync(RunContext run, utblWfTask task, WorkflowNode node, ActionDefinition action,
            ExecuteActionRequest request, WorkflowActor actor, CancellationToken cancellationToken)
        {
            var requested = request.Jurisdiction
                ?? throw new WorkflowException(WorkflowErrorCode.Validation, "Choose the new jurisdiction.");
            var service = await _db.utblWfServices.AsNoTracking()
                .Include(s => s.DistrictWorkflows)
                .FirstAsync(s => s.Id == run.Instance.ServiceId, cancellationToken);

            var answers = requested.Values;
            var plan = await PlanTransferAsync(run, action, service, answers, requireChildren: true, cancellationToken);
            if ((action.TransferApproval?.Mode ?? TransferApprovalModes.None) != TransferApprovalModes.None)
            {
                await RequestTransferAsync(run, task, node, action, answers, plan.Changes, requested.ApproverUserId, request.Remarks, actor, cancellationToken);
                return;
            }

            await ApplyTransferAsync(run, task, node, action, service, plan.Target, plan.Changes, action.Label, request.Remarks, cancellationToken);
        }

        private sealed record TransferPlan(Dictionary<int, long> Current, Dictionary<int, long> Target, List<FieldChange> Changes);

        /// <summary>The levels a transfer may change: the action's list, else every level the routing map names.</summary>
        private Task<List<utblWfJurisdictionLevel>> TransferLevelsAsync(ActionDefinition action, string? routingMapJson, IReadOnlyDictionary<int, long> current,
            CancellationToken cancellationToken) =>
            _directory.Jurisdictions.TransferLevelsAsync(action.TransferLevels, routingMapJson, cancellationToken, action.TransferLevelsAbove != false,
                action.TransferLevelsBelow != false ? current.Keys.ToList() : null);

        /// <summary>
        /// Where the transfer takes the application: the chosen values, the levels above them filled in (a chosen value
        /// decides its parents), values below a changed level dropped unless chosen again, the rest kept. With
        /// <paramref name="requireChildren"/> a level below a changed one that the application had and the action allows
        /// must be chosen again.
        /// </summary>
        private async Task<TransferPlan> PlanTransferAsync(RunContext run, ActionDefinition action, utblWfService service,
            IReadOnlyDictionary<string, string> answers, bool requireChildren, CancellationToken cancellationToken)
        {
            var access = _directory.Jurisdictions;
            var levels = await access.LevelsAsync(cancellationToken);
            var current = await JurisdictionAsync(run, cancellationToken);
            var allowed = await TransferLevelsAsync(action, await _directory.Jurisdictions.RoutingMapAsync(service, cancellationToken), current, cancellationToken);

            var direct = new Dictionary<int, long>();
            foreach (var (code, answer) in answers)
            {
                if (string.IsNullOrWhiteSpace(answer))
                    continue;
                var level = levels.FirstOrDefault(l => string.Equals(l.Code, code, StringComparison.OrdinalIgnoreCase))
                    ?? throw new WorkflowException(WorkflowErrorCode.Validation, $"'{code}' is not a jurisdiction level.");
                if (!allowed.Any(l => l.Id == level.Id))
                    throw new WorkflowException(WorkflowErrorCode.Validation, $"The {level.Name} cannot be changed here.");
                var valueId = await access.FindAsync(level.Id, answer, cancellationToken);
                if (valueId == null || !await _db.utblWfJurisdictionValues.AnyAsync(v => v.Id == valueId && v.IsActive, cancellationToken))
                    throw new WorkflowException(WorkflowErrorCode.Validation, $"The chosen {level.Name} does not exist or is no longer used.");
                direct[level.Id] = valueId.Value;
            }
            if (direct.Count == 0)
                throw new WorkflowException(WorkflowErrorCode.Validation, "Choose the new jurisdiction.");

            // Levels under a changed level lose their value unless chosen again
            var changed = direct.Where(d => !current.TryGetValue(d.Key, out var was) || was != d.Value).Select(d => d.Key).ToHashSet();
            bool IsBelowChanged(int levelId)
            {
                var level = levels.FirstOrDefault(l => l.Id == levelId);
                for (var depth = 0; level?.ParentLevelId != null && depth < 20; depth++)
                {
                    if (changed.Contains(level.ParentLevelId.Value))
                        return true;
                    level = levels.FirstOrDefault(l => l.Id == level.ParentLevelId);
                }
                return false;
            }
            var merged = new Dictionary<int, long>(direct);
            foreach (var (levelId, valueId) in current.Where(c => !direct.ContainsKey(c.Key) && !IsBelowChanged(c.Key)))
                merged[levelId] = valueId;
            var target = await access.CompleteAsync(merged, cancellationToken);

            // A chosen value must sit under the other chosen values (a lower choice decides the levels above)
            foreach (var (levelId, valueId) in direct.Where(d => target.TryGetValue(d.Key, out var decided) && decided != d.Value))
            {
                var level = levels.First(l => l.Id == levelId);
                throw new WorkflowException(WorkflowErrorCode.Validation,
                    $"The chosen {level.Name} \"{await access.NameAsync(valueId, cancellationToken)}\" is not under the other choices: choose them again.");
            }

            if (requireChildren)
            {
                foreach (var level in allowed.Where(l => IsBelowChanged(l.Id) && current.ContainsKey(l.Id) && !target.ContainsKey(l.Id)))
                    throw new WorkflowException(WorkflowErrorCode.Validation, $"Choose the {level.Name} again.");
            }

            if (target.Count == current.Count && target.All(t => current.TryGetValue(t.Key, out var v) && v == t.Value))
                throw new WorkflowException(WorkflowErrorCode.Validation, "The application is already in that jurisdiction.");

            // What the application type offers (e.g. its location codes) still applies at every level that changes
            var offered = await _db.utblWfServiceOfferedValues.AsNoTracking()
                .Where(o => o.ServiceId == service.Id)
                .Select(o => new { o.ValueId, o.Value.LevelId })
                .ToListAsync(cancellationToken);
            foreach (var (levelId, valueId) in target.Where(t => (!current.TryGetValue(t.Key, out var was) || was != t.Value)
                && offered.Any(o => o.LevelId == t.Key) && !offered.Any(o => o.ValueId == t.Value)))
            {
                var level = levels.First(l => l.Id == levelId);
                throw new WorkflowException(WorkflowErrorCode.Validation,
                    $"This service is not offered at the {level.Name} \"{await access.NameAsync(valueId, cancellationToken)}\".");
            }

            return new TransferPlan(current, target, await DescribeTransferAsync(current, target, cancellationToken));
        }

        /// <summary>Old ? new per level that changed, by name (top levels first).</summary>
        private async Task<List<FieldChange>> DescribeTransferAsync(IReadOnlyDictionary<int, long> current, IReadOnlyDictionary<int, long> target, CancellationToken cancellationToken)
        {
            var access = _directory.Jurisdictions;
            var levels = await access.LevelsAsync(cancellationToken);
            var changes = new List<FieldChange>();
            foreach (var level in levels.OrderBy(l => l.SortOrder).ThenBy(l => l.Id))
            {
                current.TryGetValue(level.Id, out var before);
                target.TryGetValue(level.Id, out var after);
                if (before == after)
                    continue;
                changes.Add(new FieldChange
                {
                    Field = level.Code,
                    Title = level.Name,
                    Old = before == 0 ? null : await access.NameAsync(before, cancellationToken),
                    New = after == 0 ? null : await access.NameAsync(after, cancellationToken)
                });
            }
            return changes;
        }

        /// <summary>Carries the transfer out: values, zone ids, form answers, history, tasks (or another workflow).</summary>
        private async Task ApplyTransferAsync(RunContext run, utblWfTask task, WorkflowNode node, ActionDefinition action, utblWfService service,
            Dictionary<int, long> target, List<FieldChange> changes, string label, string? remarks, CancellationToken cancellationToken)
        {
            var access = _directory.Jurisdictions;
            var instance = run.Instance;
            var old = ZoneFromInstance(instance);

            // Zone ids from the new values; levels still without values keep theirs
            var fallback = new ZoneRef();
            foreach (var level in (await access.LevelsAsync(cancellationToken)).Where(l => l.LegacyLevel != null))
            {
                if (await access.UsesMappingsAsync(level.Id, cancellationToken))
                    continue;
                switch (level.LegacyLevel)
                {
                    case WfZoneLevel.District: fallback.DistrictID = old.DistrictID; break;
                    case WfZoneLevel.Block: fallback.BlockID = old.BlockID; break;
                    case WfZoneLevel.GPU: fallback.GPUID = old.GPUID; break;
                }
            }
            var zone = await access.ToZoneAsync(target, fallback, cancellationToken);

            run.Changes = changes;
            SetZone(instance, zone);
            await SetJurisdictionAsync(run, target, cancellationToken);
            await WriteLevelAnswersAsync(run, await _directory.Jurisdictions.RoutingMapAsync(service, cancellationToken), target, cancellationToken);
            await ClearDocumentChecksAsync(run, settings => !settings.KeepOnTransfer, cancellationToken);
            AddAudit(run, AuditEvents.JurisdictionChanged, task, node.Id, node.Id, action.Key, label, remarks);
            RaiseEvent(run, WorkflowEvents.JurisdictionChanged, node.Id, label, remarks, WorkflowReassign.HolderOf(task));

            // The applicant is told where the application went (unless the action turns it off)
            if (action.TransferNotifyApplicant != false && !string.IsNullOrEmpty(instance.ApplicantUserId))
                EnqueueMessage(run, new[] { instance.ApplicantUserId }, true,
                    $"Application {instance.SubjectNumber ?? instance.SubjectId} was transferred",
                    "Your application was transferred: " + string.Join("; ", changes.Select(c => $"{c.Title}: {c.Old ?? "—"} ? {c.New ?? "—"}")) + ".");

            // The action's "also do" steps and field updates belong to the workflow it was taken in
            await QueueFieldsAsync(run, action.SetFields, cancellationToken);
            await RunSideEffectsAsync(run, node.Id, action.Key, cancellationToken);

            if (zone.DistrictID != old.DistrictID && await SwitchesWorkflowAsync(run, service, zone.DistrictID, cancellationToken) is { } target2)
            {
                await SwitchWorkflowAsync(run, target2, cancellationToken);
                return;
            }

            await RezoneOpenTasksAsync(run, cancellationToken);
        }

        /// <summary>
        /// The form answers the routing map names (key = level code: district, range, beat…) get the new values; a level
        /// the application no longer has is cleared.
        /// </summary>
        private async Task WriteLevelAnswersAsync(RunContext run, string? routingMapJson, IReadOnlyDictionary<int, long> values, CancellationToken cancellationToken)
        {
            var access = _directory.Jurisdictions;
            var levels = await access.LevelsAsync(cancellationToken);
            var map = WorkflowJson.Deserialize<Dictionary<string, string>>(routingMapJson ?? string.Empty) ?? new();
            var subject = await GetSubjectAsync(run, cancellationToken);
            var data = string.IsNullOrWhiteSpace(subject?.DataJson) ? null : JsonNode.Parse(subject.DataJson) as JsonObject;

            foreach (var (key, path) in map)
            {
                var level = levels.FirstOrDefault(l => string.Equals(l.Code, key, StringComparison.OrdinalIgnoreCase));
                if (level == null || string.IsNullOrWhiteSpace(path))
                    continue;
                var question = path.StartsWith("data.", StringComparison.OrdinalIgnoreCase) ? path[5..] : path;
                if (question.Length == 0 || question.Contains('.'))
                    continue; // only top-level questions are written

                var text = values.TryGetValue(level.Id, out var valueId) ? await access.AnswerAsync(valueId, cancellationToken) : null;
                // Same type as the form already has: dropdown choices usually carry the id as text ("10")
                var asNumber = data?[question] is JsonValue existing && existing.GetValueKind() == JsonValueKind.Number
                    && long.TryParse(text, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out _);
                object? answer = text == null ? null : asNumber ? long.Parse(text, System.Globalization.CultureInfo.InvariantCulture) : text;

                run.FieldValues.RemoveAll(f => string.Equals(f.Field, "data." + question, StringComparison.OrdinalIgnoreCase));
                run.FieldValues.Add(new SubjectFieldValue { Field = "data." + question, Value = answer });
                if (data != null)
                    data[question] = answer == null ? null : JsonValue.Create(answer);
            }

            // Later steps and "set fields" from data.* read the new answers
            if (subject != null && data != null)
                subject.DataJson = data.ToJsonString();
        }

        // ------------------------------------------------------------------ approval

        /// <summary>The transfer waits for its approver (one at a time per application); the approvers are told.</summary>
        private async Task RequestTransferAsync(RunContext run, utblWfTask task, WorkflowNode node, ActionDefinition action,
            IReadOnlyDictionary<string, string> answers, List<FieldChange> changes, string? chosenApproverId, string? remarks, WorkflowActor actor, CancellationToken cancellationToken)
        {
            var instance = run.Instance;
            if (await _db.utblWfTransferRequests.AnyAsync(r => r.InstanceId == instance.Id && r.Status == TransferRequestStatuses.Pending, cancellationToken))
                throw new WorkflowException(WorkflowErrorCode.Conflict, "A transfer of this application is already waiting for approval.");

            var approval = action.TransferApproval!;
            var levelId = string.IsNullOrWhiteSpace(approval.Level) ? null : await _directory.Jurisdictions.LevelIdAsync(approval.Level, WfZoneLevel.State, cancellationToken);
            string? approverId = null;
            switch (approval.Mode)
            {
                case TransferApprovalModes.User:
                    approverId = approval.UserId ?? throw new WorkflowException(WorkflowErrorCode.InvalidState, "The transfer's approver is not set.");
                    break;
                case TransferApprovalModes.Chosen:
                    if (string.IsNullOrWhiteSpace(chosenApproverId))
                        throw new WorkflowException(WorkflowErrorCode.Validation, "Choose who approves the transfer.");
                    if (!(await TransferApproversAsync(run, approval, cancellationToken)).Any(u => u.UserId == chosenApproverId))
                        throw new WorkflowException(WorkflowErrorCode.Validation, "The chosen approver cannot approve this transfer.");
                    approverId = chosenApproverId;
                    break;
            }

            var request = new utblWfTransferRequest
            {
                InstanceId = instance.Id,
                TaskId = task.Id,
                NodeId = node.Id,
                ActionKey = action.Key,
                ActionLabel = Shorten(action.Label, 200) ?? action.Key,
                ValuesJson = JsonSerializer.Serialize(answers),
                ChangesJson = JsonSerializer.Serialize(changes),
                Remarks = Shorten(remarks, 2000),
                RequestedById = actor.UserId ?? string.Empty,
                RequestedByName = Shorten(actor.DisplayName ?? actor.UserId, 200) ?? "Officer",
                ApproverMode = approval.Mode,
                ApproverRoles = approval.Roles.Count == 0 ? null : JoinRoles(approval.Roles),
                ApproverUserId = approverId,
                ApproverLevelId = levelId,
                Status = TransferRequestStatuses.Pending
            };
            _db.utblWfTransferRequests.Add(request);
            run.Changes = changes;
            AddAudit(run, AuditEvents.TransferRequested, task, node.Id, node.Id, action.Key, action.Label + " (awaiting approval)", remarks);

            var approvers = approverId != null
                ? new List<string> { approverId }
                : (await TransferApproversAsync(run, approval, cancellationToken)).Where(u => u.UserId != actor.UserId).Select(u => u.UserId).Take(25).ToList();
            EnqueueMessage(run, approvers, false,
                $"Transfer of application {instance.SubjectNumber ?? instance.SubjectId} awaits your approval",
                $"{request.RequestedByName} asks to transfer it: " + string.Join("; ", changes.Select(c => $"{c.Title}: {c.Old ?? "—"} ? {c.New ?? "—"}")) + ".");
        }

        /// <summary>Who may approve under a role / chosen rule: officers with the roles, covering the application at the level.</summary>
        private async Task<IReadOnlyList<WorkflowUser>> TransferApproversAsync(RunContext run, TransferApprovalParams approval, CancellationToken cancellationToken)
        {
            var levelId = string.IsNullOrWhiteSpace(approval.Level) ? null : await _directory.Jurisdictions.LevelIdAsync(approval.Level, WfZoneLevel.State, cancellationToken);
            var zone = ZoneFromInstance(run.Instance);
            zone.Values = await JurisdictionAsync(run, cancellationToken);
            return await _directory.FindEligibleUsersAsync(new AssignmentRule { Roles = approval.Roles, JurisdictionLevelId = levelId }, zone, cancellationToken);
        }

        public Task<WorkflowResult<ActionOutcomeDto>> DecideTransferAsync(DecideTransferRequest decision, WorkflowActor actor, CancellationToken cancellationToken = default) =>
            RunAsync(async () =>
            {
                var request = await _db.utblWfTransferRequests.FirstOrDefaultAsync(r => r.Id == decision.RequestId, cancellationToken)
                    ?? throw new WorkflowException(WorkflowErrorCode.NotFound, "The transfer request was not found.");
                if (request.Status != TransferRequestStatuses.Pending)
                    throw new WorkflowException(WorkflowErrorCode.Conflict, "This transfer has already been decided.");

                var instance = await _db.utblWfInstances.Include(i => i.Service).FirstAsync(i => i.Id == request.InstanceId, cancellationToken);
                var run = await LoadRunAsync(instance, actor, cancellationToken);
                if (!await CanDecideTransferAsync(request, actor.UserId, run, cancellationToken))
                    throw new WorkflowException(WorkflowErrorCode.Forbidden, "You cannot approve or reject this transfer.");

                var task = await _db.utblWfTasks.FirstOrDefaultAsync(t => t.Id == request.TaskId, cancellationToken);
                var node = task == null ? null : run.Workflow.FindNode(task.NodeId);
                var action = task == null || node == null ? null : GetTaskActions(task, node).FirstOrDefault(a => a.Key == request.ActionKey);
                if (task == null || !OpenStatuses.Contains(task.Status) || node == null || action == null)
                {
                    request.Status = TransferRequestStatuses.Cancelled;
                    request.DecidedOn = DateTime.UtcNow;
                    await _db.SaveChangesAsync(cancellationToken);
                    throw new WorkflowException(WorkflowErrorCode.InvalidState, "The application has moved on since the transfer was asked for; ask again if it is still needed.");
                }

                request.DecidedById = actor.UserId;
                request.DecidedOn = DateTime.UtcNow;
                request.DecisionRemarks = Shorten(decision.Remarks, 2000);
                run.ActionKey = action.Key;
                run.ActionLabel = action.Label;
                run.Remarks = decision.Remarks;
                var number = instance.SubjectNumber ?? instance.SubjectId;
                var decider = actor.DisplayName ?? actor.UserId;

                if (!decision.Approve)
                {
                    request.Status = TransferRequestStatuses.Rejected;
                    run.Changes = WorkflowJson.Deserialize<List<FieldChange>>(request.ChangesJson) ?? new();
                    AddAudit(run, AuditEvents.TransferRejected, task, node.Id, node.Id, action.Key,
                        $"{action.Label} rejected (asked by {request.RequestedByName})", decision.Remarks);
                    EnqueueMessage(run, new[] { request.RequestedById }, false, $"Transfer of application {number} rejected",
                        $"{decider} rejected the transfer you asked for" + (string.IsNullOrWhiteSpace(decision.Remarks) ? "." : $": {decision.Remarks}"));
                    return await FinishAsync(run, cancellationToken);
                }

                var answers = WorkflowJson.Deserialize<Dictionary<string, string>>(request.ValuesJson) ?? new();
                var plan = await PlanTransferAsync(run, action, instance.Service, answers, requireChildren: false, cancellationToken);
                request.Status = TransferRequestStatuses.Approved;
                await ApplyTransferAsync(run, task, node, action, instance.Service, plan.Target, plan.Changes,
                    $"{action.Label} (asked by {request.RequestedByName}, approved by {decider})", request.Remarks, cancellationToken);
                EnqueueMessage(run, new[] { request.RequestedById }, false, $"Transfer of application {number} approved",
                    $"{decider} approved the transfer you asked for.");
                return await FinishAsync(run, cancellationToken);
            });

        /// <summary>
        /// The approver of a pending request: the named user (user / chosen), or an officer with the roles covering the
        /// application at the level (role). Nobody approves their own request.
        /// </summary>
        private async Task<bool> CanDecideTransferAsync(utblWfTransferRequest request, string? userId, RunContext run, CancellationToken cancellationToken)
        {
            if (string.IsNullOrEmpty(userId) || request.Status != TransferRequestStatuses.Pending || userId == request.RequestedById)
                return false;
            if (request.ApproverMode is TransferApprovalModes.User or TransferApprovalModes.Chosen)
                return request.ApproverUserId == userId;

            var zone = ZoneFromInstance(run.Instance);
            zone.Values = await JurisdictionAsync(run, cancellationToken);
            return await _directory.CanActAsync(userId, new AssignmentRule { Roles = SplitRoles(request.ApproverRoles), JurisdictionLevelId = request.ApproverLevelId }, zone, cancellationToken);
        }

        /// <summary>A message to named users (workflow.message), sent by the notification handler.</summary>
        private void EnqueueMessage(RunContext run, IEnumerable<string> userIds, bool toApplicant, string title, string message)
        {
            var recipients = userIds.Where(u => !string.IsNullOrWhiteSpace(u)).Distinct().ToList();
            if (recipients.Count == 0 || run.IsMigration)
                return;
            EnqueueOutbox(run, OutboxEvents.Message, new MessageEventPayload
            {
                InstanceId = run.Instance.Id,
                SubjectId = run.Instance.SubjectId,
                SubjectNumber = run.Instance.SubjectNumber,
                UserIds = recipients,
                ToApplicant = toApplicant,
                Title = title,
                Message = message.Length > 1000 ? message[..1000] + "…" : message
            });
        }

        // ------------------------------------------------------------------ another workflow, open tasks

        /// <summary>
        /// The new district's workflow when the application should move to it: the district follows another workflow
        /// and the setting of the current one (its district row, else the service) is "switch". Null to stay.
        /// </summary>
        private async Task<CompiledWorkflow?> SwitchesWorkflowAsync(RunContext run, utblWfService service, long? districtId, CancellationToken cancellationToken)
        {
            var currentCode = run.Workflow.Code;
            var newCode = await ServiceWorkflowResolver.GetWorkflowCodeAsync(_db, service, districtId, cancellationToken);
            if (string.Equals(newCode, currentCode, StringComparison.OrdinalIgnoreCase))
                return null;

            var mode = string.Equals(currentCode, service.WorkflowCode, StringComparison.OrdinalIgnoreCase)
                ? service.OnJurisdictionChange
                : service.DistrictWorkflows
                    .Where(d => string.Equals(d.WorkflowCode, currentCode, StringComparison.OrdinalIgnoreCase))
                    .Select(d => d.OnJurisdictionChange)
                    .FirstOrDefault(m => m != null) ?? service.OnJurisdictionChange;
            if (mode != JurisdictionChangeModes.Switch)
                return null;

            var definitionId = await ServiceWorkflowResolver.GetPublishedDefinitionIdAsync(_db, newCode, cancellationToken);
            return await _definitions.GetAsync(definitionId, cancellationToken);
        }

        /// <summary>Moves the application to the new district's workflow: the step with the same id there, else the start.</summary>
        private async Task SwitchWorkflowAsync(RunContext run, CompiledWorkflow target, CancellationToken cancellationToken)
        {
            var instance = run.Instance;
            var current = run.Workflow;
            var same = target.FindNode(instance.CurrentNodeId);
            var landing = same != null && same.Type == current.FindNode(instance.CurrentNodeId)?.Type && WaitingNodeTypes.Contains(same.Type)
                ? same
                : target.Trigger ?? throw new WorkflowException(WorkflowErrorCode.InvalidState, $"Workflow '{target.Code}' has no 'Application Submitted' step.");

            await CancelOpenTasksAsync(instance.Id, cancellationToken);
            instance.DefinitionId = target.DefinitionId;
            run.Workflow = target;
            run.State.ApplicantReturn = null;
            run.State.ReturnStack.Clear();
            run.State.Visited.RemoveAll(id => target.FindNode(id) == null);

            AddAudit(run, AuditEvents.VersionUpgraded, null, instance.CurrentNodeId, landing.Id, null,
                $"Moved to workflow {target.Code} of the new district" + (landing == same ? string.Empty : $", from {landing.Name}"),
                null, WfActorType.System);
            await AdvanceAsync(run, landing.Id, null, cancellationToken);
        }

        /// <summary>
        /// Open tasks take the instance's new jurisdiction. Officer tasks are assigned again by their step's rule: the
        /// officer who has one keeps it while still eligible there, otherwise it goes to the new officers' pool.
        /// </summary>
        private async Task RezoneOpenTasksAsync(RunContext run, CancellationToken cancellationToken)
        {
            var instance = run.Instance;
            var tasks = await _db.utblWfTasks
                .Where(t => t.InstanceId == instance.Id && OpenStatuses.Contains(t.Status))
                .ToListAsync(cancellationToken);
            var backToPool = false;
            foreach (var task in tasks)
            {
                task.DistrictID = instance.DistrictID;
                task.BlockID = instance.BlockID;
                task.GPUID = instance.GPUID;

                var node = run.Workflow.FindNode(task.NodeId);
                var assign = node == null || task.TaskType is not (WfTaskType.Official or WfTaskType.Generate) ? null : OfficerAssignment(node);
                if (assign == null)
                    continue;

                var holder = task.ClaimedById ?? task.AssignedToId;
                task.AssignedToId = null;
                await AssignAsync(run, node!, task, assign, holder, cancellationToken);
                if (task.ClaimedById != null && task.ClaimedById != task.AssignedToId
                    && !await _directory.CanActAsync(task.ClaimedById, RuleFromTask(task), ZoneFromTask(task), cancellationToken))
                {
                    task.ClaimedById = null;
                    task.ClaimedOn = null;
                    if (task.Status == WfTaskStatus.Claimed)
                        task.Status = WfTaskStatus.Pending;
                }
                if (task.AssignedToId == null && task.ClaimedById == null)
                    backToPool = true;
                EnqueueTaskCreated(run, task);
            }

            // Nobody has pulled it in the new jurisdiction yet
            if (backToPool && instance.Status == WfStatus.InProgress)
                instance.Status = WfStatus.UnderReview;
        }
    }
}
