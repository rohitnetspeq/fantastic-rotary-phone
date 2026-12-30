using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using ATOGRegistration.Shared.Exceptions;
using ATOGRegistration.Application.DTOs;
using ATOGRegistration.Application.Interfaces;
using ATOGRegistration.Domain.Entities;
using ATOGRegistration.Domain.Enums;
using ATOGRegistration.Infrastructure.Data;
using ATOGRegistration.Shared.Models;
using System.Text.Json;
using Microsoft.Extensions.Configuration;

namespace ATOGRegistration.Infrastructure.Services
{
    public class FormSubmissionService : IFormSubmissionService
    {
        private readonly ILogger<FormSubmissionService> _logger;
        private readonly IJsonBase64ImageProcessor _imageProcessor;
        private readonly ApplicationDbContext _context;
        private readonly IIPAddressService _ipService;
        private readonly ICurrentUserService _currentUserService;
        private readonly IApplicationWorkflowBridge _workflowBridge;
        private readonly IPaymentGateService _paymentGate;
        private readonly IRenewalFormData _renewalData;
        private readonly ILicenceSnapshotRefresher _snapshots;
        private readonly IConfiguration _configuration;

        public FormSubmissionService(ILogger<FormSubmissionService> logger, IJsonBase64ImageProcessor imageProcessor, ApplicationDbContext context, IIPAddressService ipService, ICurrentUserService currentUserService, IApplicationWorkflowBridge workflowBridge, IPaymentGateService paymentGate, IRenewalFormData renewalData,
            ILicenceSnapshotRefresher snapshots, IConfiguration configuration)
        {
            _snapshots = snapshots;
            _renewalData = renewalData;
            _workflowBridge = workflowBridge;
            _paymentGate = paymentGate;
            _context = context;
            _logger = logger;
            _imageProcessor = imageProcessor;
            _ipService = ipService;
            _currentUserService = currentUserService;
            _configuration = configuration;
        }
        public async Task<Result<FormSubmissionDto>> GetByIdAsync(string id)
        {
            try
            {
                //var submission = await _context.utblFormBuilderFormSubmissions
                //    .Include(s => s.FormDefinition)
                //    .FirstOrDefaultAsync(s => s.Id == id);
                var submission = await _context.utblFormBuilderFormSubmissions
                    .Include(s => s.FormDefinition).FirstOrDefaultAsync(s => s.ApplicationId == id);
                if (submission == null)
                    return Result<FormSubmissionDto>.Fail("Form submission not found");

                var dto = MapToDto(submission);
                return Result<FormSubmissionDto>.Succeed(dto);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error retrieving form submission {Id}", id);
                return Result<FormSubmissionDto>.Fail("Error retrieving form submission");
            }
        }
        public async Task<Result<PaginatedResult<FormSubmissionDto>>> GetAllSubmissionListAsync(PagedRequest request, string? applicationId = null)
        {
            try
            {
                var query = _context.utblFormBuilderFormSubmissions
                    .Include(s => s.FormDefinition)
                    .Include(s => s.SubmittedById)
                    .AsQueryable();

                if (!string.IsNullOrEmpty(applicationId))
                    query = query.Where(s => s.ApplicationId == applicationId);

                var totalCount = await query.CountAsync();
                var items = await query
                    .OrderByDescending(s => s.SubmittedOn)
                    .Skip((request.PageNumber - 1) * request.PageSize)
                    .Take(request.PageSize)
                    .ToListAsync();

                var dtos = items.Select(MapToDto).ToList();
                var paginatedResult = new PaginatedResult<FormSubmissionDto>(dtos, totalCount, request.PageNumber, request.PageSize);

                return Result<PaginatedResult<FormSubmissionDto>>.Succeed(paginatedResult);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error retrieving form submissions");
                return Result<PaginatedResult<FormSubmissionDto>>.Fail("Error retrieving form submissions");
            }
        }
        public async Task<Result<FormSubmissionDto>> SubmitFormAsync(SubmitFormDto submitDto, string userId)
        {
            try
            {
                if (await CreatorOnlyProblemAsync(submitDto.ApplicationId, userId, ApplicationStatus.Draft, ApplicationStatus.PaymentPending, ApplicationStatus.Returned) is { } notYours)
                    return Result<FormSubmissionDto>.Fail(notYours);

                var formDefinition = await _context.utblFormBuilderFormDefinitions.FindAsync(submitDto.FormDefinitionId);
                if (formDefinition == null)
                    return Result<FormSubmissionDto>.Fail("Form definition not found");
                if (formDefinition.Audience == FormAudience.OfficerReport)
                    return Result<FormSubmissionDto>.Fail("This form is a report officers fill at a workflow step; it cannot be submitted as an application.");
                // SERVER-SIDE VALIDATION (also when the finished form is saved to pay its fee)
                var awaitingPayment = submitDto.SaveAsDraft && submitDto.AwaitingPayment;
                if (submitDto.IsFinalSubmit || awaitingPayment)
                {
                    var validationErrors = _ipService.Validate(formDefinition.SchemaJson, submitDto.FormData);
                    if (validationErrors.Any())
                    {
                        // Don't save anything.
                        return Result<FormSubmissionDto>.Fail("Please correct the form validation errors.");
                    }
                }

                // A fee collected at submission (Admin ? Payments ? Fee stages) must be paid first
                if (!submitDto.SaveAsDraft
                    && await _paymentGate.CheckCanSubmitAsync(formDefinition.Id, submitDto.ApplicationId, userId) is { } feeDue)
                    return Result<FormSubmissionDto>.Fail(feeDue);

                string applicationId = submitDto.ApplicationId ?? Guid.NewGuid().ToString();
                string AppNumber = GenerateApplicationNumber();
                ApplicationStatus appStatus = !submitDto.SaveAsDraft ? ApplicationStatus.Submitted
                    : awaitingPayment ? ApplicationStatus.PaymentPending : ApplicationStatus.Draft;
                var ipResult = await _ipService.GetIPAddress();

                // A renewal says so (data.isRenewal, data.renewalDaysLate) from the licence records, not the browser
                await _renewalData.ApplyAsync(applicationId, formDefinition.Id, submitDto.FormData);

                // Process base64 images in form data and convert to file URLs
                var formDataJson = JsonSerializer.Serialize(submitDto.FormData);
                if (_imageProcessor.ContainsBase64Images(formDataJson))
                {
                    _logger.LogInformation("Processing {Count} base64 images in form submission data",
                        _imageProcessor.CountBase64Images(formDataJson));
                    formDataJson = await _imageProcessor.ProcessJsonAsync(formDataJson, $"forms/submissions/{applicationId}");
                }
                var parID = new SqlParameter("@AppId", applicationId);
                //if (!string.IsNullOrEmpty(submitDto.ApplicationId))
                //    parID.Value = submitDto.ApplicationId;
                var parAppNumber = new SqlParameter("@AppNumber", AppNumber);
                var parAppType = new SqlParameter("@AppType", formDefinition.Name);//Form Name
                var parFormDefinitionId = new SqlParameter("@FormDefinitionId", formDefinition.Id);//Form Defination Id
                var parAppStatus = new SqlParameter("@Status", ProcedureStatus(appStatus));
                // Dynamic forms have no survey; the procedure still takes the parameter
                var parSurveyId = new SqlParameter("@SurveyID", DBNull.Value);
                var parIsConverted = new SqlParameter("@IsConverted", false);
                var parFormJson = new SqlParameter("@FormJson", formDataJson);
                var parUserID = new SqlParameter("@UserID", userId);
                var parIPAddress = new SqlParameter("@IPAddress", ipResult.Data);

                var result = await _context.SPMessages.FromSqlRaw("udspFormSubmissionSave @AppId, @AppNumber, @AppType,@FormDefinitionId,@Status, @SurveyID, @IsConverted, @FormJson, @UserID, @IPAddress",
                    parID, parAppNumber, parAppType, parFormDefinitionId, parAppStatus, parSurveyId, parIsConverted, parFormJson, parUserID, parIPAddress).ToListAsync();
                await SetPaymentPendingAsync(applicationId, appStatus);
                var submission = new utblFormBuilderFormSubmission
                {
                    ApplicationId = applicationId,
                    FormDefinitionId = submitDto.FormDefinitionId,
                    DataJson = formDataJson,
                    SubmittedOn = DateTime.UtcNow,
                    SubmittedById = userId
                };
                if (appStatus == ApplicationStatus.Submitted)
                    await NotifyWorkflowAsync(applicationId, formDefinition.Id, userId);

                var dto = MapToDto(submission);
                dto.ApplicationId = applicationId;
                return Result<FormSubmissionDto>.Succeed(dto, "Form submitted successfully");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error submitting form");
                return Result<FormSubmissionDto>.Fail(ex is UploadRejectedException ? ex.Message : "Error submitting form");
            }

        }
        public async Task<Result<FormEditDto>> GetFormForEditAsync(string formDefinitionId, string applicationId, string userId)
        {
            try
            {
                // Someone else's draft cannot be opened at all (view or edit)
                if (await CreatorOnlyProblemAsync(applicationId, userId, ApplicationStatus.Draft, ApplicationStatus.PaymentPending) is { } notYours)
                    return Result<FormEditDto>.Fail(notYours);

                var AppDtls = await _context.FormEditDtos.FromSqlInterpolated($@"EXEC dbo.udspGetFormApplicationDetails @AppId = {applicationId},@FormDefinitionID = {formDefinitionId}").ToListAsync();
                var dto = AppDtls.FirstOrDefault();
                if (dto == null)
                {
                    return Result<FormEditDto>.Fail("Submitted form data not found");
                }

                // Resolve applicant name from configured dynamic form field
                dto.ApplicantName = ResolveApplicantName(formDefinitionId, dto.DataJson);

                // A bank receipt waiting for an officer is the status shown (StatusName stays for the role checks)
                if (await _paymentGate.IsReceiptAwaitingVerificationAsync(applicationId))
                {
                    dto.StatusDisplayName = ATOGRegistration.Payment.Models.Dtos.SubjectPaymentStates.AwaitingVerificationStatus;
                    dto.StatusColor = "warning";
                }
                // The applicant (or whoever filed it) gets the applicant's version, officers theirs when it is set
                var createdBy = await _context.utblFormBuilderApplications.AsNoTracking()
                    .Where(a => a.Id == applicationId).Select(a => a.CreatedById).FirstOrDefaultAsync();
                dto.Print = FormPrintSettingsDto.Parse(await _context.utblFormBuilderFormDefinitions.AsNoTracking()
                    .Where(f => f.Id == formDefinitionId).Select(f => f.PrintSettingsJson).FirstOrDefaultAsync())
                    .ForViewer(createdBy == userId);
                return Result<FormEditDto>.Succeed(dto, "Form loaded successfully");

            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error retrieving submitted form for editing");
                return Result<FormEditDto>.Fail("Error retrieving submitted form");
            }
        }
        public async Task<Result<FormEditDto>> GetFormForConvertAsync(string formDefinitionId, string applicationId, string userId)
        {
            try
            {
                var AppDtls = await _context.FormEditDtos.FromSqlInterpolated($@"EXEC dbo.udspGetFormApplicationDetails @AppId = {applicationId},@FormDefinitionID = {formDefinitionId}").ToListAsync();
                var dto = AppDtls.FirstOrDefault();
                if (dto == null)
                {
                    return Result<FormEditDto>.Fail("Submitted form data not found");
                }
                return Result<FormEditDto>.Succeed(dto, "Form loaded successfully");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error retrieving submitted form for editing");
                return Result<FormEditDto>.Fail("Error retrieving submitted form");
            }
        }
        public async Task<Result<FormSubmissionDto>> SaveDraftAsync(SubmitFormDto submitDto, string userId)
        {
            try
            {
                if (await CreatorOnlyProblemAsync(submitDto.ApplicationId, userId, ApplicationStatus.Draft, ApplicationStatus.PaymentPending, ApplicationStatus.Returned) is { } notYours)
                    return Result<FormSubmissionDto>.Fail(notYours);

                var formDefinition = await _context.utblFormBuilderFormDefinitions.FindAsync(submitDto.FormDefinitionId);
                if (formDefinition == null)
                    return Result<FormSubmissionDto>.Fail("Form definition not found");
                if (formDefinition.Audience == FormAudience.OfficerReport)
                    return Result<FormSubmissionDto>.Fail("This form is a report officers fill at a workflow step; it cannot be submitted as an application.");

                await _renewalData.ApplyAsync(submitDto.ApplicationId, formDefinition.Id, submitDto.FormData);

                // Process base64 images in form data and convert to file URLs
                var formDataJson = JsonSerializer.Serialize(submitDto.FormData);
                if (_imageProcessor.ContainsBase64Images(formDataJson))
                {
                    _logger.LogInformation("Processing {Count} base64 images in draft submission data",
                        _imageProcessor.CountBase64Images(formDataJson));
                    formDataJson = await _imageProcessor.ProcessJsonAsync(formDataJson, $"forms/drafts/{submitDto.ApplicationId}");
                }

                var submission = new utblFormBuilderFormSubmission
                {
                    FormDefinitionId = submitDto.FormDefinitionId,
                    ApplicationId = submitDto.ApplicationId,
                    DataJson = formDataJson,
                    //Status = Domain.Enums.FormStatus.Draft,
                    //CurrentStep = submitDto.StepNumber ?? 1,
                    //IsFinalSubmission = false,
                    SubmittedOn = DateTime.UtcNow,
                    SubmittedById = userId
                };

                _context.utblFormBuilderFormSubmissions.Add(submission);
                await _context.SaveChangesAsync();

                //Audit Logs
                var nameElement = GetFormValue(submitDto.FormData, "name");
                var ipResult = await _ipService.GetIPAddress();
                var userName = await _ipService.GetProfileNameByUserIdAsync(userId);
                var auditLog = new utblGenAuditLog
                {
                    //AuditLogID = Guid.NewGuid(),
                    SourceName = "utblFormBuilderFormSubmissions",
                    IDCode = submitDto.ApplicationId,
                    Action = $"{nameElement.HasValue} details have been Updated successfully",
                    Status = "Draft",
                    IPAddress = ipResult.Data,
                    ActionTakenBy = userId,
                    ActionTakenByName = userName.Data,
                };
                _context.utblGenAuditLogs.Add(auditLog);
                await _context.SaveChangesAsync();

                var dto = MapToDto(submission);
                return Result<FormSubmissionDto>.Succeed(dto, "Draft saved successfully");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error saving draft");
                return Result<FormSubmissionDto>.Fail(ex is UploadRejectedException ? ex.Message : "Error saving draft");
            }
        }

        public async Task<Result<FormSubmissionDto>> UpdateSubmissionAsync(string id, UpdateFormDto submitDto, string userId)
        {
            try
            {
                if (await CreatorOnlyProblemAsync(submitDto.ApplicationId, userId, ApplicationStatus.Draft, ApplicationStatus.PaymentPending, ApplicationStatus.Returned) is { } notYours)
                    return Result<FormSubmissionDto>.Fail(notYours);

                var formDefinition = await _context.utblFormBuilderFormDefinitions.FindAsync(submitDto.FormDefinitionId);
                if (formDefinition == null)
                    return Result<FormSubmissionDto>.Fail("Form definition not found");
                if (formDefinition.Audience == FormAudience.OfficerReport)
                    return Result<FormSubmissionDto>.Fail("This form is a report officers fill at a workflow step; it cannot be submitted as an application.");
                // SERVER-SIDE VALIDATION (also when the finished form is saved to pay its fee)
                if (submitDto.IsFinalSubmit || (submitDto.SaveOnly && submitDto.AwaitingPayment))
                {
                    var validationErrors = _ipService.Validate(formDefinition.SchemaJson, submitDto.FormData);
                    if (validationErrors.Any())
                    {
                        // Don't save anything.
                        return Result<FormSubmissionDto>.Fail("Please correct the form validation errors.");
                    }
                }
                // Saved before paying a fee stage that submits once paid: the status stays as it is
                if (submitDto.SaveOnly)
                    submitDto.IsFinalSubmit = false;
                ApplicationStatus appStatus = submitDto.IsFinalSubmit ? ApplicationStatus.Submitted : ApplicationStatus.Draft;

                // Opened by a workflow "open page" action (e.g. Convert Form B to Form A): the status stays as it is
                var fromWorkflowAction = !string.IsNullOrWhiteSpace(submitDto.WorkflowActionKey);

                // The applicant submits (a draft, or at their workflow step): the stage's fee must be paid first
                if (submitDto.IsFinalSubmit && !fromWorkflowAction && _currentUserService.Role is not "HQ Official"
                    && await _paymentGate.CheckCanSubmitAsync(formDefinition.Id, submitDto.ApplicationId, userId) is { } feeDue)
                    return Result<FormSubmissionDto>.Fail(feeDue);

                if (_currentUserService.Role is "HQ Official" || fromWorkflowAction || submitDto.SaveOnly)
                {
                    var existingApplication = await _context.utblFormBuilderApplications
                        .Where(x => x.Id == submitDto.ApplicationId)
                        .FirstOrDefaultAsync();

                    if (existingApplication is not null)
                        appStatus = existingApplication.Status;
                    // The finished draft goes to pay its fee (a returned application keeps its status: the workflow has it)
                    if (submitDto.SaveOnly && submitDto.AwaitingPayment && ApplicationStatuses.IsUnsubmitted(appStatus))
                        appStatus = ApplicationStatus.PaymentPending;
                }

                var ipResult = await _ipService.GetIPAddress();

                // The answers before this save, for the workflow history ("Changed details")
                var previousDataJson = string.IsNullOrEmpty(submitDto.ApplicationId) ? null : await _context.utblFormBuilderFormSubmissions
                    .AsNoTracking()
                    .Where(s => s.ApplicationId == submitDto.ApplicationId)
                    .OrderByDescending(s => s.LastModifiedOn ?? s.SubmittedOn)
                    .Select(s => s.DataJson)
                    .FirstOrDefaultAsync();

                // A page opened by an after-end action: it must still be offered to this user; an "edit" action may
                // change only its questions (every other answer is kept as it was)
                PageActionScopeDto? pageScope = null;
                if (fromWorkflowAction && !string.IsNullOrEmpty(submitDto.ApplicationId))
                {
                    var scope = await _workflowBridge.GetPageActionScopeAsync(submitDto.ApplicationId, submitDto.WorkflowActionKey!, userId);
                    if (!scope.IsSuccess)
                        return Result<FormSubmissionDto>.Fail(scope.Message ?? "This action is no longer available.");
                    pageScope = scope.Data;
                    if (pageScope is { IsEdit: true })
                        KeepAnswers(submitDto.FormData, previousDataJson, pageScope.EditableFields.ToHashSet(StringComparer.Ordinal));
                }

                await _renewalData.ApplyAsync(submitDto.ApplicationId, formDefinition.Id, submitDto.FormData);

                // Returned for the payment only (e.g. another bank receipt): the answers stay as they were submitted
                var keepAnswers = previousDataJson != null && !string.IsNullOrEmpty(submitDto.ApplicationId) && !fromWorkflowAction
                    && await _workflowBridge.IsPaymentOnlyReturnAsync(submitDto.ApplicationId, userId);

                // Process base64 images in form data and convert to file URLs
                var formDataJson = keepAnswers ? previousDataJson! : JsonSerializer.Serialize(submitDto.FormData);
                if (_imageProcessor.ContainsBase64Images(formDataJson))
                {
                    _logger.LogInformation("Processing {Count} base64 images in updated submission data",
                        _imageProcessor.CountBase64Images(formDataJson));
                    formDataJson = await _imageProcessor.ProcessJsonAsync(formDataJson, $"forms/submissions/{submitDto.ApplicationId}");
                }
                var parID = new SqlParameter("@SubmissionID", id);//Submission ID
                var parAppID = new SqlParameter("@AppID", submitDto.ApplicationId);//Application ID
                var parAppType = new SqlParameter("@AppType", formDefinition.Name);//Form Name
                var parFormDefinitionId = new SqlParameter("@FormDefinitionId", formDefinition.Id);//Form Defination Id
                var parAppStatus = new SqlParameter("@Status", ProcedureStatus(appStatus));
                // Dynamic forms have no survey; the procedure still takes the parameter
                var parSurveyId = new SqlParameter("@SurveyID", DBNull.Value);
                var parIsConverted = new SqlParameter("@IsConverted", submitDto.IsConverted);
                var parFormJson = new SqlParameter("@FormJson", formDataJson);
                var parUserID = new SqlParameter("@UserID", userId);
                // No request when a payment confirmed in the background submits the application
                var parIPAddress = new SqlParameter("@IPAddress", ipResult.Data ?? "0.0.0.0");

                var result = await _context.SPMessages.FromSqlRaw("udspFormSubmissionUpdate @SubmissionID,@AppID, @AppType,@FormDefinitionId,@Status, @SurveyID, @IsConverted, @FormJson, @UserID, @IPAddress",
                    parID, parAppID, parAppType, parFormDefinitionId, parAppStatus, parSurveyId, parIsConverted, parFormJson, parUserID, parIPAddress).ToListAsync();
                if (!string.IsNullOrEmpty(submitDto.ApplicationId))
                    await SetPaymentPendingAsync(submitDto.ApplicationId, appStatus);

                var submission = new utblFormBuilderFormSubmission
                {
                    ApplicationId = submitDto.ApplicationId,
                    FormDefinitionId = submitDto.FormDefinitionId,
                    DataJson = formDataJson,
                    SubmittedOn = DateTime.UtcNow,
                    SubmittedById = userId
                };

                //// Audit Logs
                //var nameElement = GetFormValue(submitDto.FormData, "name");
                //var userName = await _ipService.GetProfileNameByUserIdAsync(userId);
                //var auditLog = new utblGenAuditLog
                //{
                //    //AuditLogID = Guid.NewGuid(),
                //    SourceName = "utblFormBuilderFormSubmissions",
                //    IDCode = submitDto.ApplicationId,
                //    Action = $"{nameElement.HasValue} details have been Updated successfully",
                //    Status = appStatus.ToString(),
                //    IPAddress = ipResult.Data,
                //    ActionTakenBy = userId,
                //    ActionTakenByName = userName.Data,
                //};
                //_context.utblGenAuditLogs.Add(auditLog);

                // Before a resubmission moves the workflow, so the history reads "Changed details" then "Resubmit"
                if (!ApplicationStatuses.IsUnsubmitted(appStatus) && !string.IsNullOrEmpty(submitDto.ApplicationId))
                    await _workflowBridge.RecordChangesAsync(submitDto.ApplicationId, formDefinition.Id, previousDataJson, formDataJson, userId);

                if (fromWorkflowAction && !string.IsNullOrEmpty(submitDto.ApplicationId))
                {
                    // The form is saved; a failure to record the action is logged, not shown as a failed save
                    var recorded = await _workflowBridge.CompletePageActionAsync(submitDto.ApplicationId, submitDto.WorkflowActionKey!, null, userId);
                    if (!recorded.IsSuccess)
                        _logger.LogWarning("Workflow action {Action} could not be recorded for {ApplicationId}: {Message}", submitDto.WorkflowActionKey, submitDto.ApplicationId, recorded.Message);

                    // The issued licence and documents print the changed details too
                    if (pageScope is { IsEdit: true, RefreshDocuments: true })
                    {
                        try
                        {
                            var refreshed = await _snapshots.RefreshAsync(submitDto.ApplicationId);
                            _logger.LogInformation("{Count} issued licences / documents of {ApplicationId} print the edited details", refreshed, submitDto.ApplicationId);
                        }
                        catch (Exception ex)
                        {
                            _logger.LogError(ex, "The issued documents of {ApplicationId} could not be updated after the edit", submitDto.ApplicationId);
                        }
                    }
                }
                else if (appStatus == ApplicationStatus.Submitted && !string.IsNullOrEmpty(submitDto.ApplicationId))
                    await NotifyWorkflowAsync(submitDto.ApplicationId, formDefinition.Id, userId);

                var dto = MapToDto(submission);
                return Result<FormSubmissionDto>.Succeed(dto, "Form updated successfully");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error updating form submission {Id}", id);
                return Result<FormSubmissionDto>.Fail(ex is UploadRejectedException ? ex.Message : "Error updating form submission");
            }
        }

        /// <summary>
        /// A draft (and an application returned to its applicant for correction) belongs to the user who created it:
        /// only that user may open, save or submit it — Super Admin included, whose permission bypass does not apply
        /// here. Returns the message to show, or null when allowed (new applications, other statuses, or the creator).
        /// </summary>
        /// <summary>Puts back the saved answer of every question outside <paramref name="editable"/> (added, changed or removed).</summary>
        public static void KeepAnswers(Dictionary<string, object> formData, string? savedJson, IReadOnlySet<string> editable)
        {
            var saved = string.IsNullOrWhiteSpace(savedJson) ? new Dictionary<string, object>()
                : JsonSerializer.Deserialize<Dictionary<string, object>>(savedJson) ?? new Dictionary<string, object>();
            foreach (var key in formData.Keys.Where(k => !editable.Contains(k)).ToList())
            {
                if (saved.TryGetValue(key, out var value))
                    formData[key] = value;
                else
                    formData.Remove(key);
            }
            foreach (var (key, value) in saved.Where(s => !editable.Contains(s.Key) && !formData.ContainsKey(s.Key)))
                formData[key] = value;
        }

        private async Task<string?> CreatorOnlyProblemAsync(string? applicationId, string userId, params ApplicationStatus[] creatorOnlyStatuses)
        {
            if (string.IsNullOrWhiteSpace(applicationId))
                return null; // a new application: the current user is creating it

            var application = await _context.utblFormBuilderApplications
                .AsNoTracking()
                .Where(a => a.Id == applicationId)
                .Select(a => new { a.Status, a.CreatedById })
                .FirstOrDefaultAsync();

            if (application == null || !creatorOnlyStatuses.Contains(application.Status) || application.CreatedById == userId)
                return null;

            _logger.LogWarning("User {UserId} was refused application {ApplicationId} ({Status}) created by {CreatorId}",
                userId, applicationId, application.Status, application.CreatedById);
            return ApplicationStatuses.IsUnsubmitted(application.Status)
                ? "This draft belongs to another user. Only the person who created it can open, edit or submit it."
                : "Only the applicant who created this application can correct and resubmit it.";
        }

        /// <summary>
        /// The status the save procedures are given: Payment pending is saved as a draft (the procedures stamp SubmittedOn
        /// and write the audit for any other status), then set (<see cref="SetPaymentPendingAsync"/>).
        /// </summary>
        private static ApplicationStatus ProcedureStatus(ApplicationStatus status) =>
            status == ApplicationStatus.PaymentPending ? ApplicationStatus.Draft : status;

        private async Task SetPaymentPendingAsync(string applicationId, ApplicationStatus status)
        {
            if (status != ApplicationStatus.PaymentPending)
                return;
            await _context.utblFormBuilderApplications
                .Where(a => a.Id == applicationId && a.Status == ApplicationStatus.Draft)
                .ExecuteUpdateAsync(setters => setters.SetProperty(a => a.Status, ApplicationStatus.PaymentPending));
        }

        /// <summary>
        /// Starts or resubmits the workflow when the service has the engine enabled. The submission is already saved
        /// by the stored procedure, so a workflow failure is logged rather than failing the submission.
        /// </summary>
        public async Task<Result> SubmitSavedAsync(string applicationId, string userId)
        {
            var application = await _context.utblFormBuilderApplications
                .AsNoTracking()
                .Where(a => a.Id == applicationId)
                .Select(a => new { a.Id, a.Status, a.SurveyID })
                .FirstOrDefaultAsync();
            if (application == null)
                return Result.Fail("The application was not found.");
            if (application.Status is not (ApplicationStatus.Draft or ApplicationStatus.PaymentPending or ApplicationStatus.Returned))
                return Result.Succeed("The application is already submitted.");

            var submission = await _context.utblFormBuilderFormSubmissions
                .AsNoTracking()
                .Where(s => s.ApplicationId == applicationId)
                .OrderByDescending(s => s.LastModifiedOn ?? s.SubmittedOn)
                .Select(s => new { s.Id, s.FormDefinitionId, s.DataJson })
                .FirstOrDefaultAsync();
            if (submission == null)
                return Result.Fail("The application has no saved details.");

            var formData = JsonSerializer.Deserialize<Dictionary<string, object>>(string.IsNullOrWhiteSpace(submission.DataJson) ? "{}" : submission.DataJson)
                ?? new Dictionary<string, object>();
            var updated = await UpdateSubmissionAsync(submission.Id, new UpdateFormDto
            {
                SubmissionId = submission.Id,
                FormDefinitionId = submission.FormDefinitionId,
                ApplicationId = applicationId,
                FormData = formData,
                IsFinalSubmit = true
            }, userId);
            return updated.IsSuccess ? Result.Succeed(updated.Message) : Result.Fail(updated.Message ?? "The application could not be submitted.");
        }

        private async Task NotifyWorkflowAsync(string applicationId, string formDefinitionId, string userId)
        {
            try
            {
                await _workflowBridge.OnFinalSubmitAsync(applicationId, formDefinitionId, userId);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Workflow could not be started/resubmitted for application {ApplicationId}", applicationId);
            }
        }

        public async Task<Result<bool>> DeleteAsync(string id, string userId)
        {
            try
            {
                var submission = await _context.utblFormBuilderFormSubmissions.FindAsync(id);
                if (submission == null)
                    return Result<bool>.Fail("Form submission not found");

                _context.utblFormBuilderFormSubmissions.Remove(submission);
                await _context.SaveChangesAsync();
                //Augit Logs
                var ipResult = await _ipService.GetIPAddress();
                var userName = await _ipService.GetProfileNameByUserIdAsync(userId);
                var auditLog = new utblGenAuditLog
                {
                    //AuditLogID = Guid.NewGuid(),
                    SourceName = "utblFormBuilderFormSubmissions",
                    IDCode = submission.ApplicationId,
                    Action = $"{submission.ApplicationId} details have been Removed successfully",
                    Status = "Removed",
                    IPAddress = ipResult.Data,
                    ActionTakenBy = userId,
                    ActionTakenByName = userName.Data,
                };
                _context.utblGenAuditLogs.Add(auditLog);
                await _context.SaveChangesAsync();
                return Result<bool>.Succeed(true, "Form submission deleted successfully");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error deleting form submission {Id}", id);
                return Result<bool>.Fail("Error deleting form submission");
            }
        }
        public async Task<Result<List<FormSubmissionDto>>> GetByApplicationIdAsync(string applicationId)
        {
            try
            {
                //var submissions = await _context.utblFormBuilderFormSubmissions.Include(s => s.FormDefinition).Include(s => s.SubmittedByUser).Where(s => s.ApplicationId == applicationId).OrderByDescending(s => s.SubmittedOn).ToListAsync();
                var submissions = await _context.utblFormBuilderFormSubmissions.Include(s => s.FormDefinition).Where(s => s.ApplicationId == applicationId).OrderByDescending(s => s.SubmittedOn).ToListAsync();

                var dtos = submissions.Select(MapToDto).ToList();
                return Result<List<FormSubmissionDto>>.Succeed(dtos);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error retrieving submissions for application {ApplicationId}", applicationId);
                return Result<List<FormSubmissionDto>>.Fail("Error retrieving form submissions");
            }
        }
        public async Task<Result<bool>> ValidateFormDataAsync(string formDefinitionId, Dictionary<string, object> formData, int? stepNumber = null)
        {
            try
            {
                var formDefinition = await _context.utblFormBuilderFormDefinitions.FindAsync(formDefinitionId);
                if (formDefinition == null)
                    return Result<bool>.Fail("Form definition not found");

                // Parse SurveyJS schema
                var schema = JsonSerializer.Deserialize<Dictionary<string, object>>(formDefinition.SchemaJson);
                if (schema == null)
                    return Result<bool>.Fail("Invalid form schema");

                // TODO: Implement SurveyJS validation logic based on schema
                // For now, return success - validation will be enhanced with SurveyJS integration
                return Result<bool>.Succeed(true, "Validation successful");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error validating form data for definition {FormDefinitionId}", formDefinitionId);
                return Result<bool>.Fail("Error validating form data");
            }
        }
        public async Task<Result<Dictionary<string, object>>> GetSubmissionDataAsync(string submissionId)
        {
            try
            {
                var submission = await _context.utblFormBuilderFormSubmissions.FindAsync(submissionId);
                if (submission == null)
                    return Result<Dictionary<string, object>>.Fail("Form submission not found");

                var data = JsonSerializer.Deserialize<Dictionary<string, object>>(submission.DataJson);
                if (data == null)
                    return Result<Dictionary<string, object>>.Fail("Invalid submission data");

                return Result<Dictionary<string, object>>.Succeed(data);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error retrieving submission data for {SubmissionId}", submissionId);
                return Result<Dictionary<string, object>>.Fail("Error retrieving submission data");
            }
        }
        private FormSubmissionDto MapToDto(utblFormBuilderFormSubmission submission)
        {
            return new FormSubmissionDto
            {
                Id = submission.Id,
                FormDefinitionId = submission.FormDefinitionId,
                ApplicationId = submission.ApplicationId,
                SubmittedData = submission.DataJson,
                //Status = submission.Status.ToString(),
                //CurrentStep = submission.CurrentStep,
                //IsFinalSubmission = submission.IsFinalSubmission,
                SubmittedOn = submission.SubmittedOn,
                SubmittedBy = submission.SubmittedById,
                //SubmittedBy = submission.SubmittedByUser?.FullName

            };
        }
        private string GenerateApplicationNumber()
        {
            return $"APP-{DateTime.UtcNow:yyyyMMdd}-{Guid.NewGuid().ToString("N").Substring(0, 8).ToUpper()}";
        }
        private JsonElement? GetFormValue(Dictionary<string, object> formData, string key)
        {
            if (!formData.TryGetValue(key, out var value) || value == null)
            {
                return null;
            }

            if (value is JsonElement jsonElement && jsonElement.ValueKind != JsonValueKind.Null && jsonElement.ValueKind != JsonValueKind.Undefined)
            {
                return jsonElement;
            }

            return null;
        }
        private string? ResolveApplicantName(string formDefinitionId, string? dataJson)
        {
            if (string.IsNullOrWhiteSpace(dataJson))
                return null;
            
            var nameField = _configuration[$"ApplicationList:Forms:{formDefinitionId}:NameField"];

            if (string.IsNullOrWhiteSpace(nameField))
                nameField = "name";

            try
            {
                using var document = JsonDocument.Parse(dataJson);
                if (document.RootElement.ValueKind != JsonValueKind.Object)
                    return null;
                if (!document.RootElement.TryGetProperty(nameField, out var value))
                    return null;
                if (value.ValueKind != JsonValueKind.String)
                    return null;
                var name = value.GetString();
                return string.IsNullOrWhiteSpace(name) ? null : name.Trim();
            }
            catch (JsonException)
            {
                return null;
            }
        }
    }

}
