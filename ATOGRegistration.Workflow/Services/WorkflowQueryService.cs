using Microsoft.EntityFrameworkCore;
using ATOGRegistration.Workflow.Data;
using ATOGRegistration.Workflow.Interfaces;
using ATOGRegistration.Workflow.Interfaces.Adapters;
using ATOGRegistration.Workflow.Models.Constants;
using ATOGRegistration.Workflow.Models.Dtos;
using ATOGRegistration.Workflow.Models.Dtos.Adapters;
using ATOGRegistration.Workflow.Models.Dtos.Graph;
using ATOGRegistration.Workflow.Models.Dtos.Runtime;
using ATOGRegistration.Workflow.Models.Dtos.Statuses;
using ATOGRegistration.Workflow.Models.Entities;
using ATOGRegistration.Workflow.Models.Enums;
using ATOGRegistration.Workflow.Services.Handlers;
using System.Linq.Expressions;
using System.Text.Json;

using ATOGRegistration.Workflow.Services.Directory;

namespace ATOGRegistration.Workflow.Services
{
    public class WorkflowQueryService : IWorkflowQueryService
    {
        private const int MaxPageSize = 100;

        private readonly WorkflowDbContext _db;
        private readonly WorkflowDefinitionCache _definitions;
        private readonly WorkflowActionCatalog _actions;
        private readonly PostingAwareDirectory _directory;
        private readonly IWorkflowSubjectProvider _subjects;
        private readonly IWorkflowFormCatalog _forms;
        private readonly IWorkflowStatusCatalog _statuses;
        private readonly IWorkflowFieldSuggestions? _suggestions;

        public WorkflowQueryService(WorkflowDbContext db, WorkflowDefinitionCache definitions, WorkflowActionCatalog actions,
            PostingAwareDirectory directory, IWorkflowSubjectProvider subjects, IWorkflowStatusCatalog statuses, IWorkflowFormCatalog forms,
            IEnumerable<IWorkflowFieldSuggestions> suggestions)
        {
            _suggestions = suggestions.FirstOrDefault();
            _forms = forms;
            _db = db;
            _definitions = definitions;
            _actions = actions;
            _directory = directory;
            _subjects = subjects;
            _statuses = statuses;
        }

        /// <summary>Condition context for action visibility; the subject is loaded only when a condition needs it.</summary>
        private Func<Task<JsonElement>> ConditionContext(utblWfInstance instance, WorkflowState state, CancellationToken cancellationToken)
        {
            JsonElement? built = null;
            return async () => built ??= WorkflowConditionContext.Build(instance, state, await _subjects.GetSubjectAsync(instance.SubjectId, cancellationToken),
                await _directory.Postings.ApplicantContextAsync(instance.ApplicantUserId, cancellationToken),
                await _directory.Jurisdictions.ConditionValuesAsync(await _directory.Jurisdictions.InstanceValuesAsync(instance.Id, cancellationToken), cancellationToken));
        }

        private static async Task<bool> AllowsAsync(ConditionExpression? condition, Func<Task<JsonElement>> context)
        {
            if (condition == null)
                return true;
            var element = await context();
            return WorkflowConditionContext.Allows(condition, () => element);
        }

        public async Task<WorkflowPage<InboxItemDto>> GetInboxAsync(InboxQuery query, string userId, CancellationToken cancellationToken = default)
        {
            var pageSize = Math.Clamp(query.PageSize, 1, MaxPageSize);
            var pageNumber = Math.Max(query.PageNumber, 1);
            var now = DateTime.UtcNow;

            var tasks = _db.utblWfTasks.AsNoTracking();
            var mine = OpenTasks(tasks).Where(t => t.TaskType != WfTaskType.Consult && (t.AssignedToId == userId || t.ClaimedById == userId));

            tasks = query.View switch
            {
                InboxView.Mine => mine,
                InboxView.Pool => await PoolTasksAsync(tasks, userId, cancellationToken),
                InboxView.Consults => OpenTasks(tasks).Where(t => t.TaskType == WfTaskType.Consult && t.AssignedToId == userId),
                InboxView.Overdue => mine.Union(await PoolTasksAsync(tasks, userId, cancellationToken)).Where(t => t.DueOn != null && t.DueOn < now),
                InboxView.ActionedByMe => tasks.Where(t => t.Status == WfTaskStatus.Completed && t.CompletedById == userId),
                _ => mine
            };

            if (!string.IsNullOrWhiteSpace(query.ServiceCode))
                tasks = tasks.Where(t => t.Instance.Service.Code == query.ServiceCode);
            if (!string.IsNullOrWhiteSpace(query.Search))
                tasks = tasks.Where(t => t.Instance.SubjectNumber != null && t.Instance.SubjectNumber.Contains(query.Search));
            if (query.DistrictID != null)
                tasks = tasks.Where(t => t.Instance.DistrictID == query.DistrictID);
            if (query.BlockID != null)
                tasks = tasks.Where(t => t.Instance.BlockID == query.BlockID);

            var total = await tasks.CountAsync(cancellationToken);

            var ordered = query.View == InboxView.ActionedByMe
                ? tasks.OrderByDescending(t => t.CompletedOn)
                : tasks.OrderBy(t => t.DueOn == null).ThenBy(t => t.DueOn).ThenBy(t => t.CreatedOn);

            var items = await ProjectInboxItems(ordered, now)
                .Skip((pageNumber - 1) * pageSize)
                .Take(pageSize)
                .ToListAsync(cancellationToken);

            return new WorkflowPage<InboxItemDto> { Items = items, TotalCount = total, PageNumber = pageNumber, PageSize = pageSize };
        }

        public async Task<WorkflowResult<TaskDetailDto>> GetTaskAsync(Guid taskId, string userId, CancellationToken cancellationToken = default)
        {
            var task = await LoadTaskAsync(t => t.Id == taskId, cancellationToken);
            if (task == null)
                return WorkflowResult<TaskDetailDto>.Fail(WorkflowErrorCode.NotFound, "Task not found.");

            return WorkflowResult<TaskDetailDto>.Ok(await BuildDetailAsync(task, userId, cancellationToken));
        }

        public async Task<WorkflowResult<TaskDetailDto?>> GetActionableTaskAsync(string subjectId, string userId, CancellationToken cancellationToken = default)
        {
            var openTasks = await _db.utblWfTasks
                .AsNoTracking()
                .Include(t => t.Instance).ThenInclude(i => i.Service)
                .Where(t => t.Instance.SubjectId == subjectId && t.Instance.CompletedOn == null
                    && (t.Status == WfTaskStatus.Pending || t.Status == WfTaskStatus.Claimed))
                .OrderBy(t => t.CreatedOn)
                .ToListAsync(cancellationToken);

            // A task assigned to the user wins over one waiting in a pool they belong to
            var ordered = openTasks
                .OrderByDescending(t => t.AssignedToId == userId || t.ClaimedById == userId)
                .ThenBy(t => t.CreatedOn);
            foreach (var task in ordered)
            {
                var detail = await BuildDetailAsync(task, userId, cancellationToken);
                if (detail.CanAct)
                    return WorkflowResult<TaskDetailDto?>.Ok(detail);
            }

            // Waiting for an event (e.g. the applicant's payment): the step's officers get its "stay" buttons
            foreach (var task in ordered.Where(t => t.TaskType == WfTaskType.External && t.AssignedToId != userId))
            {
                var workflow = await _definitions.GetAsync(task.Instance.DefinitionId, cancellationToken);
                var node = workflow.GetNode(task.NodeId);
                if (!await WorkflowWaitOfficers.CanActAsync(_directory, node, task.Instance,
                        await _directory.Jurisdictions.InstanceValuesAsync(task.InstanceId, cancellationToken), userId, cancellationToken))
                    continue;

                var detail = await BuildDetailAsync(task, userId, cancellationToken);
                detail.CanAct = true;
                detail.WaitingForEvent = null; // paying is the applicant's
                var state = WorkflowJson.Deserialize<WorkflowState>(task.Instance.StateJson) ?? new WorkflowState();
                detail.Actions = await BuildActionsAsync(task, node, workflow, state, cancellationToken, WorkflowWaitOfficers.Actions(node));
                return WorkflowResult<TaskDetailDto?>.Ok(detail);
            }

            return WorkflowResult<TaskDetailDto?>.Ok(null);
        }

        public async Task<OfflineReceiptAccessDto> GetOfflineReceiptAccessAsync(string subjectId, string purpose, string userId, CancellationToken cancellationToken = default)
        {
            var none = new OfflineReceiptAccessDto();
            var instance = await _db.utblWfInstances.AsNoTracking()
                .FirstOrDefaultAsync(i => i.SubjectId == subjectId && i.CompletedOn == null, cancellationToken);
            if (instance == null || string.IsNullOrEmpty(userId))
                return none;

            // Waiting at a Wait for Event step for the fee whose receipt verifiers include the user
            var waits = await _db.utblWfTasks.AsNoTracking()
                .Where(t => t.InstanceId == instance.Id && t.TaskType == WfTaskType.External
                    && (t.Status == WfTaskStatus.Pending || t.Status == WfTaskStatus.Claimed))
                .ToListAsync(cancellationToken);
            if (waits.Count > 0)
            {
                var workflow = await _definitions.GetAsync(instance.DefinitionId, cancellationToken);
                foreach (var task in waits)
                {
                    var node = workflow.FindNode(task.NodeId);
                    if (node?.Type != NodeTypes.WaitForEvent)
                        continue;
                    var wait = WorkflowJson.ReadParams<WaitForEventParams>(node.Params);
                    if (!string.Equals(wait.EventKey, purpose, StringComparison.OrdinalIgnoreCase) || !WaitForEventHandler.HasReceiptVerifiers(wait))
                        continue;

                    // The officer who last acted at the chosen step (e.g. who handled the application)
                    if (!string.IsNullOrWhiteSpace(wait.ReceiptVerifierStepId)
                        && await LastOfficerAsync(instance.Id, wait.ReceiptVerifierStepId, cancellationToken) == userId)
                        return new OfflineReceiptAccessDto { Mode = OfflineReceiptAccessModes.Desk, StepName = task.NodeName };
                    if (!wait.ReceiptVerifierRoles.Any(r => !string.IsNullOrWhiteSpace(r)))
                        return none;

                    var levelId = string.IsNullOrWhiteSpace(wait.ReceiptVerifierLevel) ? null
                        : await _directory.Jurisdictions.LevelIdAsync(wait.ReceiptVerifierLevel, WfZoneLevel.State, cancellationToken);
                    var zone = WorkflowEngine.ZoneFromInstance(instance);
                    zone.Values = await _directory.Jurisdictions.InstanceValuesAsync(instance.Id, cancellationToken);
                    var rule = new AssignmentRule { Roles = wait.ReceiptVerifierRoles.Where(r => !string.IsNullOrWhiteSpace(r)).ToList(), JurisdictionLevelId = levelId };
                    return await _directory.CanActAsync(userId, rule, zone, cancellationToken)
                        ? new OfflineReceiptAccessDto { Mode = OfflineReceiptAccessModes.Desk, StepName = task.NodeName }
                        : none;
                }
            }

            // An officer step that verifies the fee's receipts with its own buttons
            var actionable = (await GetActionableTaskAsync(subjectId, userId, cancellationToken)).Data;
            return actionable is { CanAct: true, VerifiesOfflinePayments: true }
                && (actionable.OfflinePaymentPurpose == null || string.Equals(actionable.OfflinePaymentPurpose, purpose, StringComparison.OrdinalIgnoreCase))
                ? new OfflineReceiptAccessDto { Mode = OfflineReceiptAccessModes.Step, StepName = actionable.Task.NodeName }
                : none;
        }

        public async Task<IReadOnlyList<AvailableActionDto>> GetEndActionsAsync(string subjectId, string userId, CancellationToken cancellationToken = default)
        {
            var instance = await _db.utblWfInstances
                .AsNoTracking()
                .Where(i => i.SubjectId == subjectId)
                .OrderByDescending(i => i.StartedOn)
                .FirstOrDefaultAsync(cancellationToken);
            if (instance?.CompletedOn == null)
                return Array.Empty<AvailableActionDto>();

            var workflow = await _definitions.GetAsync(instance.DefinitionId, cancellationToken);
            var state = WorkflowJson.Deserialize<WorkflowState>(instance.StateJson) ?? new WorkflowState();
            var context = ConditionContext(instance, state, cancellationToken);
            var result = new List<AvailableActionDto>();
            foreach (var action in WorkflowActionCatalog.GetEndActions(workflow, instance, state))
            {
                if (!await _directory.CanActAsync(userId, WorkflowActionCatalog.EndActionRule(action), new ZoneRef(), cancellationToken)
                    || !await AllowsAsync(action.Condition, context))
                    continue;

                var opensPage = WorkflowActionCatalog.OpensPage(action);
                var edits = action.Behaviour == EndActionBehaviours.Edit;
                result.Add(new AvailableActionDto
                {
                    Key = action.Key,
                    Kind = opensPage ? ActionKinds.OpenPage : ActionKinds.EndAction,
                    Label = action.Label,
                    Style = action.Style ?? (opensPage || action.Behaviour == EndActionBehaviours.Issue ? "primary" : action.Behaviour == EndActionBehaviours.Reopen ? "warning" : "danger"),
                    RemarksRequired = WorkflowActionCatalog.RemarksMode(action) == FieldModes.Required,
                    RemarksMode = WorkflowActionCatalog.RemarksMode(action),
                    DocumentMode = opensPage ? FieldModes.Hidden : WorkflowActionCatalog.DocumentMode(action.Document),
                    DocumentLabel = action.Document?.Label,
                    DocumentReportFormId = opensPage ? null : WorkflowActionCatalog.DocumentReportFormId(action.Document),
                    BlockedReason = opensPage ? null : WorkflowActionCatalog.MissingDocumentReport(action.Document, state, action.Label),
                    ConfirmMessage = action.ConfirmMessage,
                    PageUrl = edits ? (string.IsNullOrWhiteSpace(action.PageUrl) ? EndActionBehaviours.EditPageUrl : action.PageUrl) : opensPage ? action.PageUrl : null,
                    EditableFields = edits ? action.EditableFields.Where(f => !string.IsNullOrWhiteSpace(f)).Select(f => f.Trim()).ToList() : new List<string>(),
                    RefreshDocuments = edits && action.RefreshDocuments,
                    Custom = opensPage || action.Custom?.IsEmpty != false ? null : action.Custom
                });
            }
            return result;
        }

        public async Task<AvailableActionDto?> GetRecallActionAsync(string subjectId, string userId, CancellationToken cancellationToken = default)
        {
            var instance = await _db.utblWfInstances.AsNoTracking()
                .FirstOrDefaultAsync(i => i.SubjectId == subjectId && i.CompletedOn == null, cancellationToken);
            if (instance == null)
                return null;

            var applicantTask = await _db.utblWfTasks.AsNoTracking()
                .FirstOrDefaultAsync(t => t.InstanceId == instance.Id && t.TaskType == WfTaskType.Applicant
                    && (t.Status == WfTaskStatus.Pending || t.Status == WfTaskStatus.Claimed), cancellationToken);
            if (applicantTask == null)
                return null;

            var workflow = await _definitions.GetAsync(instance.DefinitionId, cancellationToken);
            var state = WorkflowJson.Deserialize<WorkflowState>(instance.StateJson) ?? new WorkflowState();
            var target = WorkflowRecall.Find(workflow, state, applicantTask);
            if (target == null || !await WorkflowRecall.CanRecallAsync(_directory, userId, target, workflow, instance, cancellationToken))
                return null;

            return new AvailableActionDto
            {
                Key = ActionKinds.Recall,
                Kind = ActionKinds.Recall,
                Label = instance.Status == WfStatus.OnHold ? "Take off hold (take back)" : "Take back from applicant",
                Style = "warning",
                RemarksRequired = true,
                RemarksMode = FieldModes.Required,
                ConfirmMessage = $"The applicant can no longer resubmit; the application returns to {workflow.FindNode(target.NodeId)?.Name ?? "the officer"}."
            };
        }

        public async Task<WorkflowResult<IReadOnlyList<WorkflowUser>>> GetNextOfficerCandidatesAsync(Guid taskId, string actionKey, string? targetNodeId, string userId, CancellationToken cancellationToken = default)
        {
            var task = await LoadTaskAsync(t => t.Id == taskId, cancellationToken);
            if (task == null)
                return WorkflowResult<IReadOnlyList<WorkflowUser>>.Fail(WorkflowErrorCode.NotFound, "Task not found.");

            var workflow = await _definitions.GetAsync(task.Instance.DefinitionId, cancellationToken);
            var node = workflow.GetNode(task.NodeId);
            var action = _actions.GetTaskActions(task, node).FirstOrDefault(a => a.Key == actionKey);
            if (action == null || !WorkflowNextOfficer.Asks(action))
                return WorkflowResult<IReadOnlyList<WorkflowUser>>.Ok(Array.Empty<WorkflowUser>());

            // Send to step: only a step the button may send to now
            if (action.Kind == ActionKinds.ChooseStep)
            {
                var state = WorkflowJson.Deserialize<WorkflowState>(task.Instance.StateJson) ?? new WorkflowState();
                if (string.IsNullOrEmpty(targetNodeId) || WorkflowActionCatalog.GetChooseStepTargets(workflow, state, node, action).All(s => s.NodeId != targetNodeId))
                    return WorkflowResult<IReadOnlyList<WorkflowUser>>.Ok(Array.Empty<WorkflowUser>());
            }

            var step = WorkflowNextOfficer.TargetStep(workflow, node, action, targetNodeId);
            if (step == null)
                return WorkflowResult<IReadOnlyList<WorkflowUser>>.Ok(Array.Empty<WorkflowUser>());

            var (rule, zone) = await WorkflowNextOfficer.RuleAsync(_directory, WorkflowNextOfficer.AssignOf(step)!, task.Instance,
                await _directory.Jurisdictions.InstanceValuesAsync(task.InstanceId, cancellationToken), cancellationToken);
            var users = await _directory.FindEligibleUsersAsync(rule, zone, cancellationToken);
            return WorkflowResult<IReadOnlyList<WorkflowUser>>.Ok(users
                .Where(u => u.UserId != userId)
                .OrderBy(u => u.DisplayName)
                .ToList());
        }

        public async Task<WorkflowResult<IReadOnlyList<WorkflowUser>>> GetActionCandidatesAsync(Guid taskId, string actionKey, string userId, CancellationToken cancellationToken = default)
        {
            var task = await LoadTaskAsync(t => t.Id == taskId, cancellationToken);
            if (task == null)
                return WorkflowResult<IReadOnlyList<WorkflowUser>>.Fail(WorkflowErrorCode.NotFound, "Task not found.");

            var workflow = await _definitions.GetAsync(task.Instance.DefinitionId, cancellationToken);
            var action = _actions.GetTaskActions(task, workflow.GetNode(task.NodeId)).FirstOrDefault(a => a.Key == actionKey);

            IReadOnlyList<WorkflowUser> users = action?.Kind switch
            {
                ActionKinds.Consult => await _directory.FindEligibleUsersAsync(new AssignmentRule { Roles = action.AllowedRoles }, new ZoneRef(), cancellationToken),
                ActionKinds.Transfer => await TransferCandidatesAsync(task, action, cancellationToken),
                _ => Array.Empty<WorkflowUser>()
            };

            return WorkflowResult<IReadOnlyList<WorkflowUser>>.Ok(users
                .Where(u => u.UserId != userId && u.UserId != task.AssignedToId)
                .OrderBy(u => u.DisplayName)
                .ToList());
        }

        // ------------------------------------------------------------------ transfers waiting for approval

        public async Task<IReadOnlyList<TransferRequestDto>> GetTransferRequestsAsync(string subjectId, string userId, CancellationToken cancellationToken = default)
        {
            var instance = await _db.utblWfInstances.AsNoTracking()
                .Where(i => i.SubjectId == subjectId)
                .OrderBy(i => i.CompletedOn != null).ThenByDescending(i => i.StartedOn)
                .FirstOrDefaultAsync(cancellationToken);
            if (instance == null)
                return Array.Empty<TransferRequestDto>();

            // The pending one, and the last decided ones for the history of this screen
            var requests = await _db.utblWfTransferRequests.AsNoTracking()
                .Where(r => r.InstanceId == instance.Id)
                .OrderByDescending(r => r.RequestedOn)
                .Take(5)
                .ToListAsync(cancellationToken);
            var result = new List<TransferRequestDto>();
            foreach (var request in requests)
                result.Add(await ToTransferDtoAsync(request, instance, userId, cancellationToken));
            return result;
        }

        public async Task<IReadOnlyList<TransferRequestDto>> GetTransfersAwaitingAsync(string userId, CancellationToken cancellationToken = default)
        {
            var pending = await _db.utblWfTransferRequests.AsNoTracking()
                .Where(r => r.Status == TransferRequestStatuses.Pending && r.RequestedById != userId
                    && (r.ApproverUserId == userId || r.ApproverMode == TransferApprovalModes.Role))
                .OrderBy(r => r.RequestedOn)
                .Take(200)
                .ToListAsync(cancellationToken);
            var result = new List<TransferRequestDto>();
            foreach (var request in pending)
            {
                var instance = await _db.utblWfInstances.AsNoTracking().FirstAsync(i => i.Id == request.InstanceId, cancellationToken);
                var dto = await ToTransferDtoAsync(request, instance, userId, cancellationToken);
                if (dto.CanDecide)
                    result.Add(dto);
            }
            return result;
        }

        private async Task<TransferRequestDto> ToTransferDtoAsync(utblWfTransferRequest request, utblWfInstance instance, string userId, CancellationToken cancellationToken)
        {
            var dto = new TransferRequestDto
            {
                Id = request.Id,
                SubjectId = instance.SubjectId,
                SubjectNumber = instance.SubjectNumber,
                ActionLabel = request.ActionLabel,
                RequestedById = request.RequestedById,
                RequestedByName = request.RequestedByName,
                RequestedOn = request.RequestedOn,
                Remarks = request.Remarks,
                Changes = WorkflowJson.Deserialize<List<FieldChange>>(request.ChangesJson) ?? new(),
                Status = request.Status,
                ApproverName = request.ApproverUserId == null ? null : (await _directory.GetUserAsync(request.ApproverUserId, cancellationToken))?.DisplayName ?? request.ApproverUserId
            };

            if (request.Status == TransferRequestStatuses.Pending && !string.IsNullOrEmpty(userId) && userId != request.RequestedById)
            {
                if (request.ApproverMode is TransferApprovalModes.User or TransferApprovalModes.Chosen)
                    dto.CanDecide = request.ApproverUserId == userId;
                else
                {
                    var zone = WorkflowEngine.ZoneFromInstance(instance);
                    zone.Values = await _directory.Jurisdictions.InstanceValuesAsync(instance.Id, cancellationToken);
                    dto.CanDecide = await _directory.CanActAsync(userId,
                        new AssignmentRule { Roles = WorkflowEngine.SplitRoles(request.ApproverRoles), JurisdictionLevelId = request.ApproverLevelId }, zone, cancellationToken);
                }
            }
            return dto;
        }

        public async Task<WorkflowResult<IReadOnlyList<WorkflowUser>>> GetTransferApproversAsync(Guid taskId, string actionKey, string userId, CancellationToken cancellationToken = default)
        {
            var task = await LoadTaskAsync(t => t.Id == taskId, cancellationToken);
            if (task == null)
                return WorkflowResult<IReadOnlyList<WorkflowUser>>.Fail(WorkflowErrorCode.NotFound, "Task not found.");
            var workflow = await _definitions.GetAsync(task.Instance.DefinitionId, cancellationToken);
            var action = _actions.GetTaskActions(task, workflow.GetNode(task.NodeId)).FirstOrDefault(a => a.Key == actionKey);
            if (action?.TransferApproval is not { } approval || approval.Mode != TransferApprovalModes.Chosen)
                return WorkflowResult<IReadOnlyList<WorkflowUser>>.Ok(Array.Empty<WorkflowUser>());

            var levelId = string.IsNullOrWhiteSpace(approval.Level) ? null : await _directory.Jurisdictions.LevelIdAsync(approval.Level, WfZoneLevel.State, cancellationToken);
            var zone = WorkflowEngine.ZoneFromInstance(task.Instance);
            zone.Values = await _directory.Jurisdictions.InstanceValuesAsync(task.InstanceId, cancellationToken);
            var users = await _directory.FindEligibleUsersAsync(new AssignmentRule { Roles = approval.Roles, JurisdictionLevelId = levelId }, zone, cancellationToken);
            return WorkflowResult<IReadOnlyList<WorkflowUser>>.Ok(users.Where(u => u.UserId != userId).OrderBy(u => u.DisplayName).ToList());
        }

        /// <summary>The officer who last completed a task at the step (null: nobody yet).</summary>
        private Task<string?> LastOfficerAsync(Guid instanceId, string nodeId, CancellationToken cancellationToken) =>
            _db.utblWfTasks.AsNoTracking()
                .Where(t => t.InstanceId == instanceId && t.NodeId == nodeId && t.Status == WfTaskStatus.Completed && t.CompletedById != null
                    && (t.TaskType == WfTaskType.Official || t.TaskType == WfTaskType.Generate))
                .OrderByDescending(t => t.CompletedOn)
                .Select(t => t.CompletedById)
                .FirstOrDefaultAsync(cancellationToken);

        public async Task<AvailableActionDto?> GetTakeBackActionAsync(string subjectId, string userId, CancellationToken cancellationToken = default)
        {
            var instance = await _db.utblWfInstances.AsNoTracking()
                .FirstOrDefaultAsync(i => i.SubjectId == subjectId && i.CompletedOn == null, cancellationToken);
            if (instance == null || string.IsNullOrEmpty(userId))
                return null;
            var task = await WorkflowReassign.FindTaskAsync(_db.utblWfTasks.AsNoTracking(), instance.Id, cancellationToken);
            if (task == null)
                return null;

            var workflow = await _definitions.GetAsync(instance.DefinitionId, cancellationToken);
            var node = workflow.FindNode(task.NodeId);
            var settings = WorkflowTakeBack.SettingsOf(node);
            if (node == null || settings == null)
                return null;
            var target = await WorkflowTakeBack.TargetAsync(workflow, _db.utblWfTasks.AsNoTracking(), instance, node, settings, cancellationToken);
            if (target == null || !await WorkflowTakeBack.CanTakeBackAsync(_directory, _db.utblWfTasks.AsNoTracking(), userId, settings, task, target, instance, cancellationToken))
                return null;

            var holder = WorkflowReassign.HolderOf(task);
            var holderName = holder == null ? null : (await _directory.GetUserAsync(holder, cancellationToken))?.DisplayName;
            return new AvailableActionDto
            {
                Key = ActionKinds.TakeBack,
                Kind = ActionKinds.TakeBack,
                Label = string.IsNullOrWhiteSpace(settings.Label) ? "Take back" : settings.Label,
                Style = "warning",
                RemarksRequired = true,
                RemarksMode = FieldModes.Required,
                ConfirmMessage = (holder == null ? $"The application waits at {node.Name}" : $"The application is with {holderName ?? "another officer"} at {node.Name}")
                    + $"; it comes back to you at {target.Name}, where you can return it or send it to another officer."
            };
        }

        public async Task<IReadOnlyList<AppointmentDto>> GetAppointmentsAsync(AppointmentQuery query, CancellationToken cancellationToken = default)
        {
            var bookings = _db.utblWfAppointments.AsNoTracking();
            if (!string.IsNullOrEmpty(query.OfficerId))
                bookings = bookings.Where(a => a.OfficerId == query.OfficerId);
            if (!string.IsNullOrEmpty(query.SubjectId))
                bookings = bookings.Where(a => a.SubjectId == query.SubjectId);
            if (query.From is { } from)
                bookings = bookings.Where(a => a.EndsOn > from);
            if (query.To is { } to)
                bookings = bookings.Where(a => a.StartsOn < to);
            if (!query.IncludeCancelled)
                bookings = bookings.Where(a => a.CancelledOn == null);

            var rows = await bookings.OrderBy(a => a.StartsOn).Take(500).ToListAsync(cancellationToken);
            var instanceIds = rows.Select(r => r.InstanceId).Distinct().ToList();
            var definitions = await _db.utblWfInstances.AsNoTracking()
                .Where(i => instanceIds.Contains(i.Id))
                .Select(i => new { i.Id, i.DefinitionId })
                .ToDictionaryAsync(i => i.Id, i => i.DefinitionId, cancellationToken);
            var result = new List<AppointmentDto>();
            foreach (var row in rows)
            {
                string? step = null;
                if (definitions.TryGetValue(row.InstanceId, out var definitionId))
                    step = (await _definitions.GetAsync(definitionId, cancellationToken)).FindNode(row.NodeId)?.Name;
                result.Add(WorkflowAppointments.ToDto(row, step));
            }
            return result;
        }

        /// <summary>
        /// Fills the empty questions of an officer form with their suggested values (IWorkflowFieldSuggestions); the
        /// starting answers stay as they are when the host offers none or cannot work them out.
        /// </summary>
        private async Task<(string? Json, List<string> Fields)> SuggestAsync(utblWfInstance instance, WorkflowState state, string formId,
            IReadOnlyList<FieldSuggestion> suggestions, string? startJson, string? userId, CancellationToken cancellationToken)
        {
            var none = (startJson, new List<string>());
            if (_suggestions == null || suggestions.Count == 0)
                return none;

            System.Text.Json.Nodes.JsonObject answers;
            try
            {
                answers = string.IsNullOrWhiteSpace(startJson) ? new() : System.Text.Json.Nodes.JsonNode.Parse(startJson) as System.Text.Json.Nodes.JsonObject ?? new();
            }
            catch (JsonException)
            {
                return none;
            }
            var wanted = suggestions
                .Where(s => !string.IsNullOrWhiteSpace(s.Field) && !string.IsNullOrWhiteSpace(s.Formula) && IsEmptyAnswer(answers[s.Field.Trim()]))
                .ToList();
            if (wanted.Count == 0)
                return none;

            var serviceCode = instance.Service?.Code ?? await _db.utblWfServices.AsNoTracking()
                .Where(s => s.Id == instance.ServiceId).Select(s => s.Code).FirstOrDefaultAsync(cancellationToken) ?? string.Empty;
            var values = await _suggestions.SuggestAsync(new WorkflowSuggestionContext
            {
                InstanceId = instance.Id,
                SubjectId = instance.SubjectId,
                ServiceCode = serviceCode,
                FormId = formId,
                Suggestions = wanted,
                Reports = state.Reports,
                UserId = userId
            }, cancellationToken);

            var filled = new List<string>();
            foreach (var suggestion in wanted)
            {
                var field = suggestion.Field.Trim();
                if (values.TryGetValue(field, out var value) && value != null)
                {
                    answers[field] = value.DeepClone();
                    filled.Add(field);
                }
            }
            return filled.Count == 0 ? none : (answers.ToJsonString(), filled);
        }

        private static bool IsEmptyAnswer(System.Text.Json.Nodes.JsonNode? answer) =>
            answer == null || (answer is System.Text.Json.Nodes.JsonValue value && value.TryGetValue<string>(out var text) && string.IsNullOrWhiteSpace(text));

        public async Task<AvailableActionDto?> GetReassignActionAsync(string subjectId, string userId, CancellationToken cancellationToken = default)
        {
            var target = await ReassignTargetAsync(subjectId, userId, cancellationToken);
            if (target == null)
                return null;

            var (task, node, settings) = target.Value;
            var holder = WorkflowReassign.HolderOf(task);
            var holderName = holder == null ? null : (await _directory.GetUserAsync(holder, cancellationToken))?.DisplayName;
            return new AvailableActionDto
            {
                Key = ActionKinds.Reassign,
                Kind = ActionKinds.Reassign,
                Label = string.IsNullOrWhiteSpace(settings.Label) ? "Reassign" : settings.Label,
                Style = "secondary",
                RemarksMode = FieldModes.Optional,
                ConfirmMessage = holder == null
                    ? $"The application waits at {node.Name}; it goes straight to the officer you choose."
                    : $"The application is with {holderName ?? "another officer"} at {node.Name}; it moves to the officer you choose."
            };
        }

        public async Task<WorkflowResult<IReadOnlyList<WorkflowUser>>> GetReassignCandidatesAsync(string subjectId, string userId, CancellationToken cancellationToken = default)
        {
            var target = await ReassignTargetAsync(subjectId, userId, cancellationToken);
            if (target == null)
                return WorkflowResult<IReadOnlyList<WorkflowUser>>.Fail(WorkflowErrorCode.Forbidden, "You cannot reassign this application.");

            var task = target.Value.Task;
            var holder = WorkflowReassign.HolderOf(task);
            var users = await _directory.FindEligibleUsersAsync(WorkflowEngine.RuleFromTask(task), WorkflowEngine.ZoneFromTask(task), cancellationToken);
            return WorkflowResult<IReadOnlyList<WorkflowUser>>.Ok(users
                .Where(u => u.UserId != holder)
                .OrderBy(u => u.DisplayName)
                .ToList());
        }

        /// <summary>The open officer task the user may reassign (not one they hold themselves), or null.</summary>
        private async Task<(utblWfTask Task, WorkflowNode Node, ReassignParams Settings)?> ReassignTargetAsync(string subjectId, string userId,
            CancellationToken cancellationToken)
        {
            var instance = await _db.utblWfInstances.AsNoTracking()
                .FirstOrDefaultAsync(i => i.SubjectId == subjectId && i.CompletedOn == null, cancellationToken);
            if (instance == null)
                return null;

            var task = await WorkflowReassign.FindTaskAsync(_db.utblWfTasks.AsNoTracking(), instance.Id, cancellationToken);
            if (task == null || WorkflowReassign.HolderOf(task) == userId)
                return null;

            var workflow = await _definitions.GetAsync(instance.DefinitionId, cancellationToken);
            var node = workflow.FindNode(task.NodeId);
            var settings = WorkflowReassign.SettingsOf(node);
            if (node == null || settings == null || !await WorkflowReassign.CanReassignAsync(_directory, userId, settings, task, cancellationToken))
                return null;

            return (task, node, settings);
        }

        private async Task<IReadOnlyList<WorkflowUser>> TransferCandidatesAsync(utblWfTask task, ActionDefinition action, CancellationToken cancellationToken)
        {
            var (rule, zone) = await WorkflowEngine.TransferRuleAsync(_directory, task, action, cancellationToken);
            return await _directory.FindEligibleUsersAsync(rule, zone, cancellationToken);
        }

        public async Task<IReadOnlyDictionary<string, SubjectWorkflowSummaryDto>> GetSubjectSummariesAsync(IReadOnlyCollection<string> subjectIds, string userId, CancellationToken cancellationToken = default)
        {
            var result = new Dictionary<string, SubjectWorkflowSummaryDto>();
            if (subjectIds.Count == 0)
                return result;

            var ids = subjectIds.Distinct().ToList();
            var instances = await _db.utblWfInstances
                .AsNoTracking()
                .Where(i => ids.Contains(i.SubjectId))
                .Select(i => new { i.Id, i.ServiceId, ServiceCode = i.Service.Code, i.DefinitionId, i.SubjectId, i.Status, i.StatusId, i.CurrentNodeName, i.IsApproved, i.CompletedOn, i.StartedOn })
                .ToListAsync(cancellationToken);
            var definitionOf = instances.ToDictionary(i => i.Id, i => i.DefinitionId);

            // Active instance first, otherwise the latest one
            foreach (var instance in instances
                .OrderBy(i => i.CompletedOn != null)
                .ThenByDescending(i => i.StartedOn))
            {
                if (result.ContainsKey(instance.SubjectId))
                    continue;
                var shown = await ShownStatusAsync(instance.Status, instance.StatusId, instance.ServiceId, cancellationToken);
                result[instance.SubjectId] = new SubjectWorkflowSummaryDto
                {
                    SubjectId = instance.SubjectId,
                    InstanceId = instance.Id,
                    ServiceCode = instance.ServiceCode,
                    Status = instance.Status,
                    StatusId = shown.Id,
                    StatusName = shown.Name,
                    StatusColor = shown.Color,
                    CurrentNodeName = instance.CurrentNodeName,
                    IsApproved = instance.IsApproved,
                    IsFinished = instance.CompletedOn != null
                };
            }

            var activeIds = result.Values.Where(s => !s.IsFinished).Select(s => s.InstanceId).ToList();
            if (activeIds.Count == 0)
                return result;

            var openTasks = await _db.utblWfTasks
                .AsNoTracking()
                .Where(t => activeIds.Contains(t.InstanceId) && (t.Status == WfTaskStatus.Pending || t.Status == WfTaskStatus.Claimed))
                .OrderBy(t => t.CreatedOn)
                .ToListAsync(cancellationToken);
            if (openTasks.Count == 0)
                return result;

            var access = await _directory.GetUserAccessAsync(userId, cancellationToken);
            var bySubject = result.Values.Where(s => !s.IsFinished).ToDictionary(s => s.InstanceId);
            var now = DateTime.UtcNow;

            foreach (var group in openTasks.GroupBy(t => t.InstanceId))
            {
                var summary = bySubject[group.Key];
                var mine = group.FirstOrDefault(t => t.AssignedToId == userId || t.ClaimedById == userId);
                var pool = mine == null ? group.FirstOrDefault(t => IsInPoolOf(t, access)) : null;
                var task = mine ?? pool;
                if (task == null)
                    continue;

                summary.MyTaskId = task.Id;
                summary.MyTaskType = task.TaskType;
                summary.IsOverdue = task.DueOn != null && task.DueOn < now;

                if (task.TaskType == WfTaskType.External)
                {
                    var node = (await _definitions.GetAsync(definitionOf[task.InstanceId], cancellationToken)).FindNode(task.NodeId);
                    if (node?.Type == NodeTypes.WaitForEvent)
                        summary.WaitingForEvent = WorkflowJson.ReadParams<WaitForEventParams>(node.Params).EventKey.ToLowerInvariant();
                }
            }

            return result;
        }

        /// <summary>Composable officer queue query. All query sources must belong to the same EF context.
        /// The host still supplies its own permission-filtered applications query.</summary>
        public static async Task<IQueryable<utblWfTask>> GetApplicationQueueOfficerTasksAsync(
            IQueryable<utblWfTask> tasks, IQueryable<utblWfInstance> instances,
            IQueryable<string> visibleSubjectIds, PostingAwareDirectory directory,
            WorkflowDefinitionCache definitions, string userId, CancellationToken cancellationToken = default)
        {
            var access = await directory.GetUserAccessAsync(userId, cancellationToken);
            var open = tasks.Where(t => t.Status == WfTaskStatus.Pending || t.Status == WfTaskStatus.Claimed);
            var poolIds = EligiblePoolTasks(open, access).Select(t => t.Id);

            // Only evaluate special Wait-for-Event officer buttons at configured nodes.
            // Most event nodes (including ordinary online payment) have no such buttons.
            var waits = from t in open
                        join i in instances on t.InstanceId equals i.Id
                        where i.CompletedOn == null && i.ApplicantUserId != userId &&
                              t.TaskType == WfTaskType.External && !t.IsTimer &&
                              t.AssignedToId != userId && visibleSubjectIds.Contains(i.SubjectId)
                        select new { Task = t, Instance = i };
            var nodes = await waits.Select(x => new { x.Instance.DefinitionId, x.Task.NodeId })
                .Distinct().ToListAsync(cancellationToken);

            var waitIds = new List<Guid>();
            foreach (var group in nodes.GroupBy(x => x.DefinitionId))
            {
                var workflow = await definitions.GetAsync(group.Key, cancellationToken);
                foreach (var item in group)
                {
                    var node = workflow.FindNode(item.NodeId);
                    if (node == null || node.Type != NodeTypes.WaitForEvent) continue;
                    var settings = WorkflowJson.ReadParams<WaitForEventParams>(node.Params);
                    if (settings.OfficerActions.Count == 0 ||
                        !settings.OfficerRoles.Any(r => !string.IsNullOrWhiteSpace(r)))
                        continue;

                    var rows = await waits.Where(x => x.Instance.DefinitionId == group.Key && x.Task.NodeId == item.NodeId)
                        .Select(x => new { x.Task.Id, x.Instance }).ToListAsync(cancellationToken);
                    foreach (var row in rows)
                        if (await WorkflowWaitOfficers.CanActAsync(directory, node, row.Instance,
                                await directory.Jurisdictions.InstanceValuesAsync(row.Instance.Id, cancellationToken),
                                userId, cancellationToken))
                            waitIds.Add(row.Id);
                }
            }

            return open.Where(t =>
                ((t.TaskType == WfTaskType.Consult || t.TaskType == WfTaskType.External)
                    && t.AssignedToId == userId && !t.IsTimer) ||
                ((t.TaskType == WfTaskType.Official || t.TaskType == WfTaskType.Generate)
                    && (t.AssignedToId == userId || (t.AssignedToId == null && t.ClaimedById == userId))) ||
                poolIds.Contains(t.Id) || waitIds.Contains(t.Id));
        }

        /// <summary>In-memory twin of <see cref="PoolTasksAsync"/> for an already loaded task.</summary>
        private static bool IsInPoolOf(utblWfTask task, WorkflowUserAccess access)
        {
            if (task.Status != WfTaskStatus.Pending || task.AssignedToId != null || task.ClaimedById != null
                || task.TaskType is not (WfTaskType.Official or WfTaskType.Generate))
                return false;

            var roles = WorkflowEngine.SplitRoles(task.AssignedRoles);
            if (roles.Count > 0 && !roles.Any(access.Roles.Contains))
                return false;
            if (task.AssignedPermission != null && !access.Permissions.Contains(task.AssignedPermission))
                return false;
            if (!WorkflowPostings.Matches(access.Postings, WorkflowEngine.SplitIds(task.AssignedOrgUnits), WorkflowEngine.SplitIds(task.AssignedDesignations)))
                return false;

            // Jurisdiction: mapped to the task's value, a value above it, or the whole state
            if (task.JurisdictionLevelId != null)
                return access.AllJurisdictions
                    || (task.JurisdictionPath != null && access.JurisdictionValueIds.Any(v => task.JurisdictionPath.Contains($"|{v}|")));

            // Tasks from before jurisdiction levels (until the sync fills them in)
            return task.ZoneLevel switch
            {
                WfZoneLevel.State => true,
                WfZoneLevel.District => task.DistrictID != null && access.DistrictIds.Contains(task.DistrictID.Value),
                WfZoneLevel.Block => task.BlockID != null && access.BlockIds.Contains(task.BlockID.Value),
                WfZoneLevel.GPU => task.GPUID != null && access.GpuIds.Contains(task.GPUID.Value),
                _ => false
            };
        }

        public async Task<WorkflowResult<InstanceSummaryDto>> GetInstanceBySubjectAsync(string subjectId, CancellationToken cancellationToken = default)
        {
            var instance = await _db.utblWfInstances
                .AsNoTracking()
                .Include(i => i.Service)
                .Include(i => i.Definition)
                .Where(i => i.SubjectId == subjectId)
                .OrderBy(i => i.CompletedOn != null)
                .ThenByDescending(i => i.StartedOn)
                .FirstOrDefaultAsync(cancellationToken);

            if (instance == null)
                return WorkflowResult<InstanceSummaryDto>.Fail(WorkflowErrorCode.NotFound, "No workflow exists for this application.");

            var now = DateTime.UtcNow;
            var openTasks = await ProjectInboxItems(OpenTasks(_db.utblWfTasks.AsNoTracking()).Where(t => t.InstanceId == instance.Id), now)
                .ToListAsync(cancellationToken);
            var state = WorkflowJson.Deserialize<WorkflowState>(instance.StateJson) ?? new WorkflowState();
            var shown = await ShownStatusAsync(instance.Status, instance.StatusId, instance.ServiceId, cancellationToken);

            return WorkflowResult<InstanceSummaryDto>.Ok(new InstanceSummaryDto
            {
                InstanceId = instance.Id,
                ApplicantUserId = instance.ApplicantUserId,
                ServiceCode = instance.Service.Code,
                ServiceName = instance.Service.Name,
                DefinitionId = instance.DefinitionId,
                DefinitionCode = instance.Definition.Code,
                DefinitionVersion = instance.Definition.Version,
                SubjectId = instance.SubjectId,
                SubjectNumber = instance.SubjectNumber,
                Status = instance.Status,
                StatusName = shown.Name,
                StatusColor = shown.Color,
                CurrentNodeId = instance.CurrentNodeId,
                CurrentNodeName = instance.CurrentNodeName,
                IsApproved = instance.IsApproved,
                ApprovedOn = instance.ApprovedOn,
                ApprovedById = instance.ApprovedById,
                StartedOn = instance.StartedOn,
                CompletedOn = instance.CompletedOn,
                OpenTasks = openTasks,
                VisitedNodeIds = state.Visited
            });
        }

        public async Task<IReadOnlyList<TimelineEntryDto>> GetTimelineAsync(string subjectId, CancellationToken cancellationToken = default)
        {
            var rows = await _db.utblWfAuditLogs
                .AsNoTracking()
                .Where(a => a.Instance.SubjectId == subjectId)
                .OrderBy(a => a.PerformedOn).ThenBy(a => a.Id)
                .Select(a => new
                {
                    Entry = new TimelineEntryDto
                    {
                        Id = a.Id,
                        EventType = a.EventType,
                        FromNodeId = a.FromNodeId,
                        ToNodeId = a.ToNodeId,
                        ActionKey = a.ActionKey,
                        ActionLabel = a.ActionLabel,
                        StatusAfter = a.StatusAfter,
                        ActorId = a.ActorId,
                        ActorName = a.ActorName,
                        ActorType = a.ActorType,
                        Remarks = a.Remarks,
                        PerformedOn = a.PerformedOn
                    },
                    a.DataJson
                })
                .ToListAsync(cancellationToken);

            foreach (var row in rows.Where(r => !string.IsNullOrEmpty(r.DataJson)))
            {
                var extra = WorkflowJson.Deserialize<AuditDataDto>(row.DataJson);
                row.Entry.Document = extra?.Document;
                row.Entry.StageForm = extra?.StageForm;
                row.Entry.Changes = extra?.Changes;
            }
            return rows.Select(r => r.Entry).ToList();
        }

        // ------------------------------------------------------------------ helpers

        /// <summary>The answers last saved for a step's form on this application (e.g. before it was returned), if any.</summary>
        private async Task<string?> LastStageFormAsync(Guid instanceId, string nodeId, string formId, CancellationToken cancellationToken)
        {
            var recent = await _db.utblWfAuditLogs
                .AsNoTracking()
                .Where(a => a.InstanceId == instanceId && a.FromNodeId == nodeId && a.DataJson != null)
                .OrderByDescending(a => a.Id)
                .Select(a => a.DataJson)
                .Take(20)
                .ToListAsync(cancellationToken);

            return recent
                .Select(json => WorkflowJson.Deserialize<AuditDataDto>(json)?.StageForm)
                .FirstOrDefault(f => f != null && f.FormId == formId)?.DataJson;
        }

        private Task<utblWfTask?> LoadTaskAsync(Expression<Func<utblWfTask, bool>> predicate, CancellationToken cancellationToken) =>
            _db.utblWfTasks
                .AsNoTracking()
                .Include(t => t.Instance).ThenInclude(i => i.Service)
                .FirstOrDefaultAsync(predicate, cancellationToken);

        private async Task<TaskDetailDto> BuildDetailAsync(utblWfTask task, string userId, CancellationToken cancellationToken)
        {
            var workflow = await _definitions.GetAsync(task.Instance.DefinitionId, cancellationToken);
            var node = workflow.GetNode(task.NodeId);
            var state = WorkflowJson.Deserialize<WorkflowState>(task.Instance.StateJson) ?? new WorkflowState();

            var isOpen = task.Status is WfTaskStatus.Pending or WfTaskStatus.Claimed;
            var canAct = isOpen && await CanActAsync(task, userId, cancellationToken);

            var detail = new TaskDetailDto
            {
                Task = ToInboxItem(task, DateTime.UtcNow),
                CanAct = canAct,
                EditableFields = WorkflowJson.Deserialize<List<string>>(task.ReturnedFieldsJson) ?? new List<string>(),
                PaymentOnly = task.TaskType == WfTaskType.Applicant && state.ApplicantReturn?.PaymentOnly == true
            };

            switch (node.Type)
            {
                case NodeTypes.Review when task.TaskType == WfTaskType.Official:
                    var review = WorkflowJson.ReadParams<ReviewParams>(node.Params);
                    detail.VerifiesOfflinePayments = review.VerifiesOfflinePayments;
                    detail.OfflinePaymentPurpose = string.IsNullOrWhiteSpace(review.OfflinePaymentPurpose) ? null : review.OfflinePaymentPurpose.Trim();
                    detail.FeeAssessment = string.IsNullOrWhiteSpace(review.FeeAssessment?.Purpose) ? null : review.FeeAssessment;
                    detail.StageFormId = string.IsNullOrWhiteSpace(review.StageFormId) ? null : review.StageFormId;
                    detail.StageFormTitle = review.StageFormTitle;
                    detail.FormAccess = review.FormAccess;
                    if (review.DocumentChecks is { } checks)
                    {
                        // On a step officers pull from, documents are checked once the application is pulled
                        var needsPull = WorkflowActionCatalog.NeedsPull(task, node);
                        detail.DocumentChecks = new DocumentChecksDto
                        {
                            CanCheck = canAct && !needsPull,
                            ProblemRemarksRequired = checks.ProblemRemarksRequired,
                            Statuses = checks.StatusesOrDefault.ToList(),
                            Documents = await DocumentsAsync(task.Instance, workflow, node, checks, cancellationToken)
                        };
                        detail.DocumentChecks.Notice = canAct && needsPull
                            ? "Pull the application to check its documents."
                            : detail.DocumentChecks.CanCheck ? ReuploadNotice(detail.DocumentChecks.Documents, _actions.GetTaskActions(task, node)) : null;
                    }
                    if (review.FormAccess == "editable" && detail.EditableFields.Count == 0)
                        detail.EditableFields = review.EditableFields;
                    if (detail.StageFormId != null)
                    {
                        detail.StageFormDataJson = await LastStageFormAsync(task.InstanceId, node.Id, detail.StageFormId, cancellationToken)
                            ?? (review.StageFormFromApplication ? await ApplicationAnswersAsync(task.Instance, detail.StageFormId, review.StageFormMappings, cancellationToken) : null);
                        if (canAct && review.StageFormSuggestions.Count > 0)
                            (detail.StageFormDataJson, detail.StageFormSuggestedFields) = await SuggestAsync(task.Instance, state, detail.StageFormId,
                                review.StageFormSuggestions, detail.StageFormDataJson, userId, cancellationToken);
                        detail.StageFormRoles = await _forms.GetStageFormRolesAsync(detail.StageFormId, cancellationToken);
                        var mine = detail.StageFormRoles is { Count: > 0 } ? (await _directory.GetUserAccessAsync(userId, cancellationToken)).Roles : null;
                        detail.CanFillStageForm = detail.StageFormRoles != null
                            && (detail.StageFormRoles.Count == 0 || detail.StageFormRoles.Any(r => mine!.Contains(r, StringComparer.OrdinalIgnoreCase)));
                    }
                    break;
                case NodeTypes.ApplicantAction:
                    var applicant = WorkflowJson.ReadParams<ApplicantActionParams>(node.Params);
                    detail.Instructions = string.IsNullOrWhiteSpace(applicant.Instructions)
                        ? ApplicantActionHandler.DefaultInstructions(applicant)
                        : applicant.Instructions;
                    detail.ApplicantKind = applicant.Kind;
                    if (detail.EditableFields.Count == 0)
                        detail.EditableFields = applicant.EditableFields;
                    break;
                case NodeTypes.WaitForEvent:
                    var wait = WorkflowJson.ReadParams<WaitForEventParams>(node.Params);
                    detail.Instructions = string.IsNullOrWhiteSpace(wait.Instructions) ? $"Waiting for: {wait.Label}" : wait.Instructions;
                    detail.WaitingForEvent = wait.EventKey.ToLowerInvariant();
                    break;
                case NodeTypes.WaitPeriod:
                    var period = WorkflowJson.ReadParams<WaitPeriodParams>(node.Params);
                    detail.Instructions = WaitPeriodMessage(period, task.ElapsesOn);
                    break;
                case NodeTypes.GenerateDocument:
                    var generate = WorkflowJson.ReadParams<GenerateDocumentParams>(node.Params);
                    detail.DocumentLabel = generate.DocumentLabel;
                    detail.GenerateCustom = generate.Custom?.IsEmpty == false ? generate.Custom : null;
                    break;
            }

            if (task.TaskType == WfTaskType.Consult)
            {
                detail.LastRemarks = task.Remarks;
                detail.LastRemarksAction = "Marked for remarks";
            }
            else
            {
                // The remarks of the action that produced this task (audit is written just before the task)
                var cutoff = task.CreatedOn.AddSeconds(2);
                var last = await _db.utblWfAuditLogs
                    .AsNoTracking()
                    .Where(a => a.InstanceId == task.InstanceId && a.Remarks != null && a.Remarks != "" && a.PerformedOn <= cutoff)
                    .OrderByDescending(a => a.PerformedOn).ThenByDescending(a => a.Id)
                    .Select(a => new { a.Remarks, a.ActorName, a.ActionLabel })
                    .FirstOrDefaultAsync(cancellationToken);
                detail.LastRemarks = last?.Remarks;
                detail.LastRemarksBy = last?.ActorName;
                detail.LastRemarksAction = last?.ActionLabel;
            }

            if (canAct)
                detail.Actions = await BuildActionsAsync(task, node, workflow, state, cancellationToken);

            return detail;
        }

        private static IQueryable<utblWfTask> OpenTasks(IQueryable<utblWfTask> tasks) =>
            tasks.Where(t => t.Status == WfTaskStatus.Pending || t.Status == WfTaskStatus.Claimed || t.Status == WfTaskStatus.Waiting);

        /// <summary>Unassigned officer tasks whose role/permission/zone rule the user satisfies.</summary>
        private async Task<IQueryable<utblWfTask>> PoolTasksAsync(IQueryable<utblWfTask> tasks, string userId, CancellationToken cancellationToken)
        {
            var access = await _directory.GetUserAccessAsync(userId, cancellationToken);
            return EligiblePoolTasks(tasks, access);
        }

        // Same pool rules for the inbox and the application queue. No second copy of role/jurisdiction logic.
        private static IQueryable<utblWfTask> EligiblePoolTasks(IQueryable<utblWfTask> tasks, WorkflowUserAccess access)
        {
            var permissions = access.Permissions.ToList();
            var districts = access.DistrictIds.ToList();
            var blocks = access.BlockIds.ToList();
            var gpus = access.GpuIds.ToList();

            return tasks
                .Where(t => t.Status == WfTaskStatus.Pending && t.AssignedToId == null && t.ClaimedById == null
                    && (t.TaskType == WfTaskType.Official || t.TaskType == WfTaskType.Generate))
                .Where(RolesPredicate(access.Roles))
                .Where(t => t.AssignedPermission == null || permissions.Contains(t.AssignedPermission))
                .Where(JurisdictionPredicate(access))
                .Where(t => t.JurisdictionLevelId != null
                    || t.ZoneLevel == WfZoneLevel.State
                    || (t.ZoneLevel == WfZoneLevel.District && t.DistrictID != null && districts.Contains(t.DistrictID.Value))
                    || (t.ZoneLevel == WfZoneLevel.Block && t.BlockID != null && blocks.Contains(t.BlockID.Value))
                    || (t.ZoneLevel == WfZoneLevel.GPU && t.GPUID != null && gpus.Contains(t.GPUID.Value)))
                .Where(PostingsPredicate(access.Postings));
        }

        /// <summary>
        /// t => no jurisdiction level (older tasks: the zone check) || the whole state || the task's path contains one of
        /// the user's values ("|v|").
        /// </summary>
        private static Expression<Func<utblWfTask, bool>> JurisdictionPredicate(WorkflowUserAccess access)
        {
            if (access.AllJurisdictions)
                return t => true;

            var task = Expression.Parameter(typeof(utblWfTask), "t");
            var level = Expression.Property(task, nameof(utblWfTask.JurisdictionLevelId));
            var path = Expression.Property(task, nameof(utblWfTask.JurisdictionPath));
            var contains = typeof(string).GetMethod(nameof(string.Contains), new[] { typeof(string) })!;

            Expression body = Expression.Equal(level, Expression.Constant(null, typeof(int?)));
            if (access.JurisdictionValueIds.Count > 0)
            {
                Expression covered = Expression.Constant(false);
                foreach (var valueId in access.JurisdictionValueIds.Distinct().Take(500))
                    covered = Expression.OrElse(covered, Expression.Call(path, contains, Expression.Constant($"|{valueId}|")));
                body = Expression.OrElse(body, Expression.AndAlso(Expression.NotEqual(path, Expression.Constant(null, typeof(string))), covered));
            }
            return Expression.Lambda<Func<utblWfTask, bool>>(body, task);
        }

        /// <summary>
        /// t => (no unit and no designation rule) || any posting p of the user satisfies both parts:
        /// (t.AssignedOrgUnits == null || contains "|p.unit|") &amp;&amp; (t.AssignedDesignations == null || contains "|p.designation|").
        /// </summary>
        private static Expression<Func<utblWfTask, bool>> PostingsPredicate(IReadOnlyList<UserPostingRef> postings)
        {
            var task = Expression.Parameter(typeof(utblWfTask), "t");
            var units = Expression.Property(task, nameof(utblWfTask.AssignedOrgUnits));
            var designations = Expression.Property(task, nameof(utblWfTask.AssignedDesignations));
            var contains = typeof(string).GetMethod(nameof(string.Contains), new[] { typeof(string) })!;
            var none = Expression.Constant(null, typeof(string));

            Expression Part(MemberExpression property, int? id) => id == null
                ? Expression.Equal(property, none)
                : Expression.OrElse(Expression.Equal(property, none), Expression.Call(property, contains, Expression.Constant($"|{id}|")));

            Expression body = Expression.AndAlso(Expression.Equal(units, none), Expression.Equal(designations, none));
            foreach (var posting in postings.Distinct())
                body = Expression.OrElse(body, Expression.AndAlso(Part(units, posting.OrgUnitId), Part(designations, posting.DesignationId)));

            return Expression.Lambda<Func<utblWfTask, bool>>(body, task);
        }

        /// <summary>t => t.AssignedRoles == null || t.AssignedRoles.Contains("|r1|") || ...</summary>
        private static Expression<Func<utblWfTask, bool>> RolesPredicate(IReadOnlyList<string> roles)
        {
            var task = Expression.Parameter(typeof(utblWfTask), "t");
            var property = Expression.Property(task, nameof(utblWfTask.AssignedRoles));
            var contains = typeof(string).GetMethod(nameof(string.Contains), new[] { typeof(string) })!;

            Expression body = Expression.Equal(property, Expression.Constant(null, typeof(string)));
            foreach (var role in roles)
                body = Expression.OrElse(body, Expression.Call(property, contains, Expression.Constant($"|{role}|")));

            return Expression.Lambda<Func<utblWfTask, bool>>(body, task);
        }

        private async Task<bool> CanActAsync(utblWfTask task, string userId, CancellationToken cancellationToken)
        {
            if (task.TaskType is WfTaskType.Applicant or WfTaskType.External or WfTaskType.Consult)
                return task.AssignedToId == userId;

            if (task.AssignedToId != null)
                return task.AssignedToId == userId;

            if (task.ClaimedById != null)
                return task.ClaimedById == userId;

            return await _directory.CanActAsync(userId, WorkflowEngine.RuleFromTask(task), WorkflowEngine.ZoneFromTask(task), cancellationToken);
        }

        /// <summary>
        /// The report form's starting answers from the application's (same names, top level, a list with its rows, then
        /// the step's or button's mappings for questions named differently); null when nothing matches.
        /// </summary>
        private async Task<string?> ApplicationAnswersAsync(utblWfInstance instance, string formId, IReadOnlyList<PrefillMapping> mappings,
            CancellationToken cancellationToken)
        {
            var dataJson = (await _subjects.GetSubjectAsync(instance.SubjectId, cancellationToken))?.DataJson;
            if (string.IsNullOrWhiteSpace(dataJson))
                return null;
            return WorkflowPrefill.Build(dataJson, await _forms.GetFieldsAsync(formId, cancellationToken), mappings);
        }

        /// <summary>
        /// Marking a document for re-upload does not send it yet: the officer's return (or hold) button does. Names that
        /// button, or says the step has none. Null while nothing is marked.
        /// </summary>
        private static string? ReuploadNotice(IReadOnlyList<DocumentCheckItemDto> documents, IReadOnlyList<ActionDefinition> actions)
        {
            var marked = documents.Count(d => d.Status != null && !d.Ok);
            if (marked == 0)
                return null;
            var what = marked == 1 ? "1 document is marked for re-upload" : $"{marked} documents are marked for re-upload";
            var buttons = actions.Where(WorkflowActionCatalog.SendsBackDocuments).Select(a => $"'{a.Label}'").Distinct().ToList();
            return buttons.Count == 0
                ? $"{what}, but this step has no button that returns the application to the applicant, so it cannot be sent yet."
                : $"{what}. {(marked == 1 ? "It reaches" : "They reach")} the applicant when you click {string.Join(" or ", buttons)}.";
        }

        private async Task<List<DocumentCheckItemDto>> DocumentsAsync(utblWfInstance instance, CompiledWorkflow workflow, WorkflowNode node,
            DocumentCheckParams checks, CancellationToken cancellationToken) =>
            await WorkflowDocumentChecks.ListAsync(_db, _forms, instance, (await _subjects.GetSubjectAsync(instance.SubjectId, cancellationToken))?.DataJson,
                workflow, node, checks, cancellationToken);

        private async Task<List<AvailableActionDto>> BuildActionsAsync(utblWfTask task, WorkflowNode node, CompiledWorkflow workflow, WorkflowState state,
            CancellationToken cancellationToken, IReadOnlyList<ActionDefinition>? actions = null)
        {
            var result = new List<AvailableActionDto>();
            var context = ConditionContext(task.Instance, state, cancellationToken);
            var checks = node.Type == NodeTypes.Review ? WorkflowJson.ReadParams<ReviewParams>(node.Params).DocumentChecks : null;
            List<DocumentCheckItemDto>? documents = null;
            foreach (var action in actions ?? _actions.GetTaskActions(task, node))
            {
                if (!await AllowsAsync(action.Condition, context))
                    continue;

                // Offered but disabled until it may be taken (the engine checks the same when it is pressed)
                string? blocked = null;
                if (action.EnabledWhen != null && !await AllowsAsync(action.EnabledWhen, context))
                    blocked = string.IsNullOrWhiteSpace(action.EnabledWhenMessage) ? $"'{action.Label}' is not available yet for this application." : action.EnabledWhenMessage.Trim();
                if (blocked == null && checks != null && (action.RequireDocumentsVerified || action.ReturnCheckedDocuments))
                {
                    documents ??= await DocumentsAsync(task.Instance, workflow, node, checks, cancellationToken);
                    if (action.RequireDocumentsVerified)
                        blocked = WorkflowDocumentChecks.NotVerified(documents);
                    else if (action.Kind is ActionKinds.Applicant or ActionKinds.Hold && documents.All(d => d.Status == null || d.Ok))
                        blocked = "Mark the documents that need replacing (a status that is not Verified) first.";
                }
                if (blocked == null && action.Kind != ActionKinds.OpenPage)
                    blocked = WorkflowActionCatalog.MissingDocumentReport(action.Document, state, action.Label);

                var dto = new AvailableActionDto
                {
                    Key = action.Key,
                    Kind = action.Kind,
                    Label = action.Label,
                    Style = action.Style,
                    RemarksRequired = WorkflowActionCatalog.RemarksMode(workflow, node.Id, action) == FieldModes.Required,
                    RemarksMode = WorkflowActionCatalog.RemarksMode(workflow, node.Id, action),
                    DocumentMode = action.Kind == ActionKinds.OpenPage ? FieldModes.Hidden : WorkflowActionCatalog.DocumentMode(action.Document),
                    DocumentLabel = action.Document?.Label,
                    DocumentReportFormId = action.Kind == ActionKinds.OpenPage ? null : WorkflowActionCatalog.DocumentReportFormId(action.Document),
                    ThenAction = string.IsNullOrWhiteSpace(action.ThenAction) ? null : action.ThenAction,
                    OwnFormSaved = !string.IsNullOrWhiteSpace(action.FormId)
                        && state.Reports.Keys.Any(k => string.Equals(k, action.FormId, StringComparison.OrdinalIgnoreCase)),
                    PickFields = action.PickFields,
                    PickableFields = action.PickFields ? action.PickableFields : new List<string>(),
                    StageFormMode = WorkflowActionCatalog.StageFormMode(node, action),
                    FormId = string.IsNullOrWhiteSpace(action.FormId) ? null : action.FormId,
                    FormTitle = string.IsNullOrWhiteSpace(action.FormId) ? null : action.FormTitle,
                    FinalApproval = action.FinalApproval,
                    ConfirmMessage = action.ConfirmMessage,
                    AllowedRoles = action.AllowedRoles,
                    PageUrl = action.Kind == ActionKinds.OpenPage ? action.PageUrl : null,
                    Custom = action.Kind == ActionKinds.OpenPage || action.Custom?.IsEmpty != false ? null : action.Custom,
                    BlockedReason = blocked,
                    RemarksMinLength = action.RemarksMinLength is > 0 ? action.RemarksMinLength : null,
                    Otp = action.Otp == null || action.Kind == ActionKinds.OpenPage ? null : new ActionOtpDto
                    {
                        Channel = string.IsNullOrWhiteSpace(action.Otp.Channel) ? null : action.Otp.Channel.Trim(),
                        Length = action.Otp.LengthOrDefault,
                        Characters = action.Otp.CharactersOrDefault,
                        ValidMinutes = action.Otp.ValidMinutesOrDefault,
                        ResendSeconds = action.Otp.ResendSecondsOrDefault
                    }
                };

                if (action.Kind == ActionKinds.Sender && state.ReturnStack.Count == 0)
                    continue; // nothing to return to yet

                if (action.Kind == ActionKinds.Jurisdiction)
                {
                    var instance = task.Instance;

                    // The levels it may change (any, across hierarchies) with the values now; the dialog's choices
                    var jurisdictions = _directory.Jurisdictions;
                    var held = await jurisdictions.InstanceValuesAsync(instance.Id, cancellationToken);
                    var allowed = await jurisdictions.TransferLevelsAsync(action.TransferLevels,
                        await jurisdictions.RoutingMapAsync(instance.Service, cancellationToken), cancellationToken, action.TransferLevelsAbove != false,
                        action.TransferLevelsBelow != false ? held.Keys.ToList() : null);
                    dto.TransferLevels = await jurisdictions.TransferLevelDtosAsync(allowed, held, cancellationToken);
                    dto.ApprovalMode = action.TransferApproval?.Mode ?? TransferApprovalModes.None;
                }

                if (action.Kind == ActionKinds.ChooseStep)
                {
                    dto.TargetSteps = WorkflowActionCatalog.GetChooseStepTargets(workflow, state, node, action);
                    if (dto.TargetSteps.Count == 0)
                        continue;
                }

                // Correcting a report: its own form opens with the latest answers saved for it
                // (a two-step button's form too: opened again, it is to change what was saved)
                if ((action.PrefillForm || !string.IsNullOrWhiteSpace(action.ThenAction)) && !string.IsNullOrWhiteSpace(action.FormId)
                    && state.Reports.TryGetValue(action.FormId, out var answers))
                    dto.FormDataJson = answers.GetRawText();
                // Or from the application's answers (e.g. one row per plot the applicant entered)
                if (dto.FormDataJson == null && action.PrefillFromApplication && !string.IsNullOrWhiteSpace(action.FormId))
                    dto.FormDataJson = await ApplicationAnswersAsync(task.Instance, action.FormId, action.PrefillMappings, cancellationToken);
                // Suggested answers worked out by the host (e.g. the fee with the late fine), which the officer may change
                if (action.Suggestions.Count > 0 && !string.IsNullOrWhiteSpace(action.FormId))
                    (dto.FormDataJson, dto.SuggestedFields) = await SuggestAsync(task.Instance, state, action.FormId, action.Suggestions, dto.FormDataJson, null, cancellationToken);

                // Booking an officer's time: the day (and time) is asked in the dialog
                if (action.Appointment != null)
                    dto.Appointment = WorkflowAppointments.Settings(action.Appointment, DateTime.Now);

                // The officer picks who acts next (send to step: the list follows the chosen step)
                if (WorkflowNextOfficer.Asks(action)
                    && (action.Kind == ActionKinds.ChooseStep || WorkflowNextOfficer.TargetStep(workflow, node, action, null) != null))
                {
                    dto.PickNextOfficer = action.PickNextOfficer;
                    dto.NextStepName = action.Kind == ActionKinds.Wired ? WorkflowNextOfficer.TargetStep(workflow, node, action, null)!.Name : null;
                }

                result.Add(dto);
            }

            // Two-step buttons: the second step is opened from the first (a second step not offered now: a plain button)
            foreach (var first in result.Where(a => a.ThenAction != null))
            {
                var second = result.FirstOrDefault(a => a.Key == first.ThenAction && a != first);
                if (second == null)
                    first.ThenAction = null;
                else
                    second.SecondStepOf = first.Key;
            }
            return result;
        }

        private static IQueryable<InboxItemDto> ProjectInboxItems(IQueryable<utblWfTask> tasks, DateTime now) =>
            tasks.Select(t => new InboxItemDto
            {
                TaskId = t.Id,
                InstanceId = t.InstanceId,
                ServiceCode = t.Instance.Service.Code,
                ServiceName = t.Instance.Service.Name,
                SubjectId = t.Instance.SubjectId,
                SubjectNumber = t.Instance.SubjectNumber,
                NodeId = t.NodeId,
                NodeName = t.NodeName,
                TaskType = t.TaskType,
                TaskStatus = t.Status,
                Status = t.Instance.Status,
                AssignedToId = t.AssignedToId,
                ClaimedById = t.ClaimedById,
                CreatedOn = t.CreatedOn,
                DueOn = t.DueOn,
                IsOverdue = t.DueOn != null && t.DueOn < now && t.Status != WfTaskStatus.Completed,
                ElapsesOn = t.ElapsesOn,
                IsTimer = t.IsTimer,
                CompletedOn = t.CompletedOn,
                ActionKey = t.ActionKey
            });

        /// <summary>What a Waiting Period shows: its own message and when it ends (or what it waits for to start).</summary>
        internal static string WaitPeriodMessage(WaitPeriodParams period, DateTime? elapsesOn)
        {
            var when = elapsesOn != null
                ? $"The {period.Days}-day waiting period ends on {elapsesOn.Value.ToLocalTime():dd MMM yyyy}."
                : $"The {period.Days}-day waiting period starts once its start date is recorded.";
            return string.IsNullOrWhiteSpace(period.Instructions) ? when : $"{period.Instructions.Trim()} {when}";
        }

        private static InboxItemDto ToInboxItem(utblWfTask t, DateTime now) => new()
        {
            TaskId = t.Id,
            InstanceId = t.InstanceId,
            ServiceCode = t.Instance.Service.Code,
            ServiceName = t.Instance.Service.Name,
            SubjectId = t.Instance.SubjectId,
            SubjectNumber = t.Instance.SubjectNumber,
            NodeId = t.NodeId,
            NodeName = t.NodeName,
            TaskType = t.TaskType,
            TaskStatus = t.Status,
            Status = t.Instance.Status,
            AssignedToId = t.AssignedToId,
            ClaimedById = t.ClaimedById,
            CreatedOn = t.CreatedOn,
            DueOn = t.DueOn,
            IsOverdue = t.DueOn != null && t.DueOn < now && t.Status != WfTaskStatus.Completed,
            ElapsesOn = t.ElapsesOn,
            IsTimer = t.IsTimer,
            CompletedOn = t.CompletedOn,
            ActionKey = t.ActionKey
        };

        /// <summary>The stored status shown to users; instances saved before statuses existed fall back to the built-in one.</summary>
        private async Task<WorkflowStatusDisplay> ShownStatusAsync(WfStatus status, int? statusId, Guid serviceId, CancellationToken cancellationToken) =>
            (statusId == null ? null : await _statuses.FindAsync(statusId.Value, cancellationToken))
            ?? await _statuses.ResolveAsync(status, null, serviceId, cancellationToken);
    }
}
