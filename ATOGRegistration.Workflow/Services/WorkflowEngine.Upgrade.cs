using Microsoft.EntityFrameworkCore;
using ATOGRegistration.Workflow.Models.Constants;
using ATOGRegistration.Workflow.Models.Dtos;
using ATOGRegistration.Workflow.Models.Dtos.Graph;
using ATOGRegistration.Workflow.Models.Dtos.Migration;
using ATOGRegistration.Workflow.Models.Dtos.Runtime;
using ATOGRegistration.Workflow.Models.Entities;
using ATOGRegistration.Workflow.Models.Enums;

namespace ATOGRegistration.Workflow.Services
{
    public partial class WorkflowEngine
    {
        /// <summary>Steps an application still in progress can wait at.</summary>
        private static readonly string[] WaitingNodeTypes =
        {
            NodeTypes.Review, NodeTypes.ApplicantAction, NodeTypes.WaitForEvent, NodeTypes.GenerateDocument
        };

        public Task<WorkflowResult<ActionOutcomeDto>> UpgradeVersionAsync(UpgradeInstanceRequest request, WorkflowActor actor, CancellationToken cancellationToken = default) =>
            RunAsync(async () =>
            {
                var instance = await _db.utblWfInstances.FirstOrDefaultAsync(i => i.Id == request.InstanceId, cancellationToken)
                    ?? throw new WorkflowException(WorkflowErrorCode.NotFound, "Workflow instance not found.");
                if (instance.DefinitionId == request.TargetDefinitionId)
                    return ToOutcome(instance, alreadyProcessed: true);

                var current = await _definitions.GetAsync(instance.DefinitionId, cancellationToken);
                var target = await _definitions.GetAsync(request.TargetDefinitionId, cancellationToken);
                if (target.Code != current.Code)
                    throw new WorkflowException(WorkflowErrorCode.Validation, "An application can only move to another version of its own workflow.");

                var node = target.GetNode(request.TargetNodeId);
                var targetError = CheckUpgradeTarget(node, instance.CompletedOn != null);
                if (targetError != null)
                    throw new WorkflowException(WorkflowErrorCode.Validation, targetError);

                var oldNode = current.FindNode(instance.CurrentNodeId);
                var sameStep = oldNode != null && oldNode.Id == node.Id && oldNode.Type == node.Type;
                var state = WorkflowJson.Deserialize<WorkflowState>(instance.StateJson) ?? new WorkflowState();

                instance.DefinitionId = target.DefinitionId;
                var run = new RunContext(instance, target, state, actor);

                // Forget steps the new version no longer has (used by "return to sender" and "send to a visited step")
                state.Visited.RemoveAll(id => target.FindNode(id) == null);
                state.ReturnStack.RemoveAll(e => target.FindNode(e.NodeId) == null);

                AddAudit(run, AuditEvents.VersionUpgraded, null, instance.CurrentNodeId, node.Id, null,
                    $"Moved from version {current.Version} to version {target.Version}" + (sameStep ? string.Empty : $" at {node.Name}"));

                // The stage name is replaced only while it still shows the old step (an after-end action may have renamed it)
                var showsOldStep = instance.CurrentNodeName == oldNode?.Name;

                if (instance.CompletedOn != null)
                {
                    // Finished: keep the outcome; the new End step's after-end actions become available
                    instance.CurrentNodeId = node.Id;
                    if (showsOldStep)
                        instance.CurrentNodeName = node.Name;
                }
                else if (sameStep)
                {
                    // Same step: open tasks carry on where they are, with the new version's assignment
                    var assign = OfficerAssignment(node);
                    foreach (var task in await _db.utblWfTasks
                        .Where(t => t.InstanceId == instance.Id && t.NodeId == node.Id && OpenStatuses.Contains(t.Status))
                        .ToListAsync(cancellationToken))
                    {
                        task.NodeName = node.Name;
                        if (assign != null && task.TaskType is WfTaskType.Official or WfTaskType.Generate)
                            await ReassignAsync(run, node, task, assign, cancellationToken);
                    }
                    if (showsOldStep)
                        instance.CurrentNodeName = node.Name;
                }
                else
                {
                    // Another step: like an admin move, the open tasks end and the new step creates its own
                    await CancelOpenTasksAsync(instance.Id, cancellationToken);
                    state.ApplicantReturn = null;
                    await AdvanceAsync(run, node.Id, null, cancellationToken);
                }

                return await FinishAsync(run, cancellationToken);
            });

        private static AssignmentParams? OfficerAssignment(WorkflowNode node) => node.Type switch
        {
            NodeTypes.Review => WorkflowJson.ReadParams<ReviewParams>(node.Params).Assign,
            NodeTypes.GenerateDocument => WorkflowJson.ReadParams<GenerateDocumentParams>(node.Params).Assign,
            _ => null
        };

        /// <summary>
        /// Applies the new version's assignment to an open task (e.g. other roles or another zone level). The officer
        /// holding it keeps it while still eligible; otherwise it goes back to the pool of the new rule.
        /// </summary>
        private async Task ReassignAsync(RunContext run, WorkflowNode node, utblWfTask task, AssignmentParams assign, CancellationToken cancellationToken)
        {
            var before = (task.AssignedRoles, task.AssignedPermission, task.ZoneLevel, task.AssignedOrgUnits, task.AssignedDesignations, task.AssignedToId);

            var assignedTo = task.AssignedToId;
            task.AssignedToId = null;
            await AssignAsync(run, node, task, assign, assignedTo, cancellationToken);

            if (task.ClaimedById != null && task.ClaimedById != task.AssignedToId
                && !await _directory.CanActAsync(task.ClaimedById, RuleFromTask(task), ZoneFromTask(task), cancellationToken))
            {
                task.ClaimedById = null;
                task.ClaimedOn = null;
                task.Status = WfTaskStatus.Pending;
            }

            // The officers of the new rule are told about it
            if (before != (task.AssignedRoles, task.AssignedPermission, task.ZoneLevel, task.AssignedOrgUnits, task.AssignedDesignations, task.AssignedToId))
                EnqueueTaskCreated(run, task);
        }

        /// <summary>Finished applications go to an End step; ones in progress to a step that waits for someone.</summary>
        internal static string? CheckUpgradeTarget(WorkflowNode node, bool isFinished) =>
            isFinished
                ? node.Type == NodeTypes.End ? null : $"'{node.Name}' is not an End step; finished applications can only move to an End step."
                : WaitingNodeTypes.Contains(node.Type) ? null : $"'{node.Name}' does not wait for anyone; applications in progress can move to a review, applicant, wait-for-event or generation step.";
    }
}
