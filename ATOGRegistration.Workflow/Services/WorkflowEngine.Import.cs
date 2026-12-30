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
        /// <summary>Step types a record can be placed at: ones that wait for someone, or End.</summary>
        private static readonly string[] PlaceableNodeTypes =
        {
            NodeTypes.Review, NodeTypes.ApplicantAction, NodeTypes.WaitForEvent, NodeTypes.GenerateDocument, NodeTypes.End
        };

        public Task<WorkflowResult<ActionOutcomeDto>> ImportAsync(ImportSubjectRequest request, WorkflowActor actor, CancellationToken cancellationToken = default) =>
            RunAsync(async () =>
            {
                var service = await _db.utblWfServices
                    .FirstOrDefaultAsync(s => s.Id == request.ServiceId, cancellationToken)
                    ?? throw new WorkflowException(WorkflowErrorCode.NotFound, "Application type not found.");

                if (await _db.utblWfInstances.AnyAsync(i => i.SubjectId == request.SubjectId, cancellationToken))
                    throw new WorkflowException(WorkflowErrorCode.Conflict, "This application is already on a workflow.");

                var subject = await _subjects.GetSubjectAsync(request.SubjectId, cancellationToken)
                    ?? throw new WorkflowException(WorkflowErrorCode.NotFound, "The application was not found.");
                if (request.Mode == MigrationModes.Applicant && string.IsNullOrEmpty(subject.ApplicantUserId))
                    throw new WorkflowException(WorkflowErrorCode.Validation, "The application has no applicant to return it to.");

                // The district decides the workflow; the step must belong to that workflow
                var zone = await ResolveZoneAsync(subject, await _directory.Jurisdictions.RoutingMapAsync(service, cancellationToken), cancellationToken);
                var workflowCode = await ServiceWorkflowResolver.GetWorkflowCodeAsync(_db, service, zone.DistrictID, cancellationToken);
                if (!string.IsNullOrEmpty(request.WorkflowCode) && !string.Equals(request.WorkflowCode, workflowCode, StringComparison.OrdinalIgnoreCase))
                    throw new WorkflowException(WorkflowErrorCode.Validation, $"This application's district follows workflow '{workflowCode}', not '{request.WorkflowCode}'.");

                var definitionId = await ServiceWorkflowResolver.GetPublishedDefinitionIdAsync(_db, workflowCode, cancellationToken);
                var workflow = await _definitions.GetAsync(definitionId, cancellationToken);

                var node = workflow.FindNode(request.NodeId)
                    ?? throw new WorkflowException(WorkflowErrorCode.Validation, $"Step '{request.NodeId}' does not exist in the published workflow '{workflowCode}'.");
                var targetError = CheckImportTarget(node, request.Mode);
                if (targetError != null)
                    throw new WorkflowException(WorkflowErrorCode.Validation, targetError);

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
                    CurrentNodeId = node.Id,
                    CurrentNodeName = node.Name,
                    Status = WfStatus.Submitted,
                    StartedById = subject.ApplicantUserId,
                    StartedOn = DateTime.UtcNow
                };
                _db.utblWfInstances.Add(instance);

                var run = new RunContext(instance, workflow, new WorkflowState(), actor, isNew: true)
                {
                    Subject = subject,
                    IsMigration = true
                };
                await SetJurisdictionAsync(run, zone.Values, cancellationToken);
                AddAudit(run, AuditEvents.Migrated, null, null, node.Id, null, $"Moved onto the workflow at {node.Name}", request.Note);

                // Generation, and a wait shown as "approved – payment pending", come after final approval
                if (node.Type == NodeTypes.GenerateDocument
                    || (node.Type == NodeTypes.WaitForEvent && WorkflowJson.ReadParams<WaitForEventParams>(node.Params).WaitStatus == WfStatus.ApprovedPaymentPending))
                    MarkApproved(run, actor);

                if (request.Mode == MigrationModes.Applicant)
                {
                    // Same state as an officer's "return to applicant" at this step: resubmission comes back here
                    run.State.Visited.Add(node.Id);
                    run.State.ApplicantReturn = new ApplicantReturnInfo { NodeId = node.Id, UserId = request.PreferredAssigneeId };

                    var applicantTask = NewTask(run, node, WfTaskType.Applicant);
                    applicantTask.AssignedToId = instance.ApplicantUserId;
                    AddTask(run, applicantTask);

                    instance.Status = WfStatus.ReturnedToApplicant;
                    instance.CurrentNodeName = "Returned to applicant";
                }
                else
                {
                    await AdvanceAsync(run, node.Id, request.PreferredAssigneeId, cancellationToken);
                }

                return await FinishAsync(run, cancellationToken);
            });

        /// <summary>Why a step cannot receive migrated records in the given mode (null when it can).</summary>
        internal static string? CheckImportTarget(WorkflowNode node, string mode) => mode switch
        {
            MigrationModes.Place when !PlaceableNodeTypes.Contains(node.Type) =>
                $"'{node.Name}' runs automatically; records can only be placed at a review, applicant, payment, generation or end step.",
            MigrationModes.Applicant when node.Type != NodeTypes.Review =>
                $"'{node.Name}' is not a review step, so it cannot receive the applicant's resubmission.",
            MigrationModes.Place or MigrationModes.Applicant => null,
            _ => $"Unknown migration mode '{mode}'."
        };
    }
}
