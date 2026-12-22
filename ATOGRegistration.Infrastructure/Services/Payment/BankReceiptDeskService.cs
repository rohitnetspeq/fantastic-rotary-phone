using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using ATOGRegistration.Application.DTOs;
using ATOGRegistration.Application.Interfaces;
using ATOGRegistration.Infrastructure.Data;
using ATOGRegistration.Payment.Interfaces;
using ATOGRegistration.Payment.Models.Dtos;
using ATOGRegistration.Payment.Models.Enums;
using ATOGRegistration.Shared.Models;
using ATOGRegistration.Workflow.Interfaces;
using ATOGRegistration.Workflow.Models.Dtos.Runtime;

namespace ATOGRegistration.Infrastructure.Services.Payment
{
    /// <summary>
    /// The Bank Receipts desk: receipts awaiting verification (ATOGRegistration.Payment), each shown to the officers the
    /// application's workflow lets verify it now (IWorkflowQueryService.GetOfflineReceiptAccessAsync). Accepting one is
    /// a payment like an online one: the Wait for Event step for the fee completes.
    /// </summary>
    public class BankReceiptDeskService : IBankReceiptDeskService
    {
        private readonly ApplicationDbContext _dbContext;
        private readonly IPaymentService _payments;
        private readonly IWorkflowQueryService _workflow;
        private readonly ILogger<BankReceiptDeskService> _logger;

        public BankReceiptDeskService(ApplicationDbContext dbContext, IPaymentService payments, IWorkflowQueryService workflow, ILogger<BankReceiptDeskService> logger)
        {
            _dbContext = dbContext;
            _payments = payments;
            _workflow = workflow;
            _logger = logger;
        }

        public async Task<IReadOnlyList<BankReceiptDeskItemDto>> ListAsync(string userId, CancellationToken cancellationToken = default)
        {
            var items = new List<BankReceiptDeskItemDto>();
            if (string.IsNullOrEmpty(userId))
                return items;

            foreach (var receipt in await _payments.GetAwaitingVerificationAsync(cancellationToken: cancellationToken))
            {
                var access = await _workflow.GetOfflineReceiptAccessAsync(receipt.SubjectId, receipt.Purpose, userId, cancellationToken);
                if (access.Mode == OfflineReceiptAccessModes.None)
                    continue;

                items.Add(new BankReceiptDeskItemDto
                {
                    TransactionId = receipt.Id,
                    SubjectId = receipt.SubjectId,
                    SubjectNumber = receipt.SubjectNumber,
                    ServiceCode = receipt.ServiceCode,
                    Purpose = receipt.Purpose,
                    PayerName = receipt.PayerName,
                    Amount = receipt.Amount,
                    ChallanNumber = receipt.ChallanNumber,
                    ReceiptNumber = receipt.BankReference,
                    PaidOn = receipt.OfflinePaidOn,
                    Bank = receipt.OfflineBank,
                    ReceiptPath = receipt.ReceiptPath,
                    ReceiptName = receipt.ReceiptName,
                    UploadedOn = receipt.CreatedOn,
                    DaysWaiting = Math.Max(0, (int)(DateTime.UtcNow - receipt.CreatedOn).TotalDays),
                    Mode = access.Mode,
                    StepName = access.StepName
                });
            }

            // The form each application was filled in, for the link to it
            var ids = items.Select(i => i.SubjectId).Distinct().ToList();
            if (ids.Count > 0)
            {
                var forms = await _dbContext.utblFormBuilderFormSubmissions.AsNoTracking()
                    .Where(s => ids.Contains(s.ApplicationId))
                    .Select(s => new { s.ApplicationId, s.FormDefinitionId })
                    .ToListAsync(cancellationToken);
                var byApplication = forms.GroupBy(f => f.ApplicationId).ToDictionary(g => g.Key, g => g.First().FormDefinitionId);
                foreach (var item in items)
                    item.FormDefinitionId = byApplication.GetValueOrDefault(item.SubjectId);
            }
            return items;
        }

        public async Task<Result> VerifyAsync(Guid transactionId, bool approve, string? remarks, string userId, CancellationToken cancellationToken = default)
        {
            var receipt = await _payments.GetTransactionAsync(transactionId, userId, isAdmin: true, cancellationToken);
            if (!receipt.Success || receipt.Data == null)
                return Result.Fail(receipt.Message ?? "The bank receipt was not found.");
            if (receipt.Data is not { IsOffline: true, Status: PayStatus.AwaitingVerification })
                return Result.Fail("This bank receipt has already been verified.");

            // Only where the workflow lets this officer verify it: a Wait for Event step's receipt verifier, or the officer
            // of a step that verifies offline payments (the application then stays at that step for its buttons)
            var access = await _workflow.GetOfflineReceiptAccessAsync(receipt.Data.SubjectId, receipt.Data.Purpose, userId, cancellationToken);
            if (access.Mode == OfflineReceiptAccessModes.None)
                return Result.Fail("You cannot verify this bank receipt.");

            var result = await _payments.VerifyOfflineAsync(new VerifyOfflinePaymentRequest
            {
                TransactionId = transactionId,
                Approve = approve,
                Remarks = remarks,
                NotifyPayer = true
            }, userId, cancellationToken);
            if (!result.Success)
                return Result.Fail(result.Message ?? "The bank receipt could not be verified.");

            _logger.LogInformation("Bank receipt {Receipt} of {Subject} {Outcome} at the desk by {User}",
                receipt.Data.BankReference, receipt.Data.SubjectNumber ?? receipt.Data.SubjectId, approve ? "accepted" : "returned", userId);
            if (access.Mode == OfflineReceiptAccessModes.Step)
                return Result.Succeed(approve
                    ? $"The bank receipt is accepted: the fee is paid. Take the action of '{access.StepName}' to move the application on."
                    : "The bank receipt is rejected: the applicant is told why. Return the application to the applicant to upload a valid one.");
            return Result.Succeed(approve
                ? "The bank receipt is accepted: the fee is paid."
                : "The bank receipt is returned: the applicant is told why and uploads a valid one.");
        }
    }
}
