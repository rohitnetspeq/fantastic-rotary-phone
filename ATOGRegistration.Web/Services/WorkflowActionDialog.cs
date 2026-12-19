using Microsoft.AspNetCore.Mvc.ModelBinding;
using ATOGRegistration.Application.DTOs;
using ATOGRegistration.Http.Abstractions;
using ATOGRegistration.Shared.Models;
using System.Text.Json;

namespace ATOGRegistration.Web.Services
{
    /// <summary>
    /// The workflow action dialog's server side, shared by the built-in WorkflowTasks/ActionForm + SubmitAction and by
    /// your own controllers (an action's "custom" form, submit or API address in the designer). See
    /// docs/workflow_custom_actions.md.
    /// </summary>
    public interface IWorkflowActionDialog
    {
        /// <summary>
        /// Looks the action up again in the user's own workflow panel and fills what the dialog shows (title, kind,
        /// required remarks, steps, officers, fields, custom addresses). Returns why it cannot be taken, or null.
        /// </summary>
        Task<string?> DescribeAsync(WorkflowActionFormDto model, CancellationToken cancellationToken = default);

        /// <summary>The officers a button lets the officer pick for the next step (for send to step: of the chosen step).</summary>
        Task<List<WorkflowOptionDto>> NextOfficersAsync(Guid taskId, string actionKey, string? targetNodeId, CancellationToken cancellationToken = default);

        /// <summary>Adds the action's own rules (remarks, step, officer) to ModelState. Call after <see cref="DescribeAsync"/>.</summary>
        void Validate(WorkflowActionFormDto model, ModelStateDictionary modelState);

        /// <summary>
        /// The workflow request for the posted dialog, in the shape the workflow API endpoints take, with the stored
        /// document (see <see cref="UploadDocumentAsync"/>) when one was attached.
        /// </summary>
        object BuildRequest(WorkflowActionFormDto model, WorkflowDocumentRefDto? document = null);

        /// <summary>
        /// Stores the attached document (model.Document) the same way as dynamic form files: api/files/upload into the
        /// "documents" folder (FileStorageService, with its security scan). Null when none was attached.
        /// </summary>
        Task<ApiResponseDto<WorkflowDocumentRefDto>?> UploadDocumentAsync(WorkflowActionFormDto model, CancellationToken cancellationToken = default);

        /// <summary>Removes a stored document again when the action failed (api/files/delete, as the dynamic form does).</summary>
        Task DiscardDocumentAsync(WorkflowDocumentRefDto document, CancellationToken cancellationToken = default);

        /// <summary>Where the request goes: the action's custom API endpoint, or the workflow's own.</summary>
        string ResolveApiUrl(WorkflowActionFormDto model);

        /// <summary>
        /// Stores the attached document (if any), posts the workflow request to <paramref name="apiUrl"/> (default:
        /// <see cref="ResolveApiUrl"/>) and returns the API's answer (null when the API could not be reached). Use
        /// <paramref name="wrap"/> to send your own body around the standard request, e.g.
        /// <c>wf =&gt; new { workflow = wf, inspectionDate = model.InspectionDate }</c>. A stored document is removed
        /// again when the action fails.
        /// </summary>
        Task<ApiResponseDto<JsonElement>?> SubmitAsync(WorkflowActionFormDto model, string? apiUrl = null, Func<object, object>? wrap = null,
            CancellationToken cancellationToken = default);
    }

    public class WorkflowActionDialog : IWorkflowActionDialog
    {
        public const string ActionMode = "action", EndActionMode = "endAction", RecallMode = "recall", GenerateMode = "generate", ReassignMode = "reassign",
            TakeBackMode = "takeBack";
        public const string Hidden = "hidden", Optional = "optional", Required = "required";

        /// <summary>Same limits as the API (WorkflowDocuments): PDF or image, at most 10 MB.</summary>
        public static readonly string[] DocumentExtensions = { ".pdf", ".jpg", ".jpeg", ".png" };
        public const long MaxDocumentBytes = 10 * 1024 * 1024;

        /// <summary>Upload folder of action documents: the API's wwwroot/uploads/documents/.</summary>
        public const string DocumentsFolder = "documents";

        private readonly IHttpService _httpService;

        public WorkflowActionDialog(IHttpService httpService)
        {
            _httpService = httpService;
        }

        public async Task<string?> DescribeAsync(WorkflowActionFormDto model, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(model.Mode))
                model.Mode = ActionMode;

            var panel = await _httpService.GetAsync<ApiResponseDto<WorkflowPanelDto?>>(
                $"api/workflow/tasks/subject/{Uri.EscapeDataString(model.SubjectId)}/panel"
                + (string.IsNullOrEmpty(model.FormId) ? string.Empty : "?formId=" + Uri.EscapeDataString(model.FormId)),
                cancellationToken);
            if (panel is not { Success: true } || panel.Data == null)
                return panel?.Message ?? "This application is not handled by a workflow.";

            ApplicationWorkflowActionDto? action;
            if (model.Mode == GenerateMode)
            {
                if (panel.Data.TaskType != 4 || !panel.Data.CanAct)
                    return "There is no certificate or licence to generate for you on this application.";
                action = new ApplicationWorkflowActionDto
                {
                    Key = "generated",
                    Kind = GenerateMode,
                    Label = $"Mark {(string.IsNullOrWhiteSpace(panel.Data.DocumentLabel) ? "certificate" : panel.Data.DocumentLabel)} generated",
                    Custom = panel.Data.GenerateCustom
                };
                model.NumberedAutomatically = panel.Data.NumberedAutomatically;
            }
            else
            {
                action = panel.Data.Actions.FirstOrDefault(a => a.Key == model.ActionKey);
                if (action == null)
                    return "This action is no longer available. Refresh the page.";
            }

            model.TaskId = panel.Data.TaskId;
            model.Title = action.Label;
            model.Kind = action.Kind;
            model.ConfirmMessage = action.ConfirmMessage;
            model.RemarksMode = action.RemarksRequired ? Required : action.RemarksMode is Hidden or Required ? action.RemarksMode : Optional;
            model.RemarksRequired = model.RemarksMode == Required;
            model.DocumentMode = model.Mode is ActionMode or EndActionMode && action.DocumentMode is Optional or Required ? action.DocumentMode : Hidden;
            model.DocumentLabel = string.IsNullOrWhiteSpace(action.DocumentLabel) ? "Document" : action.DocumentLabel;
            // The report to sign and upload back: its latest saved copy (the history is newest first)
            var report = model.DocumentMode == Hidden || string.IsNullOrWhiteSpace(action.DocumentReportFormId) ? null
                : panel.Data.History.FirstOrDefault(h => string.Equals(h.StageForm?.FormId, action.DocumentReportFormId, StringComparison.OrdinalIgnoreCase));
            model.DocumentReportEntryId = report?.Id;
            model.DocumentReportTitle = report?.StageForm!.Title;
            model.DocumentReportPrintable = report?.StageForm!.Print.Enabled ?? false;
            model.PickFields = action.PickFields;
            model.StageFormMode = model.Mode == ActionMode && action.StageFormMode is Optional or Required ? action.StageFormMode : Hidden;
            model.ActionFormId = model.StageFormMode == Hidden ? null : action.FormId;
            model.ActionFormTitle = model.ActionFormId == null ? null : action.FormTitle;
            model.Custom = action.Custom;
            model.OtpSettings = model.Mode == ActionMode ? action.Otp : null;
            model.RemarksMinLength = model.Mode == ActionMode ? action.RemarksMinLength : null;
            model.Appointment = model.Mode == ActionMode ? action.Appointment : null;
            if (model.Mode is ActionMode or EndActionMode && action.BlockedReason != null)
                return action.BlockedReason;
            model.StepOptions = action.TargetSteps.Select(s => new WorkflowOptionDto { Value = s.NodeId, Text = s.Name }).ToList();
            model.IsTransfer = action.Kind == "jurisdiction";
            model.TransferLevels = model.IsTransfer ? action.TransferLevels : new();
            model.ApprovalMode = model.IsTransfer ? action.ApprovalMode : null;
            if (model.ApprovalMode == "chosen" && model.TaskId != null)
            {
                var approvers = await _httpService.GetAsync<JsonElement>(
                    $"api/workflow/tasks/{model.TaskId}/transfer-approvers/{Uri.EscapeDataString(action.Key)}", cancellationToken);
                model.ApproverOptions = Items(approvers)
                    .Select(u => new WorkflowOptionDto { Value = Text(u, "userId"), Text = Text(u, "displayName") })
                    .ToList();
            }

            // The officer picks who acts next: for a wired button the officers of its step now; for send to step the
            // dialog loads them when a step is chosen (WorkflowTasks/NextOfficers)
            if (model.Mode == ActionMode && action.PickNextOfficer is Optional or Required && model.TaskId != null)
            {
                model.NextOfficerMode = action.PickNextOfficer;
                model.NextStepName = action.NextStepName;
                if (action.Kind == "wired")
                    model.NextOfficerOptions = await NextOfficersAsync(model.TaskId.Value, action.Key, null, cancellationToken);
            }

            if (model.Mode == ReassignMode)
            {
                var officers = await _httpService.GetAsync<JsonElement>(
                    $"api/workflow/tasks/subject/{Uri.EscapeDataString(model.SubjectId)}/reassign-candidates", cancellationToken);
                model.OfficerOptions = Items(officers)
                    .Select(u => new WorkflowOptionDto { Value = Text(u, "userId"), Text = Text(u, "displayName") })
                    .ToList();
            }
            else if (action.Kind is "consult" or "transfer" && model.TaskId != null)
            {
                var officers = await _httpService.GetAsync<JsonElement>(
                    $"api/workflow/tasks/{model.TaskId}/candidates/{Uri.EscapeDataString(action.Key)}", cancellationToken);
                model.OfficerOptions = Items(officers)
                    .Select(u => new WorkflowOptionDto { Value = Text(u, "userId"), Text = Text(u, "displayName") })
                    .ToList();
            }

            if (action.PickFields && !string.IsNullOrEmpty(model.FormId))
            {
                var fields = await _httpService.GetAsync<JsonElement>($"api/workflow/tasks/form-fields/{Uri.EscapeDataString(model.FormId)}", cancellationToken);
                model.FieldOptions = Items(fields)
                    .Select(f => new WorkflowOptionDto { Value = Text(f, "name"), Text = Text(f, "title") is { Length: > 0 } title ? title : Text(f, "name") })
                    .Where(f => f.Value.Length > 0)
                    // The designer may limit what the officer can pick (e.g. only the document uploads)
                    .Where(f => action.PickableFields.Count == 0 || action.PickableFields.Contains(f.Value))
                    .ToList();
            }
            return null;
        }

        /// <summary>The officers a button lets the officer pick for the next step (for send to step: of <paramref name="targetNodeId"/>).</summary>
        public async Task<List<WorkflowOptionDto>> NextOfficersAsync(Guid taskId, string actionKey, string? targetNodeId, CancellationToken cancellationToken = default)
        {
            var officers = await _httpService.GetAsync<JsonElement>(
                $"api/workflow/tasks/{taskId}/next-officers/{Uri.EscapeDataString(actionKey)}"
                + (string.IsNullOrEmpty(targetNodeId) ? string.Empty : "?targetNodeId=" + Uri.EscapeDataString(targetNodeId)), cancellationToken);
            return Items(officers)
                .Select(u => new WorkflowOptionDto { Value = Text(u, "userId"), Text = Text(u, "displayName") })
                .ToList();
        }

        public void Validate(WorkflowActionFormDto model, ModelStateDictionary modelState)
        {
            if (model.NextOfficerMode == Required && string.IsNullOrEmpty(model.NextOfficerId))
                modelState.AddModelError(nameof(model.NextOfficerId), "Choose the officer who acts next.");
            if (model.OtpSettings != null && string.IsNullOrWhiteSpace(model.Otp))
                modelState.AddModelError(nameof(model.Otp), "Send yourself the one-time code and enter it.");
            if (model.RemarksRequired && string.IsNullOrWhiteSpace(model.Remarks))
                modelState.AddModelError(nameof(model.Remarks), "Remarks are required for this action.");
            else if (model.RemarksMinLength is > 0 and var minimum && !string.IsNullOrWhiteSpace(model.Remarks) && model.Remarks.Trim().Length < minimum)
                modelState.AddModelError(nameof(model.Remarks), $"Write meaningful remarks: at least {minimum} characters.");
            if (model.Appointment is { } appointment)
            {
                if (string.IsNullOrWhiteSpace(model.AppointmentOn))
                {
                    if (appointment.Required)
                        modelState.AddModelError(nameof(model.AppointmentOn), $"Choose when the {appointment.Label} is.");
                }
                else if (AppointmentOn(model) == null)
                    modelState.AddModelError(nameof(model.AppointmentOn), $"Enter a valid {(appointment.Mode == "dateTime" ? "date and time" : "date")}.");
                if (appointment.Officer == "nextOfficer" && !string.IsNullOrWhiteSpace(model.AppointmentOn) && string.IsNullOrEmpty(model.NextOfficerId))
                    modelState.AddModelError(nameof(model.NextOfficerId), $"Choose the officer for the {appointment.Label}.");
            }
            if (model.Kind == "chooseStep" && string.IsNullOrEmpty(model.TargetNodeId))
                modelState.AddModelError(nameof(model.TargetNodeId), "Select the step to send the application to.");
            if (model.Kind is "consult" or "transfer" or ReassignMode && string.IsNullOrEmpty(model.TargetUserId))
                modelState.AddModelError(nameof(model.TargetUserId), "Select an officer.");
            if (model.IsTransfer && !model.TransferValues.Values.Any(v => !string.IsNullOrWhiteSpace(v)))
                modelState.AddModelError(string.Empty, "Choose where the application goes.");
            if (model.IsTransfer && model.ApprovalMode == "chosen" && string.IsNullOrEmpty(model.TransferApproverId))
                modelState.AddModelError(nameof(model.TransferApproverId), "Choose who approves the transfer.");
            if (model.StageFormMode == Required && IsEmptyAnswers(model.StageFormData))
                modelState.AddModelError(string.Empty, model.ActionFormId == null
                    ? "Fill in the form on the page before taking this action."
                    : $"Fill in the {model.ActionFormTitle ?? "form"} before taking this action.");

            if (model.DocumentMode == Hidden)
                return;
            if (model.Document == null || model.Document.Length == 0)
            {
                if (model.DocumentMode == Required)
                    modelState.AddModelError(nameof(model.Document), $"Attach the {model.DocumentLabel ?? "document"}.");
            }
            else if (!DocumentExtensions.Contains(Path.GetExtension(model.Document.FileName), StringComparer.OrdinalIgnoreCase))
                modelState.AddModelError(nameof(model.Document), "Attach a PDF, JPG or PNG file.");
            else if (model.Document.Length > MaxDocumentBytes)
                modelState.AddModelError(nameof(model.Document), "The document must be 10 MB or smaller.");
        }

        public object BuildRequest(WorkflowActionFormDto model, WorkflowDocumentRefDto? document = null)
        {
            var remarks = model.RemarksMode == Hidden || string.IsNullOrWhiteSpace(model.Remarks) ? null : model.Remarks.Trim();
            var attached = document == null ? null : new { path = document.Path, fileName = document.FileName };
            return model.Mode switch
            {
                RecallMode => new { subjectId = model.SubjectId, remarks },
                ReassignMode => new { subjectId = model.SubjectId, targetUserId = model.TargetUserId, remarks },
                TakeBackMode => new { subjectId = model.SubjectId, remarks },
                EndActionMode => new { subjectId = model.SubjectId, actionKey = model.ActionKey, remarks, document = attached },
                GenerateMode => new
                {
                    subjectId = model.SubjectId,
                    // Numbered automatically: the licence rules give the number, nothing typed is recorded
                    reference = model.NumberedAutomatically || string.IsNullOrWhiteSpace(model.Reference) ? null : model.Reference.Trim(),
                    remarks
                },
                _ => (object)new
                {
                    taskId = model.TaskId,
                    actionKey = model.ActionKey,
                    remarks,
                    otp = model.OtpSettings == null || string.IsNullOrWhiteSpace(model.Otp) ? null : model.Otp.Trim(),
                    targetNodeId = model.Kind == "chooseStep" ? model.TargetNodeId : null,
                    targetUserId = model.Kind is "consult" or "transfer" ? model.TargetUserId : null,
                    nextOfficerId = model.NextOfficerMode is Optional or Required && !string.IsNullOrWhiteSpace(model.NextOfficerId) ? model.NextOfficerId : null,
                    appointmentOn = model.Appointment == null ? null : AppointmentOn(model)?.ToString("yyyy-MM-ddTHH:mm:ss", System.Globalization.CultureInfo.InvariantCulture),
                    returnedFields = model.PickFields ? model.ReturnedFields : null,
                    idempotencyKey = model.IdempotencyKey,
                    jurisdiction = !model.IsTransfer ? null : new
                    {
                        values = model.TransferValues.Where(v => !string.IsNullOrWhiteSpace(v.Value)).ToDictionary(v => v.Key, v => v.Value.Trim()),
                        approverUserId = model.ApprovalMode == "chosen" ? model.TransferApproverId : null
                    },
                    document = attached,
                    stageFormData = model.StageFormMode == Hidden || IsEmptyAnswers(model.StageFormData) ? null : model.StageFormData
                }
            };
        }

        public string ResolveApiUrl(WorkflowActionFormDto model)
        {
            if (!string.IsNullOrWhiteSpace(model.Custom?.ApiUrl) && model.Mode is not (RecallMode or ReassignMode or TakeBackMode))
                return model.Custom.ApiUrl;

            return model.Mode switch
            {
                RecallMode => "api/workflow/tasks/recall",
                ReassignMode => "api/workflow/tasks/reassign",
                TakeBackMode => "api/workflow/tasks/take-back",
                EndActionMode => "api/workflow/tasks/end-action",
                GenerateMode => "api/workflow/instances/generation-completed",
                _ => "api/workflow/tasks/action"
            };
        }

        /// <summary>The booking's day (date mode) or day and start time (dateTime mode) as posted; null when not valid.</summary>
        private static DateTime? AppointmentOn(WorkflowActionFormDto model)
        {
            if (model.Appointment == null || string.IsNullOrWhiteSpace(model.AppointmentOn))
                return null;
            var formats = model.Appointment.Mode == "dateTime" ? new[] { "yyyy-MM-ddTHH:mm", "yyyy-MM-ddTHH:mm:ss" } : new[] { "yyyy-MM-dd" };
            return DateTime.TryParseExact(model.AppointmentOn.Trim(), formats, System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.None, out var value) ? value : null;
        }

        public async Task<ApiResponseDto<WorkflowDocumentRefDto>?> UploadDocumentAsync(WorkflowActionFormDto model, CancellationToken cancellationToken = default)
        {
            if (model.DocumentMode == Hidden || model.Document == null || model.Document.Length == 0)
                return null;
            var upload = await _httpService.UploadFileAsync<ApiResponseDto<FileUploadResponseDto>>(
                $"api/files/upload?folder={DocumentsFolder}", model.Document, cancellationToken);
            if (upload is not { Success: true } || upload.Data == null || string.IsNullOrEmpty(upload.Data.FilePath))
                return ApiResponseDto<WorkflowDocumentRefDto>.Error(upload?.Message ?? "The document could not be uploaded.");

            // The history shows the name the user chose; the stored name is a GUID
            return ApiResponseDto<WorkflowDocumentRefDto>.Ok(new WorkflowDocumentRefDto
            {
                Path = upload.Data.FilePath,
                FileName = Path.GetFileName(model.Document.FileName)
            });
        }

        public async Task DiscardDocumentAsync(WorkflowDocumentRefDto document, CancellationToken cancellationToken = default)
        {
            try
            {
                await _httpService.DeleteAsync<ApiResponseDto<bool>>(
                    $"api/files/delete?filePath={Uri.EscapeDataString(document.Path)}", cancellationToken);
            }
            catch (Exception)
            {
                // Best effort: an unused upload is harmless
            }
        }

        public async Task<ApiResponseDto<JsonElement>?> SubmitAsync(WorkflowActionFormDto model, string? apiUrl = null, Func<object, object>? wrap = null,
            CancellationToken cancellationToken = default)
        {
            var upload = await UploadDocumentAsync(model, cancellationToken);
            if (upload != null && (!upload.Success || upload.Data == null))
                return ApiResponseDto<JsonElement>.Error(upload.Message ?? "The document could not be uploaded.");

            var document = upload?.Data;
            var request = BuildRequest(model, document);
            var result = await _httpService.PostAsync<ApiResponseDto<JsonElement>>(apiUrl ?? ResolveApiUrl(model), wrap == null ? request : wrap(request), cancellationToken);
            if (document != null && result is not { Success: true })
                await DiscardDocumentAsync(document, cancellationToken);
            return result;
        }

        /// <summary>No step form answers: nothing posted, not a JSON object, or an object without answers.</summary>
        private static bool IsEmptyAnswers(string? json)
        {
            if (string.IsNullOrWhiteSpace(json))
                return true;
            try
            {
                using var parsed = JsonDocument.Parse(json);
                return parsed.RootElement.ValueKind != JsonValueKind.Object || !parsed.RootElement.EnumerateObject().Any();
            }
            catch (JsonException)
            {
                return true;
            }
        }

        private static IEnumerable<JsonElement> Items(JsonElement response) =>
            response.ValueKind == JsonValueKind.Object && response.TryGetProperty("data", out var data) && data.ValueKind == JsonValueKind.Array
                ? data.EnumerateArray()
                : Enumerable.Empty<JsonElement>();

        private static string Text(JsonElement item, string name) =>
            item.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() ?? string.Empty : string.Empty;
    }
}
