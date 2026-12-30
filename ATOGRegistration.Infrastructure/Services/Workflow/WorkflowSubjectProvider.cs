using Microsoft.EntityFrameworkCore;
using ATOGRegistration.Domain.Enums;
using ATOGRegistration.Infrastructure.Data;
using ATOGRegistration.Workflow.Interfaces.Adapters;
using ATOGRegistration.Workflow.Models.Dtos.Adapters;
using ATOGRegistration.Workflow.Models.Enums;
using System.Data.Common;

namespace ATOGRegistration.Infrastructure.Services.Workflow
{
    /// <summary>Connects the workflow engine to SDMIS form-builder applications.</summary>
    public class WorkflowSubjectProvider : IWorkflowSubjectProvider
    {
        private readonly ApplicationDbContext _dbContext;

        public WorkflowSubjectProvider(ApplicationDbContext dbContext)
        {
            _dbContext = dbContext;
        }

        public async Task<WorkflowSubject?> GetSubjectAsync(string subjectId, CancellationToken cancellationToken = default)
        {
            var application = await _dbContext.utblFormBuilderApplications
                .AsNoTracking()
                .Where(a => a.Id == subjectId)
                .Select(a => new { a.Id, a.ApplicationNumber, a.CreatedById, a.DistrictID, a.BlockID, a.GPUID, a.ApplicationType, a.IsConverted, a.Status })
                .FirstOrDefaultAsync(cancellationToken);

            if (application == null)
                return null;

            var subject = new WorkflowSubject
            {
                SubjectId = application.Id,
                SubjectNumber = application.ApplicationNumber,
                ApplicantUserId = application.CreatedById,
                // SDMIS applications are entered by officials on behalf of beneficiaries
                ApplicantType = WfApplicantType.Official,
                DistrictID = application.DistrictID,
                BlockID = application.BlockID,
                GPUID = application.GPUID,
                // For action conditions, e.g. "Convert Form B to Form A" only when subject.formName = "Form B"
                Properties =
                {
                    ["formName"] = application.ApplicationType,
                    ["isConverted"] = application.IsConverted ? "true" : "false",
                    ["status"] = application.Status.ToString()
                }
            };

            subject.DataJson = await _dbContext.utblFormBuilderFormSubmissions
                .AsNoTracking()
                .Where(s => s.ApplicationId == subjectId)
                .OrderByDescending(s => s.LastModifiedOn ?? s.SubmittedOn)
                .Select(s => s.DataJson)
                .FirstOrDefaultAsync(cancellationToken);

            return subject;
        }

        public async Task OnStatusChangedAsync(WorkflowStatusChange change, DbTransaction? transaction, CancellationToken cancellationToken = default)
        {
            var status = MapStatus(change.Status);

            if (transaction == null)
            {
                await UpdateStatusAsync(_dbContext, change, status, cancellationToken);
                return;
            }

            // Write through the engine's connection/transaction so both commit or roll back together
            var options = new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseSqlServer(transaction.Connection!)
                .Options;

            await using var transactionalContext = new ApplicationDbContext(options);
            await transactionalContext.Database.UseTransactionAsync(transaction, cancellationToken);
            await UpdateStatusAsync(transactionalContext, change, status, cancellationToken);
        }

        public Task SetEditableFieldsAsync(string subjectId, IReadOnlyList<string> fieldNames, CancellationToken cancellationToken = default)
        {
            // Field-level correction is enforced by the engine's returned-fields list on the applicant task;
            // the SDMIS edit screen reads it in Phase 3. Nothing to persist on the application itself.
            return Task.CompletedTask;
        }

        private static Task<int> UpdateStatusAsync(ApplicationDbContext dbContext, WorkflowStatusChange change, ApplicationStatus status, CancellationToken cancellationToken)
        {
            // SDMIS-specific action: "Convert Form B to Form A" approves and flags the application as converted
            var isConvert = change.ActionKey == WorkflowSeed.ConvertActionKey;

            // Migration only re-states the status; keep who last worked on the application and when
            if (change.IsMigration)
            {
                return dbContext.utblFormBuilderApplications
                    .Where(a => a.Id == change.SubjectId)
                    .ExecuteUpdateAsync(setters => setters
                        .SetProperty(a => a.Status, status)
                        .SetProperty(a => a.StatusDetailID, change.StatusId), cancellationToken);
            }

            return dbContext.utblFormBuilderApplications
                .Where(a => a.Id == change.SubjectId)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(a => a.Status, status)
                    // The workflow status shown (utblWfStatuses: custom from the step/action, or built-in)
                    .SetProperty(a => a.StatusDetailID, change.StatusId)
                    .SetProperty(a => a.IsConverted, a => isConvert || a.IsConverted)
                    // System-triggered changes have no actor; keep the previous modifier (FK to AspNetUsers)
                    .SetProperty(a => a.LastModifiedById, a => change.ActorId ?? a.LastModifiedById)
                    .SetProperty(a => a.LastModifiedOn, DateTime.UtcNow),
                    cancellationToken);
        }

        /// <summary>The built-in SDMIS status a workflow status is shown as (status master category).</summary>
        internal static ApplicationStatus MapStatus(WfStatus status) => status switch
        {
            WfStatus.Submitted or WfStatus.UnderReview or WfStatus.InProgress => ApplicationStatus.Submitted,
            // On hold, and an applicant step of the process, are with the applicant for changes, like a return (they can edit)
            WfStatus.ReturnedToApplicant or WfStatus.OnHold or WfStatus.PendingWithApplicant => ApplicationStatus.Returned,
            WfStatus.Approved
                or WfStatus.ApprovedPaymentPending
                or WfStatus.PaymentCompleted
                or WfStatus.GenerationPending
                or WfStatus.Completed => ApplicationStatus.Approved,
            WfStatus.Rejected => ApplicationStatus.Rejected,
            WfStatus.Withdrawn or WfStatus.Cancelled => ApplicationStatus.Withdrawn,
            _ => throw new ArgumentOutOfRangeException(nameof(status), status, "Unmapped workflow status")
        };
    }
}
