using Microsoft.EntityFrameworkCore;
using ATOGRegistration.Workflow.Models.Constants;
using ATOGRegistration.Workflow.Models.Dtos;
using ATOGRegistration.Workflow.Models.Dtos.Graph;
using ATOGRegistration.Workflow.Models.Dtos.Runtime;
using ATOGRegistration.Workflow.Models.Entities;
using ATOGRegistration.Workflow.Models.Enums;

namespace ATOGRegistration.Workflow.Services
{
    /// <summary>
    /// Document checks at officer steps (ReviewParams.DocumentChecks): recording a check, buttons that need every document
    /// verified or send back the documents marked, and clearing checks on resubmission or a change of jurisdiction.
    /// </summary>
    public partial class WorkflowEngine
    {
        public Task<WorkflowResult<DocumentCheckItemDto>> RecordDocumentCheckAsync(RecordDocumentCheckRequest request, WorkflowActor actor, CancellationToken cancellationToken = default) =>
            RunAsync(async () =>
            {
                if (string.IsNullOrEmpty(actor.UserId))
                    throw new WorkflowException(WorkflowErrorCode.Forbidden, "Sign in to check documents.");

                var task = await LoadOpenTaskAsync(request.TaskId, cancellationToken);
                var run = await LoadRunAsync(task.Instance, actor, cancellationToken);
                var node = run.Workflow.GetNode(task.NodeId);
                var settings = node.Type == NodeTypes.Review && task.TaskType == WfTaskType.Official
                    ? WorkflowJson.ReadParams<ReviewParams>(node.Params).DocumentChecks
                    : null;
                if (settings == null)
                    throw new WorkflowException(WorkflowErrorCode.Validation, "This step does not check documents.");
                // On a step officers pull from, checking would otherwise take the application from the pool unseen
                if (WorkflowActionCatalog.NeedsPull(task, node))
                    throw new WorkflowException(WorkflowErrorCode.InvalidState, "Pull the application first to check its documents.");
                await AuthorizeAsync(task, run, actor, cancellationToken);

                var documents = await DocumentsAsync(run, node, settings, cancellationToken);
                var document = documents.FirstOrDefault(d => string.Equals(d.Field, request.Field, StringComparison.OrdinalIgnoreCase))
                    ?? throw new WorkflowException(WorkflowErrorCode.Validation, "This document is not one the step checks, or it was not uploaded.");

                var key = string.IsNullOrWhiteSpace(request.Status) ? null : request.Status.Trim();
                var status = key == null ? null : settings.StatusesOrDefault.FirstOrDefault(s => s.Key == key)
                    ?? throw new WorkflowException(WorkflowErrorCode.Validation, "Choose one of the step's statuses.");
                var remarks = string.IsNullOrWhiteSpace(request.Remarks) ? null : request.Remarks.Trim();
                if (status is { Ok: false } && settings.ProblemRemarksRequired && remarks == null)
                    throw new WorkflowException(WorkflowErrorCode.Validation, $"Say what is wrong with the {document.Title}.");

                var answers = WorkflowDocumentChecks.Answers((await GetSubjectAsync(run, cancellationToken))?.DataJson);
                _db.utblWfDocumentChecks.Add(new utblWfDocumentCheck
                {
                    InstanceId = run.Instance.Id,
                    NodeId = node.Id,
                    TaskId = task.Id,
                    FieldName = document.Field,
                    Fingerprint = WorkflowDocumentChecks.Fingerprint(answers[document.Field]),
                    Status = status?.Key,
                    IsOk = status?.Ok == true,
                    Remarks = status == null ? null : remarks,
                    CheckedById = actor.UserId,
                    CheckedByName = actor.DisplayName,
                    CheckedOn = DateTime.UtcNow
                });
                await _db.SaveChangesAsync(cancellationToken);

                document.Status = status?.Key;
                document.StatusLabel = status?.Label;
                document.Ok = status?.Ok == true;
                document.Remarks = status == null ? null : remarks;
                document.CheckedBy = actor.DisplayName;
                document.CheckedOn = DateTime.UtcNow;
                document.Changed = false;
                return document;
            });

        /// <summary>
        /// A button that needs every document verified: checked before it is taken. Any return or hold (other than for
        /// the payment only) sends back the documents marked with a problem, whether or not the button says so: they go
        /// to <see cref="RunContext.ReturnDocumentFields"/> and their problems into the remarks. A button with
        /// <see cref="ActionDefinition.ReturnCheckedDocuments"/> needs at least one marked.
        /// </summary>
        private async Task ApplyDocumentRulesAsync(RunContext run, WorkflowNode node, ActionDefinition action, ExecuteActionRequest request, CancellationToken cancellationToken)
        {
            var returns = WorkflowActionCatalog.SendsBackDocuments(action);
            if (!action.RequireDocumentsVerified && !returns)
                return;
            var settings = node.Type == NodeTypes.Review ? WorkflowJson.ReadParams<ReviewParams>(node.Params).DocumentChecks : null;
            if (settings == null)
                return;

            var documents = await DocumentsAsync(run, node, settings, cancellationToken);
            if (action.RequireDocumentsVerified && WorkflowDocumentChecks.NotVerified(documents) is { } open)
                throw new WorkflowException(WorkflowErrorCode.Validation, open);

            if (returns)
            {
                var problems = documents.Where(d => d.Status != null && !d.Ok).ToList();
                if (problems.Count == 0)
                {
                    if (action.ReturnCheckedDocuments)
                        throw new WorkflowException(WorkflowErrorCode.Validation, "Mark the documents that need replacing (a status that is not Verified) before sending them back.");
                    return;
                }
                run.ReturnDocumentFields = problems.Select(d => d.Field).ToList();
                var lines = WorkflowDocumentChecks.ProblemLines(problems);
                request.Remarks = string.IsNullOrWhiteSpace(request.Remarks) ? lines : request.Remarks.Trim() + "\n" + lines;
            }
        }

        private async Task<List<DocumentCheckItemDto>> DocumentsAsync(RunContext run, WorkflowNode node, DocumentCheckParams settings, CancellationToken cancellationToken) =>
            await WorkflowDocumentChecks.ListAsync(_db, _forms, run.Instance, (await GetSubjectAsync(run, cancellationToken))?.DataJson,
                run.Workflow, node, settings, cancellationToken);

        /// <summary>Clears the checks of the steps whose settings say so (resubmission, change of jurisdiction).</summary>
        private async Task ClearDocumentChecksAsync(RunContext run, Func<DocumentCheckParams, bool> clears, CancellationToken cancellationToken)
        {
            var nodes = run.Workflow.Nodes
                .Where(n => n.Type == NodeTypes.Review && WorkflowJson.ReadParams<ReviewParams>(n.Params).DocumentChecks is { } settings && clears(settings))
                .Select(n => n.Id)
                .ToList();
            if (nodes.Count == 0)
                return;
            var rows = await _db.utblWfDocumentChecks
                .Where(c => c.InstanceId == run.Instance.Id && c.ClearedOn == null && nodes.Contains(c.NodeId))
                .ToListAsync(cancellationToken);
            foreach (var row in rows)
                row.ClearedOn = DateTime.UtcNow;
        }
    }
}
