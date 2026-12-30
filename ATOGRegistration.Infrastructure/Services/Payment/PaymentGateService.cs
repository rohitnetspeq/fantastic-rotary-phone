using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using ATOGRegistration.Application.DTOs;
using ATOGRegistration.Application.Interfaces;
using ATOGRegistration.Domain.Enums;
using ATOGRegistration.Infrastructure.Data;
using ATOGRegistration.Payment.Interfaces;
using ATOGRegistration.Payment.Models.Dtos;
using ATOGRegistration.Payment.Models.Enums;
using ATOGRegistration.Shared.Models;
using ATOGRegistration.Workflow.Interfaces;
using ATOGRegistration.Workflow.Models.Enums;

namespace ATOGRegistration.Infrastructure.Services.Payment
{
    /// <summary>
    /// Fee stages of form applications. The service is the application's workflow service, otherwise its form's
    /// service; the stage is "submit" for a new or draft application, otherwise the workflow step where the applicant
    /// acts now. A stage whose fee is not set up (no gateway account or fee lines) collects nothing.
    /// A VLE also pays the VLE service fee (IVleFeeGate, CSC wallet) first: before this fee and before submitting.
    /// </summary>
    public class PaymentGateService : IPaymentGateService
    {
        private const string SubmitStage = "submit";

        private readonly ApplicationDbContext _dbContext;
        private readonly IPaymentService _payments;
        private readonly IWorkflowQueryService _workflow;
        private readonly IWorkflowServiceCatalog _services;
        private readonly IVleFeeGate _vleFee;
        private readonly ILogger<PaymentGateService> _logger;

        public PaymentGateService(
            ApplicationDbContext dbContext,
            IPaymentService payments,
            IWorkflowQueryService workflow,
            IWorkflowServiceCatalog services,
            IVleFeeGate vleFee,
            ILogger<PaymentGateService> logger)
        {
            _vleFee = vleFee;
            _dbContext = dbContext;
            _payments = payments;
            _workflow = workflow;
            _services = services;
            _logger = logger;
        }

        public async Task<Result<PaymentGateDto>> GetGateAsync(string? formDefinitionId, string? applicationId, string? stageKey, string userId)
        {
            var result = await DepartmentGateAsync(formDefinitionId, applicationId, stageKey, userId);
            if (result.IsSuccess && result.Data != null)
            {
                var serviceCode = result.Data.ServiceCode
                    ?? (string.IsNullOrWhiteSpace(formDefinitionId) ? null : (await _services.FindForFormAsync(formDefinitionId))?.Code);
                result.Data.Csc = await _vleFee.GetAsync(applicationId, serviceCode);
            }
            return result;
        }

        /// <summary>The department's fee of the stage (the fee stages of Admin → Payments).</summary>
        private async Task<Result<PaymentGateDto>> DepartmentGateAsync(string? formDefinitionId, string? applicationId, string? stageKey, string userId)
        {
            var inactive = new PaymentGateDto { ApplicationId = applicationId };
            applicationId = string.IsNullOrWhiteSpace(applicationId) ? null : applicationId.Trim();

            var application = applicationId == null ? null : await _dbContext.utblFormBuilderApplications
                .AsNoTracking()
                .Where(a => a.Id == applicationId)
                .Select(a => new { a.Id, a.Status })
                .FirstOrDefaultAsync();
            if (application == null)
                applicationId = null; // not saved yet

            // The service: the workflow the application runs on, otherwise its form's
            string? serviceCode = null;
            var running = false;
            if (application != null)
            {
                var instance = await _workflow.GetInstanceBySubjectAsync(application.Id);
                if (instance.Success)
                {
                    serviceCode = instance.Data!.ServiceCode;
                    running = instance.Data.CompletedOn == null;
                }
                formDefinitionId ??= await _dbContext.utblFormBuilderFormSubmissions
                    .AsNoTracking()
                    .Where(s => s.ApplicationId == application.Id)
                    .OrderByDescending(s => s.LastModifiedOn ?? s.SubmittedOn)
                    .Select(s => s.FormDefinitionId)
                    .FirstOrDefaultAsync();
            }
            serviceCode ??= (await _services.FindForFormAsync(formDefinitionId))?.Code;
            if (serviceCode == null)
                return Result<PaymentGateDto>.Succeed(inactive);

            // The stage: named by the page, the submission, or the applicant's workflow step
            if (string.IsNullOrWhiteSpace(stageKey))
            {
                if (application == null || ApplicationStatuses.IsUnsubmitted(application.Status))
                    stageKey = SubmitStage;
                else if (running)
                {
                    var task = await _workflow.GetActionableTaskAsync(application.Id, userId);
                    if (task.Success && task.Data is { CanAct: true } detail && detail.Task.TaskType == WfTaskType.Applicant)
                        stageKey = detail.Task.NodeId;
                }
            }
            var point = string.IsNullOrWhiteSpace(stageKey) ? null : await _payments.GetCollectPointAsync(serviceCode, stageKey.Trim());

            // A bank receipt an officer rejected (e.g. when returning the application) keeps its fee stage open until
            // another receipt is uploaded or the fee is paid online, whatever step the applicant is at now
            if (point == null && application != null && await RejectedReceiptStageAsync(application.Id) is { } rejectedStage)
                point = await _payments.GetCollectPointAsync(serviceCode, rejectedStage);
            if (point == null)
                return Result<PaymentGateDto>.Succeed(inactive);
            if (!point.Payable)
            {
                _logger.LogWarning("Fee stage {Stage} of {Service} is not collected: no active gateway account or fee lines for {Purpose}", point.StageKey, serviceCode, point.Purpose);
                return Result<PaymentGateDto>.Succeed(inactive);
            }

            var gate = new PaymentGateDto
            {
                Active = true,
                ApplicationId = applicationId,
                ServiceCode = serviceCode,
                StageKey = point.StageKey,
                Purpose = point.Purpose,
                Mode = (int)point.Mode,
                Label = point.Label ?? "Fee",
                Online = point.Online,
                AllowOffline = point.AllowOffline,
                CanPayOffline = point.AllowOffline
            };
            if (applicationId == null)
                return Result<PaymentGateDto>.Succeed(gate);

            var quote = await _payments.GetQuoteAsync(applicationId, point.Purpose, userId, serviceCode, point.StageKey);
            if (!quote.Success)
            {
                gate.Reason = quote.Message;
                return Result<PaymentGateDto>.Succeed(gate);
            }

            var q = quote.Data!;
            gate.Total = q.Total;
            gate.Paid = q.Paid != null;
            gate.PaidOrderId = q.Paid?.OrderId;
            gate.PaidTransactionId = q.Paid?.Id;
            gate.AwaitingConfirmation = !gate.Paid && q.Attempts.Any(a => a.Status == PayStatus.Pending);
            gate.Reason = gate.Paid ? null : q.Reason;
            gate.CanPayOffline = q.CanPayOffline;
            gate.OfflineAwaiting = q.AwaitingVerification != null;
            gate.OfflineReceiptNumber = q.AwaitingVerification?.BankReference;
            gate.OfflineRejectedReason = q.LastRejected?.StatusMessage;
            if (point.Label == null && q.Lines.Count == 1)
                gate.Label = q.Lines[0].Label;

            // Nothing to pay (e.g. no line's condition is met, a rate × 0): the stage does not hold the applicant up
            if (!gate.Paid && q.NothingDue)
                gate.Active = false;
            return Result<PaymentGateDto>.Succeed(gate);
        }

        /// <summary>
        /// The fee stage of the newest offline payment of the application, when it was rejected and that fee has not
        /// been paid since (null otherwise).
        /// </summary>
        private async Task<string?> RejectedReceiptStageAsync(string applicationId)
        {
            var payments = await _payments.GetForSubjectAsync(applicationId);
            var latest = payments.Where(p => p.IsOffline).OrderByDescending(p => p.CreatedOn).FirstOrDefault();
            if (latest is not { Status: PayStatus.Rejected } || string.IsNullOrEmpty(latest.StageKey))
                return null;
            return payments.Any(p => p.Purpose == latest.Purpose && p.Status is PayStatus.Success or PayStatus.AwaitingVerification)
                ? null
                : latest.StageKey;
        }

        public async Task<bool> IsReceiptAwaitingVerificationAsync(string applicationId) =>
            (await _payments.GetPaymentStatesAsync(new[] { applicationId })).TryGetValue(applicationId, out var state)
                && state.State == SubjectPaymentStates.AwaitingVerification;

        public async Task<string?> CheckCanSubmitAsync(string? formDefinitionId, string? applicationId, string userId)
        {
            // A VLE pays the VLE service fee first (every submission of theirs; once paid it stays paid)
            if (await _vleFee.CheckAsync(applicationId) is { } vleFeeDue)
                return vleFeeDue;

            var result = await DepartmentGateAsync(formDefinitionId, applicationId, null, userId);
            var gate = result.Data;
            // A bank receipt waiting for verification lets the applicant submit: an officer verifies it at their step
            if (!result.IsSuccess || gate is not { Active: true } || gate.Paid || gate.OfflineAwaiting)
                return null;

            return gate.AwaitingConfirmation
                ? $"Your payment of the {gate.Label} is awaiting confirmation from the bank. You can submit once it is confirmed."
                : gate.AutoSubmit
                    ? $"Pay the {gate.Label} with \"Pay & submit\": the application is submitted as soon as the payment succeeds."
                    : gate.AllowOffline && !gate.Online
                        ? $"Pay the {gate.Label} at the bank with the challan and upload the bank receipt before submitting."
                    : gate.AllowOffline
                        ? $"Pay the {gate.Label} online, or upload the bank receipt if you paid offline, before submitting."
                        : $"Pay the {gate.Label} before submitting.";
        }
    }
}
