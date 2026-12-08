using Microsoft.Extensions.Logging;
using ATOGRegistration.Application.DTOs;
using ATOGRegistration.Application.Interfaces;
using ATOGRegistration.Payment.Interfaces;
using ATOGRegistration.Payment.Models.Dtos;
using ATOGRegistration.Shared.Models;
using ATOGRegistration.Workflow.Interfaces;
using ATOGRegistration.Workflow.Models.Dtos.Graph;

namespace ATOGRegistration.Infrastructure.Services.Payment
{
    /// <summary>
    /// Officers assess a fee at the workflow step that says so (ReviewParams.FeeAssessment): only the officer who can act
    /// there, for that fee, and changing only what the step allows (ATOGRegistration.Payment checks it against the fee as it is).
    /// </summary>
    public class FeeAssessmentDeskService : IFeeAssessmentDeskService
    {
        private readonly IPaymentService _payments;
        private readonly IWorkflowQueryService _workflow;
        private readonly ILogger<FeeAssessmentDeskService> _logger;

        public FeeAssessmentDeskService(IPaymentService payments, IWorkflowQueryService workflow, ILogger<FeeAssessmentDeskService> logger)
        {
            _payments = payments;
            _workflow = workflow;
            _logger = logger;
        }

        public async Task<Result> SaveAsync(FeeAssessmentSaveDto request, string userId, CancellationToken cancellationToken = default)
        {
            var task = (await _workflow.GetActionableTaskAsync(request.SubjectId, userId, cancellationToken)).Data;
            if (task is not { CanAct: true, FeeAssessment: { } settings } || !string.Equals(settings.Purpose?.Trim(), request.Purpose, StringComparison.OrdinalIgnoreCase))
                return Result.Fail("You cannot assess this fee now: it is assessed by the officer of the step that asks for it.");

            var result = await _payments.SaveAssessmentAsync(new SaveFeeAssessmentRequest
            {
                SubjectId = request.SubjectId,
                Purpose = request.Purpose,
                Recalculate = request.Recalculate,
                Remarks = request.Remarks,
                StepName = task.Task.NodeName,
                Source = "officer",
                Allowed = Allowed(settings),
                Items = request.Items.Select(i => new FeeAssessmentItemDto
                {
                    Key = i.Key, Label = i.Label, Amount = i.Amount, Exempt = i.Exempt, ExemptReason = i.ExemptReason, Note = i.Note
                }).ToList()
            }, userId, cancellationToken);
            if (!result.Success)
                return Result.Fail(result.Message ?? "The fee assessment could not be saved.");

            _logger.LogInformation("Fee {Purpose} of {Subject} assessed at {Step} by {User}: ₹{Total}", request.Purpose, request.SubjectId, task.Task.NodeName, userId, result.Data!.Total);
            return Result.Succeed(request.Recalculate
                ? $"The fee is worked out from its fee lines again: ₹{result.Data.Total:N2}."
                : $"Fee assessment saved: ₹{result.Data.Total:N2}.");
        }

        public static FeeAssessmentPermissions Allowed(FeeAssessmentSettings settings) => new()
        {
            CanChangeAmounts = settings.CanChangeAmounts,
            CanAddItems = settings.CanAddItems,
            CanRemoveItems = settings.CanRemoveItems,
            CanExempt = settings.CanExempt,
            CanRecalculate = settings.CanRecalculate
        };

        /// <summary>
        /// The fee as the workflow panel shows it: to change as the step allows (<paramref name="settings"/>), or
        /// read-only for an officer whose step does not assess it (null).
        /// </summary>
        public static WorkflowFeeAssessmentDto ToPanel(FeeAssessmentDto fee, FeeAssessmentSettings? settings) => new()
        {
            SubjectId = fee.SubjectId,
            Purpose = fee.Purpose,
            ReadOnly = settings == null,
            Label = string.IsNullOrWhiteSpace(settings?.Label) ? "Fee assessment" : settings.Label.Trim(),
            CanChangeAmounts = settings?.CanChangeAmounts == true,
            CanAddItems = settings?.CanAddItems == true,
            CanRemoveItems = settings?.CanRemoveItems == true,
            CanExempt = settings?.CanExempt == true,
            CanRecalculate = settings?.CanRecalculate == true && fee.IsAssessed,
            SuggestedItems = settings == null ? new List<string>()
                : settings.SuggestedItems.Where(s => !string.IsNullOrWhiteSpace(s)).Select(s => s.Trim()).Distinct().ToList(),
            Items = fee.Items.Select(i => new FeeAssessmentItemViewDto
            {
                Key = i.Key, Label = i.Label, Amount = i.Amount, Exempt = i.Exempt, ExemptReason = i.ExemptReason, Note = i.Note, FromFeeLine = i.RuleId != null
            }).ToList(),
            Total = fee.Total,
            IsAssessed = fee.IsAssessed,
            CalculationError = fee.CalculationError,
            LockedReason = fee.LockedReason,
            History = fee.History.Select(h => new WorkflowFeeAssessmentHistoryDto
            {
                Total = h.Total, Recalculated = h.Recalculated, ItemCount = h.ItemCount, Remarks = h.Remarks, StepName = h.StepName,
                AssessedBy = h.AssessedByName ?? (h.Source == "integration" ? "Service's own code" : null), AssessedOn = h.AssessedOn
            }).ToList()
        };
    }
}
