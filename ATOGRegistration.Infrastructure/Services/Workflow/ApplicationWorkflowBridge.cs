using System.Text.Json;
using Microsoft.Extensions.Logging;
using ATOGRegistration.Application.DTOs;
using ATOGRegistration.Application.Interfaces;
using ATOGRegistration.Infrastructure.Data;
using ATOGRegistration.Payment.Interfaces;
using ATOGRegistration.Payment.Models.Dtos;
using ATOGRegistration.Payment.Models.Enums;
using ATOGRegistration.Shared.Models;
using ATOGRegistration.Workflow.Interfaces;
using ATOGRegistration.Workflow.Interfaces.Adapters;
using ATOGRegistration.Workflow.Models.Constants;
using ATOGRegistration.Workflow.Models.Dtos;
using ATOGRegistration.Workflow.Models.Dtos.Adapters;
using ATOGRegistration.Workflow.Models.Dtos.Graph;
using ATOGRegistration.Workflow.Models.Dtos.Runtime;
using ATOGRegistration.Workflow.Models.Enums;

namespace ATOGRegistration.Infrastructure.Services.Workflow
{
    public class ApplicationWorkflowBridge : IApplicationWorkflowBridge
    {
        private readonly IWorkflowEngine _engine;
        private readonly IWorkflowQueryService _queries;
        private readonly IWorkflowServiceCatalog _services;
        private readonly IIPAddressService _ipService;
        private readonly IWorkflowFormCatalog _forms;
        private readonly IPaymentService _payments;
        private readonly IWorkflowDirectory _directory;
        private readonly ATOGRegistration.Application.Interfaces.Permission.IPermissionService _permissions;
        private readonly ICurrentUserService _currentUser;
        private readonly ATOGRegistration.Licensing.Interfaces.ILicensingService _licensing;
        private readonly ATOGRegistration.Licensing.Interfaces.IDocumentIssuingService _documentTypes;
        private readonly IReportFormService _reportForms;
        private readonly ILogger<ApplicationWorkflowBridge> _logger;

        public ApplicationWorkflowBridge(
            IWorkflowEngine engine,
            IWorkflowQueryService queries,
            IWorkflowServiceCatalog services,
            IIPAddressService ipService,
            IWorkflowFormCatalog forms,
            IPaymentService payments,
            IWorkflowDirectory directory,
            ATOGRegistration.Application.Interfaces.Permission.IPermissionService permissions,
            ICurrentUserService currentUser,
            ATOGRegistration.Licensing.Interfaces.ILicensingService licensing,
            ATOGRegistration.Licensing.Interfaces.IDocumentIssuingService documentTypes,
            IReportFormService reportForms,
            ILogger<ApplicationWorkflowBridge> logger)
        {
            _reportForms = reportForms;
            _directory = directory;
            _permissions = permissions;
            _currentUser = currentUser;
            _licensing = licensing;
            _documentTypes = documentTypes;
            _engine = engine;
            _queries = queries;
            _services = services;
            _ipService = ipService;
            _forms = forms;
            _payments = payments;
            _logger = logger;
        }

        public async Task<Result> OnFinalSubmitAsync(string applicationId, string formDefinitionId, string userId)
        {
            var instance = await _queries.GetInstanceBySubjectAsync(applicationId);

            if (instance.Success && instance.Data!.CompletedOn == null)
            {
                // Correction resubmitted by the applicant
                if (instance.Data.Status is not (WfStatus.ReturnedToApplicant or WfStatus.OnHold or WfStatus.PendingWithApplicant))
                    return Result.Succeed();

                var applicantTask = instance.Data.OpenTasks.FirstOrDefault(t => t.TaskType == WfTaskType.Applicant && t.AssignedToId == userId);
                if (applicantTask == null)
                    return Result.Succeed();

                // "resubmit" after a return/hold action, "resubmitted" at an Applicant Action step
                var actionable = await _queries.GetActionableTaskAsync(applicationId, userId);
                var resubmit = await _engine.ExecuteActionAsync(new ExecuteActionRequest
                {
                    TaskId = applicantTask.TaskId,
                    ActionKey = actionable.Data?.Actions.FirstOrDefault()?.Key ?? "resubmit"
                }, await GetActorAsync(userId));
                return Log(resubmit, applicantTask.TaskId.ToString(), "resubmit");
            }

            if (instance.Success)
                return Result.Succeed(); // completed workflow: nothing to start

            var service = await _services.FindForFormAsync(formDefinitionId);
            if (service is not { UseWorkflowEngine: true })
                return Result.Succeed(); // engine not enabled for this service: legacy flow

            var started = await _engine.StartAsync(service.Code, applicationId, await GetActorAsync(userId));
            if (started.Success)
                await ReplayPaymentsAsync(applicationId);
            return Log(started, applicationId, "start");
        }

        /// <summary>
        /// Fees paid before the workflow started (from any page) are reported now: a Wait for Event step waiting for
        /// one moves on, later ones pass straight through.
        /// </summary>
        private async Task ReplayPaymentsAsync(string applicationId)
        {
            var paid = (await _payments.GetForSubjectAsync(applicationId))
                .Where(p => p.Status == PayStatus.Success)
                .GroupBy(p => p.Purpose)
                .Select(g => g.OrderBy(p => p.CompletedOn).First());

            foreach (var payment in paid)
            {
                var signalled = await _engine.SignalEventAsync(new EventSignalRequest
                {
                    SubjectId = applicationId,
                    EventKey = payment.Purpose,
                    Reference = payment.GatewayPaymentId ?? payment.OrderId,
                    Remarks = $"Paid ₹{payment.Amount:0.00} online before submission (order {payment.OrderId})."
                }, new WorkflowActor { UserId = null, DisplayName = "Online payment" });
                Log(signalled, applicationId, "payment " + payment.Purpose);
            }
        }

        public async Task<bool> IsPaymentOnlyReturnAsync(string applicationId, string userId)
        {
            var task = await _queries.GetActionableTaskAsync(applicationId, userId);
            return task.Success && task.Data is { CanAct: true, PaymentOnly: true } detail && detail.Task.TaskType == WfTaskType.Applicant;
        }

        /// <summary>
        /// The licence / certificate gets its number by itself (Licences → licence rules, or a numbered document type):
        /// the generation dialog then asks for none. A renewal or change request follows its licence's service.
        /// </summary>
        private async Task<bool> NumberedAutomaticallyAsync(string applicationId, string serviceCode)
        {
            var licence = await _licensing.GetRenewedByAsync(applicationId) ?? await _licensing.GetAmendedByAsync(applicationId);
            var code = licence?.ServiceCode ?? serviceCode;
            if (await _licensing.GetSettingsAsync(code) is { IsActive: true })
                return true;
            return (await _documentTypes.ListDocumentTypesAsync(code))
                .Any(d => d.IsActive && d.Numbering != ATOGRegistration.Licensing.Models.Enums.DocumentNumbering.None);
        }

        public async Task<Result<WorkflowPanelDto?>> GetPanelAsync(string applicationId, string? formId, string userId)
        {
            var instance = await _queries.GetInstanceBySubjectAsync(applicationId);
            if (!instance.Success)
                return instance.ErrorCode == WorkflowErrorCode.NotFound
                    ? Result<WorkflowPanelDto?>.Succeed(null)
                    : Result<WorkflowPanelDto?>.Fail(instance.Message ?? "Workflow error.");

            var data = instance.Data!;
            _viewerIsApplicant = data.ApplicantUserId == userId;
            var panel = new WorkflowPanelDto
            {
                SubjectId = applicationId,
                Stage = data.CurrentNodeName,
                IsFinished = data.CompletedOn != null
            };

            // Transfers waiting for approval: shown to everyone who sees the panel; the approver decides here
            panel.Transfers = (await _queries.GetTransferRequestsAsync(applicationId, userId))
                .Where(r => r.Status == TransferRequestStatuses.Pending || r.RequestedOn > DateTime.UtcNow.AddDays(-7))
                .Select(r => new WorkflowTransferRequestDto
                {
                    Id = r.Id, ActionLabel = r.ActionLabel, RequestedByName = r.RequestedByName, RequestedOn = r.RequestedOn, Remarks = r.Remarks,
                    Status = r.Status, ApproverName = r.ApproverName, CanDecide = r.CanDecide,
                    Changes = r.Changes.Select(c => new WorkflowTransferChangeDto { Title = c.Title, Old = c.Old, New = c.New }).ToList()
                }).ToList();

            var task = await _queries.GetActionableTaskAsync(applicationId, userId);
            if (!task.Success)
                return Result<WorkflowPanelDto?>.Fail(task.Message ?? "Your actions could not be loaded.");

            if (task.Data != null)
            {
                var t = task.Data;
                panel.TaskId = t.Task.TaskId;
                panel.TaskType = (int)t.Task.TaskType;
                panel.CanAct = t.CanAct;
                panel.FormEditable = t.FormAccess == "editable";
                panel.DocumentLabel = t.DocumentLabel;
                panel.GenerateCustom = ToCustomDto(t.GenerateCustom);
                if (t.Task.TaskType == WfTaskType.Generate)
                    panel.NumberedAutomatically = await NumberedAutomaticallyAsync(applicationId, data.ServiceCode);
                panel.IsOverdue = t.Task.IsOverdue;
                panel.LastRemarks = t.LastRemarks;
                panel.LastRemarksBy = t.LastRemarksBy;
                panel.LastRemarksAction = t.LastRemarksAction;
                panel.Instructions = t.Instructions;
                panel.ApplicantKind = t.ApplicantKind;
                if (t.WaitingForEvent != null)
                {
                    // Not while the bank receipt uploaded for it waits for an officer (whether or not it can be paid online)
                    var receipt = (await _payments.GetForSubjectAsync(applicationId)).FirstOrDefault(p => p.IsOffline && p.Status == PayStatus.AwaitingVerification
                        && string.Equals(p.Purpose, t.WaitingForEvent, StringComparison.OrdinalIgnoreCase));
                    if (receipt != null)
                    {
                        panel.ReceiptAwaitingVerification = ToReceiptDto(receipt, verifyHere: false);
                        panel.WaitingMessage = $"Your bank receipt {receipt.BankReference} is awaiting verification by an officer. You will be told once it is accepted.";
                    }
                    // Pay only for a fee set up for this application's own service
                    else if ((await _payments.GetPayablePurposesAsync(data.ServiceCode)).Contains(t.WaitingForEvent))
                        panel.PaymentPurpose = t.WaitingForEvent;
                }
                panel.Actions = t.Actions.Select(ToActionDto).ToList();
                panel.EditableFields = await FieldTitlesAsync(formId, t.EditableFields);
                if (t.DocumentChecks is { } checks)
                    panel.DocumentChecks = new WorkflowDocumentChecksDto
                    {
                        CanCheck = checks.CanCheck,
                        Notice = checks.Notice,
                        ProblemRemarksRequired = checks.ProblemRemarksRequired,
                        Statuses = checks.Statuses.Select(s => new WorkflowDocumentStatusDto { Key = s.Key, Label = s.Label, Ok = s.Ok }).ToList(),
                        Documents = checks.Documents.Select(d => new WorkflowDocumentCheckDto
                        {
                            Field = d.Field,
                            Title = d.Title,
                            Files = UploadedFiles(d.ValueJson),
                            Status = d.Status,
                            StatusLabel = d.StatusLabel,
                            Ok = d.Ok,
                            Remarks = d.Remarks,
                            CheckedBy = d.CheckedBy,
                            CheckedOn = d.CheckedOn,
                            Changed = d.Changed,
                            OtherSteps = d.OtherSteps.Select(o => $"{o.StepName}: {o.StatusLabel}{(string.IsNullOrWhiteSpace(o.Remarks) ? "" : " – " + o.Remarks)}").ToList()
                        }).ToList()
                    };

                // A step that verifies fees paid offline: the receipts waiting for it, accepted or rejected with "Verify BR"
                // (or by the step's buttons, as each button says)
                if (t.CanAct && t.VerifiesOfflinePayments)
                {
                    panel.OfflineReceipts = (await _payments.GetForSubjectAsync(applicationId))
                        .Where(p => p.IsOffline && p.Status == PayStatus.AwaitingVerification
                            && (t.OfflinePaymentPurpose == null || string.Equals(p.Purpose, t.OfflinePaymentPurpose, StringComparison.OrdinalIgnoreCase)))
                        .Select(p => ToReceiptDto(p, verifyHere: true, atStep: true, stepName: t.Task.NodeName))
                        .ToList();
                }

                // A step whose officer assesses a fee: the fee as it is now, to change as the step allows
                if (t.CanAct && t.FeeAssessment is { } assessing)
                {
                    var fee = await _payments.GetAssessmentAsync(applicationId, assessing.Purpose, userId);
                    if (fee.Success)
                        panel.FeeAssessment = Payment.FeeAssessmentDeskService.ToPanel(fee.Data!, assessing);
                    else
                        _logger.LogWarning("Fee {Purpose} of {Subject} could not be shown for assessing: {Message}", assessing.Purpose, applicationId, fee.Message);
                }

                // The step's report form (e.g. inspection report) on the page, for the officer who can act, prefilled with
                // what was saved last; only when an action without its own form asks for it
                if (t.CanAct && !string.IsNullOrEmpty(t.StageFormId) && panel.Actions.Any(a => a.StageFormMode != "hidden" && a.FormId == null))
                {
                    if (t.CanFillStageForm)
                    {
                        panel.StageForm = await StageFormAsync(t.StageFormId, t.StageFormTitle, t.StageFormDataJson);
                        if (panel.StageForm != null)
                            panel.StageForm.SuggestedFields = t.StageFormSuggestedFields;
                    }
                    else
                        panel.StageFormNotice = $"The {t.StageFormTitle ?? "report form"} of this step is not set up as a report form. Ask an administrator (Workflows → Report forms).";
                }

                // Forms of single actions (e.g. rejection reasons): shown in the action's dialog, so empty each time
                if (t.CanAct)
                {
                    foreach (var action in panel.Actions.Where(a => a.FormId != null && a.StageFormMode != "hidden").GroupBy(a => a.FormId!))
                    {
                        var form = await StageFormAsync(action.Key, action.First().FormTitle, null);
                        if (form != null)
                            panel.ActionForms.Add(form);
                    }
                }
            }
            else if (panel.IsFinished)
            {
                panel.Actions = (await _queries.GetEndActionsAsync(applicationId, userId)).Select(ToActionDto).ToList();
            }
            else
            {
                var open = data.OpenTasks.FirstOrDefault();
                panel.WaitingMessage = open == null
                    ? "No action is needed from you."
                    : open.IsTimer
                        ? $"No action is needed from you. Waiting at \"{open.NodeName ?? data.CurrentNodeName}\" "
                            + (open.ElapsesOn != null ? $"until {open.ElapsesOn.Value.ToLocalTime():dd MMM yyyy}." : "until its start date is recorded.")
                        : $"No action is needed from you. Waiting at \"{open.NodeName ?? data.CurrentNodeName}\".";

                // With the applicant: the officer who sent it (or of that step) may take it back
                var recall = await _queries.GetRecallActionAsync(applicationId, userId);
                if (recall != null)
                    panel.Actions = new List<ApplicationWorkflowActionDto> { ToActionDto(recall) };
            }

            // A Wait for Event step for a fee whose receipt verifiers include the user: they accept or return the receipt
            // here (as at Bank Receipts)
            if (!panel.IsFinished && panel.OfflineReceipts.Count == 0 && data.ApplicantUserId != userId)
            {
                foreach (var p in (await _payments.GetForSubjectAsync(applicationId)).Where(p => p.IsOffline && p.Status == PayStatus.AwaitingVerification))
                {
                    var access = await _queries.GetOfflineReceiptAccessAsync(applicationId, p.Purpose, userId);
                    if (access.Mode != OfflineReceiptAccessModes.Desk)
                        continue;
                    panel.OfflineReceipts.Add(ToReceiptDto(p, verifyHere: true, stepName: access.StepName));
                }
                if (panel.OfflineReceipts.Count > 0 && panel.TaskId == null)
                    panel.WaitingMessage = null;
            }

            // A bank receipt waiting for an officer is the status shown, for everyone who sees the panel
            if (!panel.IsFinished && (panel.ReceiptAwaitingVerification != null || panel.OfflineReceipts.Count > 0
                || (await _payments.GetPaymentStatesAsync(new[] { applicationId })).TryGetValue(applicationId, out var payState)
                    && payState.State == SubjectPaymentStates.AwaitingVerification))
                panel.PaymentStatus = SubjectPaymentStates.AwaitingVerificationStatus;

            // Waiting at an officer step (pulled by someone else or in the pool): supervisors may reassign it, or take
            // it back to their own step
            if (!panel.IsFinished)
            {
                var reassign = await _queries.GetReassignActionAsync(applicationId, userId);
                if (reassign != null)
                    panel.Actions.Add(ToActionDto(reassign));
                var takeBack = await _queries.GetTakeBackActionAsync(applicationId, userId);
                if (takeBack != null)
                    panel.Actions.Add(ToActionDto(takeBack));
            }

            // Fees assessed at other steps: read-only for every other officer (the applicant sees the fee where they pay)
            if (data.ApplicantUserId != userId)
            {
                foreach (var purpose in await _payments.GetAssessedPurposesAsync(applicationId))
                {
                    if (string.Equals(panel.FeeAssessment?.Purpose, purpose, StringComparison.OrdinalIgnoreCase))
                        continue;
                    var assessed = await _payments.GetAssessmentAsync(applicationId, purpose, userId);
                    if (assessed.Success)
                        panel.AssessedFees.Add(Payment.FeeAssessmentDeskService.ToPanel(assessed.Data!, null));
                }
            }

            // Officers' bookings (inspections, visits…): for the officers, not the applicant
            if (data.ApplicantUserId != userId)
                panel.Appointments = (await _queries.GetAppointmentsAsync(new AppointmentQuery { SubjectId = applicationId, IncludeCancelled = true }))
                    .Select(a => new WorkflowAppointmentDto
                    {
                        Id = a.Id, SubjectId = a.SubjectId, SubjectNumber = a.SubjectNumber, Title = a.Title, StepName = a.StepName,
                        OfficerName = a.OfficerName, StartsOn = a.StartsOn, EndsOn = a.EndsOn, WholeDay = a.WholeDay,
                        BookedByName = a.BookedByName, BookedOn = a.BookedOn, CancelledOn = a.CancelledOn, CancelReason = a.CancelReason
                    }).ToList();

            var timeline = (await _queries.GetTimelineAsync(applicationId))
                .Where(e => e.EventType != "Claimed")
                .OrderByDescending(e => e.PerformedOn)
                .ToList();
            var visibleReports = await VisibleReportFormsAsync(data, timeline, task.Data, userId);
            foreach (var e in timeline)
            {
                panel.History.Add(new WorkflowHistoryEntryDto
                {
                    Id = e.Id,
                    Label = e.ActionLabel ?? e.EventType,
                    ActorName = e.ActorName ?? "System",
                    PerformedOn = e.PerformedOn,
                    Remarks = e.Remarks,
                    Document = e.Document == null ? null : new WorkflowDocumentRefDto { Path = e.Document.Path, FileName = e.Document.FileName },
                    StageForm = e.StageForm == null || !visibleReports.Contains(e.StageForm.FormId)
                        ? null
                        : await StageFormAsync(e.StageForm.FormId, e.StageForm.Title, e.StageForm.DataJson, e.StageForm.FormVersion),
                    Changes = (e.Changes ?? new List<ATOGRegistration.Workflow.Models.Dtos.Runtime.FieldChange>())
                        .Select(c => new WorkflowFieldChangeDto { Title = c.Title ?? c.Field, Old = c.Old, New = c.New })
                        .ToList()
                });
            }

            panel.Reports = await ReportsAsync(timeline, visibleReports);
            return Result<WorkflowPanelDto?>.Succeed(panel);
        }

        /// <summary>
        /// The visible saved reports grouped by step and form, in the order first filled; each group's latest version
        /// first, with the earlier ones (e.g. objection rounds) under it.
        /// </summary>
        private async Task<List<WorkflowReportDto>> ReportsAsync(IReadOnlyList<TimelineEntryDto> timeline, HashSet<string> visibleForms)
        {
            var groups = timeline
                .Where(e => e.StageForm != null && visibleForms.Contains(e.StageForm.FormId))
                .GroupBy(e => (e.FromNodeId, e.StageForm!.FormId))
                .OrderBy(g => g.Min(e => e.PerformedOn));

            var reports = new List<WorkflowReportDto>();
            foreach (var group in groups)
            {
                var versions = new List<WorkflowReportDto>();
                foreach (var e in group.OrderByDescending(x => x.PerformedOn))
                {
                    var form = await StageFormAsync(e.StageForm!.FormId, e.StageForm.Title, e.StageForm.DataJson, e.StageForm.FormVersion);
                    if (form != null)
                        versions.Add(new WorkflowReportDto { EntryId = e.Id, Form = form, ActorName = e.ActorName ?? "System", PerformedOn = e.PerformedOn, ActionLabel = e.ActionLabel });
                }
                if (versions.Count == 0)
                    continue;
                versions[0].Earlier = versions.Skip(1).ToList();
                reports.Add(versions[0]);
            }
            return reports;
        }

        /// <summary>
        /// The report forms whose saved reports this user may open. Officers: those mapped to fill the form, officers who
        /// have acted on this application or can act on it now, and administrators. The applicant: only report forms
        /// marked "Applicant can see it" (Workflows → Report forms).
        /// </summary>
        private async Task<HashSet<string>> VisibleReportFormsAsync(InstanceSummaryDto instance, IReadOnlyList<TimelineEntryDto> timeline,
            TaskDetailDto? myTask, string userId)
        {
            var visible = new HashSet<string>();
            var formIds = timeline.Where(e => e.StageForm != null).Select(e => e.StageForm!.FormId).Distinct().ToList();
            if (formIds.Count == 0 || string.IsNullOrEmpty(userId))
                return visible;

            if (userId == instance.ApplicantUserId)
            {
                foreach (var formId in formIds)
                {
                    if (await _forms.IsVisibleToApplicantAsync(formId))
                        visible.Add(formId);
                }
                return visible;
            }

            // Holders of Applications.ViewAll see them all; the signed-in person's own roles count too (Super Admin is
            // not a directory role)
            var roles = (await _directory.GetUserAccessAsync(userId)).Roles.ToList();
            if (_currentUser.UserID == userId)
                roles.AddRange(_currentUser.Roles);
            var handles = await _permissions.HoldsAsync(userId, roles, ATOGRegistration.Application.Helpers.PlatformPermissions.ViewAllApplications)
                || (myTask is { CanAct: true } && myTask.Task.TaskType != WfTaskType.Applicant)
                || timeline.Any(e => e.ActorId == userId && e.ActorType == WfActorType.Official);

            if (handles)
                visible.UnionWith(formIds);
            return visible;
        }

        /// <summary>Titles of the given form fields, falling back to their names.</summary>
        private async Task<List<string>> FieldTitlesAsync(string? formId, IReadOnlyCollection<string> names)
        {
            if (names.Count == 0)
                return new List<string>();
            if (string.IsNullOrEmpty(formId))
                return names.ToList();

            var titles = (await _forms.GetFieldsAsync(formId)).ToDictionary(f => f.Name, f => f.Title);
            return names.Select(n => titles.TryGetValue(n, out var title) && !string.IsNullOrWhiteSpace(title) ? title : n).ToList();
        }

        /// <summary>A step's form with its schema; schemas are cached per call since history may repeat a form.</summary>
        private readonly Dictionary<(string, int?), FormSchema?> _schemas = new();
        private readonly Dictionary<string, FormPrintSettingsDto> _printSettings = new();

        /// <summary>The panel is read by the applicant: saved reports print in the applicant's version.</summary>
        private bool _viewerIsApplicant;

        /// <summary>
        /// The form to fill (latest published version) or a saved report (the version it was filled with, so renamed or
        /// removed questions still show their answers).
        /// </summary>
        private async Task<WorkflowStageFormDto?> StageFormAsync(string formId, string? title, string? dataJson, int? version = null)
        {
            if (!_schemas.TryGetValue((formId, version), out var schema))
                _schemas[(formId, version)] = schema = await _forms.GetSchemaAsync(formId, version);
            if (schema == null)
                return null;

            if (!_printSettings.TryGetValue(formId, out var print))
                _printSettings[formId] = print = await _reportForms.GetPrintSettingsAsync(formId);

            return new WorkflowStageFormDto
            {
                FormId = formId,
                Title = string.IsNullOrWhiteSpace(title) ? schema.Name : title,
                FormName = schema.Name,
                SchemaJson = schema.SchemaJson,
                DataJson = dataJson,
                Print = print.ForViewer(_viewerIsApplicant)
            };
        }

        /// <summary>The files of an upload answer (SurveyJS: [{ name, content }]); content is the stored file's address.</summary>
        private static List<WorkflowOptionDto> UploadedFiles(string? valueJson)
        {
            var files = new List<WorkflowOptionDto>();
            if (string.IsNullOrWhiteSpace(valueJson))
                return files;
            try
            {
                using var document = JsonDocument.Parse(valueJson);
                var items = document.RootElement.ValueKind == JsonValueKind.Array ? document.RootElement.EnumerateArray().ToList() : new List<JsonElement> { document.RootElement };
                foreach (var item in items)
                {
                    var content = item.ValueKind == JsonValueKind.Object && item.TryGetProperty("content", out var c) ? c.GetString()
                        : item.ValueKind == JsonValueKind.String ? item.GetString() : null;
                    var name = item.ValueKind == JsonValueKind.Object && item.TryGetProperty("name", out var n) ? n.GetString() : null;
                    // Only stored files (not inline data) are linked
                    if (!string.IsNullOrWhiteSpace(content) && !content.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
                        files.Add(new WorkflowOptionDto { Value = content, Text = string.IsNullOrWhiteSpace(name) ? "View" : name });
                }
            }
            catch (JsonException)
            {
            }
            return files;
        }

        private static ApplicationWorkflowActionDto ToActionDto(AvailableActionDto a) => new()
        {
            BlockedReason = a.BlockedReason,
            RemarksMinLength = a.RemarksMinLength,
            Key = a.Key,
            Kind = a.Kind,
            Label = a.Label,
            Style = a.Style,
            RemarksRequired = a.RemarksRequired,
            PickFields = a.PickFields,
            PickableFields = a.PickableFields,
            StageFormMode = a.StageFormMode,
            FormId = a.FormId,
            FormTitle = a.FormTitle,
            FinalApproval = a.FinalApproval,
            ConfirmMessage = a.ConfirmMessage,
            TargetSteps = a.TargetSteps.Select(s => new ApplicationWorkflowStepDto { NodeId = s.NodeId, Name = s.Name }).ToList(),
            PageUrl = a.PageUrl,
            Custom = ToCustomDto(a.Custom),
            RemarksMode = a.RemarksMode,
            DocumentMode = a.DocumentMode,
            DocumentLabel = a.DocumentLabel,
            DocumentReportFormId = a.DocumentReportFormId,
            ThenAction = a.ThenAction,
            SecondStepOf = a.SecondStepOf,
            OwnFormSaved = a.OwnFormSaved,
            TransferLevels = a.TransferLevels.Select(l => new WorkflowTransferLevelDto
            {
                Code = l.Code, Name = l.Name, ParentCode = l.ParentCode, ParentCurrentValue = l.ParentCurrentValue,
                CurrentValue = l.CurrentValue, CurrentName = l.CurrentName
            }).ToList(),
            ApprovalMode = a.ApprovalMode,
            PickNextOfficer = a.PickNextOfficer,
            NextStepName = a.NextStepName,
            FormDataJson = a.FormDataJson,
            SuggestedFields = a.SuggestedFields,
            EditableFields = a.EditableFields,
            RefreshDocuments = a.RefreshDocuments,
            Appointment = a.Appointment == null ? null : new WorkflowAppointmentSettingsDto
            {
                Label = a.Appointment.Label,
                Mode = a.Appointment.Mode,
                Required = a.Appointment.Required,
                MinDate = a.Appointment.MinDate,
                MaxDate = a.Appointment.MaxDate,
                SkipWeekends = a.Appointment.SkipWeekends,
                DurationMinutes = a.Appointment.DurationMinutes,
                Officer = a.Appointment.Officer
            },
            Otp = a.Otp == null ? null : new WorkflowActionOtpDto
            {
                Channel = a.Otp.Channel,
                Length = a.Otp.Length,
                Characters = a.Otp.Characters,
                ValidMinutes = a.Otp.ValidMinutes,
                ResendSeconds = a.Otp.ResendSeconds
            }
        };

        private static WorkflowCustomHandlingDto? ToCustomDto(CustomHandling? custom) =>
            custom == null || custom.IsEmpty ? null : new WorkflowCustomHandlingDto
            {
                FormUrl = string.IsNullOrWhiteSpace(custom.FormUrl) ? null : custom.FormUrl.Trim(),
                SubmitUrl = string.IsNullOrWhiteSpace(custom.SubmitUrl) ? null : custom.SubmitUrl.Trim(),
                ApiUrl = string.IsNullOrWhiteSpace(custom.ApiUrl) ? null : custom.ApiUrl.Trim()
            };

        public async Task RecordChangesAsync(string applicationId, string formDefinitionId, string? oldDataJson, string newDataJson, string userId)
        {
            try
            {
                var changes = FormDataChanges.Compare(oldDataJson, newDataJson);
                if (changes.Count == 0)
                    return;

                var titles = await FieldTitlesAsync(formDefinitionId, changes.Select(c => c.Field).ToList());
                for (var i = 0; i < changes.Count; i++)
                    changes[i].Title = titles[i];

                var recorded = await _engine.RecordChangesAsync(new RecordChangesRequest { SubjectId = applicationId, Changes = changes }, await GetActorAsync(userId));
                if (!recorded.Success)
                    _logger.LogWarning("Changes to application {ApplicationId} could not be recorded in its workflow history: {Message}", applicationId, recorded.Message);
            }
            catch (Exception ex)
            {
                // The form is saved; the history entry is extra
                _logger.LogError(ex, "Changes to application {ApplicationId} could not be recorded in its workflow history", applicationId);
            }
        }

        public async Task<Result> CompletePageActionAsync(string applicationId, string actionKey, string? remarks, string userId)
        {
            var instance = await _queries.GetInstanceBySubjectAsync(applicationId);
            if (!instance.Success)
                return Result.Succeed(); // not workflow-managed

            var result = await _engine.ExecuteEndActionAsync(new EndActionRequest
            {
                SubjectId = applicationId,
                ActionKey = actionKey,
                Remarks = remarks
            }, await GetActorAsync(userId));
            return Log(result, applicationId, actionKey);
        }

        public async Task<Result<PageActionScopeDto>> GetPageActionScopeAsync(string applicationId, string actionKey, string userId)
        {
            var instance = await _queries.GetInstanceBySubjectAsync(applicationId);
            // Not workflow-managed, or still in progress (a step's own page reports through its own code): no limits here
            if (!instance.Success || instance.Data!.CompletedOn == null)
                return Result<PageActionScopeDto>.Succeed(new PageActionScopeDto());

            var action = (await _queries.GetEndActionsAsync(applicationId, userId)).FirstOrDefault(a => a.Key == actionKey);
            if (action == null || action.Kind != ActionKinds.OpenPage)
                return Result<PageActionScopeDto>.Fail("This action is no longer available on this application. Refresh the page.");
            return Result<PageActionScopeDto>.Succeed(new PageActionScopeDto
            {
                IsEdit = action.EditableFields.Count > 0,
                EditableFields = action.EditableFields,
                RefreshDocuments = action.RefreshDocuments
            });
        }

        public async Task<Result?> TryProcessActionAsync(ApplicationActionRequestDto request, string userId)
        {
            var instance = await _queries.GetInstanceBySubjectAsync(request.ApplicationId);
            if (!instance.Success)
                return instance.ErrorCode == WorkflowErrorCode.NotFound ? null : Result.Fail(instance.Message ?? "Workflow error.");

            if (instance.Data!.CompletedOn != null)
                return Result.Fail("This application has already been finalised.");

            var task = instance.Data.OpenTasks.FirstOrDefault(t => t.TaskType == WfTaskType.Official);
            if (task == null)
                return Result.Fail("This application is not waiting for an officer's action.");

            var result = await _engine.ExecuteActionAsync(new ExecuteActionRequest
            {
                TaskId = task.TaskId,
                ActionKey = MapLegacyAction(request.Action),
                Remarks = request.Remarks
            }, await GetActorAsync(userId));

            return Log(result, request.ApplicationId, request.Action);
        }

        public async Task<IReadOnlyDictionary<string, ApplicationWorkflowInfoDto>> GetListInfoAsync(IReadOnlyCollection<string> applicationIds, string userId, bool includeActions)
        {
            var summaries = await _queries.GetSubjectSummariesAsync(applicationIds, userId);
            var result = new Dictionary<string, ApplicationWorkflowInfoDto>();
            // Purposes payable per service (a fee for the same purpose on another service does not count)
            var payable = new Dictionary<string, IReadOnlySet<string>>(StringComparer.OrdinalIgnoreCase);
            foreach (var service in summaries.Values.Where(s => s.WaitingForEvent != null).Select(s => s.ServiceCode).Distinct(StringComparer.OrdinalIgnoreCase))
                payable[service] = await _payments.GetPayablePurposesAsync(service);

            foreach (var summary in summaries.Values)
            {
                var info = new ApplicationWorkflowInfoDto
                {
                    Status = (int)summary.Status,
                    StatusLabel = summary.StatusName,
                    StatusColor = summary.StatusColor,
                    IsOnHold = summary.Status == WfStatus.OnHold,
                    Stage = summary.IsFinished || summary.Status is WfStatus.ReturnedToApplicant or WfStatus.OnHold ? null : summary.CurrentNodeName,
                    IsApproved = summary.IsApproved,
                    IsFinished = summary.IsFinished,
                    NeedsMyAction = summary.NeedsMyAction,
                    TaskId = summary.MyTaskId,
                    TaskType = (int?)summary.MyTaskType,
                    IsOverdue = summary.IsOverdue,
                    PaymentPurpose = summary.WaitingForEvent != null && payable.TryGetValue(summary.ServiceCode, out var purposes) && purposes.Contains(summary.WaitingForEvent)
                        ? summary.WaitingForEvent
                        : null,
                    CanEdit = summary.MyTaskType == WfTaskType.Applicant
                };

                if (includeActions && summary.NeedsMyAction)
                {
                    var task = await _queries.GetActionableTaskAsync(summary.SubjectId, userId);
                    if (task.Success && task.Data != null)
                    {
                        info.TaskId = task.Data.Task.TaskId;
                        info.DocumentLabel = task.Data.DocumentLabel;
                        info.GenerateCustom = ToCustomDto(task.Data.GenerateCustom);
                        info.CanEdit |= task.Data.Task.TaskType == WfTaskType.Official && task.Data.FormAccess == "editable";
                        info.ApplicantKind = task.Data.ApplicantKind;
                        // Acknowledging needs no form changes
                        if (task.Data.ApplicantKind == "acknowledge")
                            info.CanEdit = false;
                        info.Actions = task.Data.Actions.Select(ToActionDto).ToList();
                    }
                }
                else if (includeActions && summary.IsFinished)
                {
                    // After-end actions (reject/cancel/reopen) of the End step, for the users it allows
                    info.Actions = (await _queries.GetEndActionsAsync(summary.SubjectId, userId)).Select(ToActionDto).ToList();
                }
                else if (includeActions && summary.Status is WfStatus.ReturnedToApplicant or WfStatus.OnHold or WfStatus.PendingWithApplicant)
                {
                    var recall = await _queries.GetRecallActionAsync(summary.SubjectId, userId);
                    if (recall != null)
                        info.Actions = new List<ApplicationWorkflowActionDto> { ToActionDto(recall) };
                }

                // Waiting at an officer step (pulled by someone else or in the pool): supervisors may reassign it, or take
                // it back to their own step
                if (includeActions && !summary.IsFinished)
                {
                    var reassign = await _queries.GetReassignActionAsync(summary.SubjectId, userId);
                    if (reassign != null)
                        info.Actions.Add(ToActionDto(reassign));
                    var takeBack = await _queries.GetTakeBackActionAsync(summary.SubjectId, userId);
                    if (takeBack != null)
                        info.Actions.Add(ToActionDto(takeBack));
                }

                result[summary.SubjectId] = info;
            }

            // A bank receipt awaiting verification: the applicant waits instead of paying again, and the receipt
            // verifiers of the Wait for Event step verify it on the application
            var open = result.Where(r => !r.Value.IsFinished).Select(r => r.Key).ToList();
            if (open.Count > 0)
            {
                foreach (var (subjectId, state) in await _payments.GetPaymentStatesAsync(open))
                {
                    if (state.State != SubjectPaymentStates.AwaitingVerification)
                        continue;
                    var info = result[subjectId];
                    info.StatusLabel = SubjectPaymentStates.AwaitingVerificationStatus;
                    info.StatusColor = "warning";
                    // The fee the step waits for, whether or not it can also be paid online
                    if (string.Equals(summaries[subjectId].WaitingForEvent, state.Purpose, StringComparison.OrdinalIgnoreCase))
                    {
                        info.PaymentPurpose = null;
                        info.ReceiptAwaitingVerification = true;
                    }
                    else if (includeActions
                        && (await _queries.GetOfflineReceiptAccessAsync(subjectId, state.Purpose, userId)).Mode != OfflineReceiptAccessModes.None)
                        info.CanVerifyReceipt = true;
                }
            }

            return result;
        }

        private static WorkflowOfflineReceiptDto ToReceiptDto(TransactionDto p, bool verifyHere, bool atStep = false, string? stepName = null) => new()
        {
            TransactionId = p.Id, Purpose = p.Purpose, Amount = p.Amount, ReceiptNumber = p.BankReference, ChallanNumber = p.ChallanNumber,
            PaidOn = p.OfflinePaidOn, Bank = p.OfflineBank, ReceiptPath = p.ReceiptPath, ReceiptName = p.ReceiptName, VerifyHere = verifyHere,
            AtStep = atStep, StepName = stepName
        };

        private static string MapLegacyAction(string action) => action switch
        {
            "Return" => WorkflowSeed.ReturnActionKey,
            "Approve" => WorkflowSeed.ApproveActionKey,
            "Convert" => WorkflowSeed.ConvertActionKey,
            "Reject" => WorkflowSeed.RejectActionKey,
            _ => action.ToLowerInvariant()
        };

        private async Task<WorkflowActor> GetActorAsync(string userId)
        {
            var ip = await _ipService.GetIPAddress();
            var name = await _ipService.GetProfileNameByUserIdAsync(userId);
            return new WorkflowActor { UserId = userId, DisplayName = name.Data, IPAddress = ip.Data };
        }

        private Result Log(WorkflowResult result, string reference, string operation)
        {
            if (result.Success)
                return Result.Succeed(result.Message);

            _logger.LogWarning("Workflow {Operation} failed for {Reference}: {Message}", operation, reference, result.Message);
            return Result.Fail(result.Message ?? "Workflow error.");
        }
    }
}
