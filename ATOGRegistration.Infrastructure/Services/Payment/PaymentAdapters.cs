using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ATOGRegistration.Application.DTOs;
using ATOGRegistration.Application.Interfaces;
using ATOGRegistration.Infrastructure.Data;
using ATOGRegistration.Infrastructure.Services.Licensing;
using ATOGRegistration.Licensing.Interfaces;
using ATOGRegistration.Licensing.Models.Dtos;
using ATOGRegistration.Payment.Interfaces.Adapters;
using ATOGRegistration.Payment.Models.Dtos;
using ATOGRegistration.Payment.Services;
using ATOGRegistration.Workflow.Interfaces;
using ATOGRegistration.Workflow.Models.Dtos;
using ATOGRegistration.Workflow.Models.Dtos.Runtime;
using ATOGRegistration.Workflow.Models.Enums;

namespace ATOGRegistration.Infrastructure.Services.Payment
{
    /// <summary>
    /// Connects the payment module to the host's applications. Payments do not depend on the workflow: any page may offer one. The
    /// service (merchant account and fee) is the one the page names, otherwise the application's workflow service or
    /// its form's service. Records that are not applications can be paid for when the page names the service.
    /// </summary>
    public class ApplicationPaymentSubjectProvider : IPaymentSubjectProvider
    {
        private readonly ApplicationDbContext _dbContext;
        private readonly IWorkflowQueryService _workflow;
        private readonly IWorkflowServiceCatalog _services;
        private readonly ILicensingService _licensing;
        private readonly ILogger<ApplicationPaymentSubjectProvider> _logger;
        private readonly UserProfiles _profiles;

        public ApplicationPaymentSubjectProvider(ApplicationDbContext dbContext, IWorkflowQueryService workflow, IWorkflowServiceCatalog services,
            ILicensingService licensing, ILogger<ApplicationPaymentSubjectProvider> logger, UserProfiles profiles)
        {
            _profiles = profiles;
            _dbContext = dbContext;
            _workflow = workflow;
            _services = services;
            _licensing = licensing;
            _logger = logger;
        }

        public async Task<PaymentSubject?> GetSubjectAsync(string subjectId, string? serviceCode, CancellationToken cancellationToken = default)
        {
            var application = await _dbContext.utblFormBuilderApplications
                .AsNoTracking()
                .Where(a => a.Id == subjectId)
                .Select(a => new { a.Id, a.ApplicationNumber, a.ApplicationType, a.DistrictID })
                .FirstOrDefaultAsync(cancellationToken);
            if (application == null)
                return serviceCode == null ? null : new PaymentSubject { SubjectId = subjectId, ServiceCode = serviceCode };

            var submission = await _dbContext.utblFormBuilderFormSubmissions
                .AsNoTracking()
                .Where(s => s.ApplicationId == subjectId)
                .OrderByDescending(s => s.LastModifiedOn ?? s.SubmittedOn)
                .Select(s => new { s.FormDefinitionId, s.DataJson })
                .FirstOrDefaultAsync(cancellationToken);

            // The page's service; otherwise the workflow the application runs on, or its form's service
            string? serviceName = null;
            var instance = await _workflow.GetInstanceBySubjectAsync(subjectId, cancellationToken);
            if (serviceCode == null)
            {
                if (instance.Success)
                {
                    serviceCode = instance.Data!.ServiceCode;
                    serviceName = instance.Data.ServiceName;
                }
                else if (await _services.FindForFormAsync(submission?.FormDefinitionId, cancellationToken) is { } service)
                {
                    serviceCode = service.Code;
                    serviceName = service.Name;
                }
            }
            if (serviceCode == null)
                return null;

            var subject = new PaymentSubject
            {
                SubjectId = application.Id,
                SubjectNumber = application.ApplicationNumber,
                ServiceCode = serviceCode,
                DistrictID = application.DistrictID,
                DataJson = submission?.DataJson,
                Title = string.IsNullOrWhiteSpace(application.ApplicationType) ? serviceName
                    : serviceName == null ? application.ApplicationType
                    : $"{serviceName} - {application.ApplicationType}",
                // Where the workflow is now: picks the fee stage when the paying page names none
                OpenStageKeys = instance.Success
                    ? instance.Data!.OpenTasks.Select(t => t.NodeId).Append(instance.Data.CurrentNodeId)
                        .Where(n => !string.IsNullOrEmpty(n)).Distinct().ToList()
                    : new List<string>()
            };
            await AddRenewalAsync(subject, cancellationToken);
            await AddReportsAsync(subject, cancellationToken);
            return subject;
        }

        /// <summary>
        /// The report forms officers saved for the application (inspection report, a fee form…): each form's latest
        /// save, for fee lines that read one. Saved again at a later step (e.g. the BO revises it), the newest counts.
        /// </summary>
        private async Task AddReportsAsync(PaymentSubject subject, CancellationToken cancellationToken)
        {
            try
            {
                foreach (var entry in (await _workflow.GetTimelineAsync(subject.SubjectId, cancellationToken))
                    .Where(e => e.StageForm != null && !string.IsNullOrEmpty(e.StageForm.FormId))
                    .OrderBy(e => e.PerformedOn).ThenBy(e => e.Id))
                    subject.Reports[entry.StageForm!.FormId] = entry.StageForm.DataJson;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // Lines on a report form then say it is not filled in yet
                _logger.LogError(ex, "Report forms of {SubjectId} could not be read for its fee", subject.SubjectId);
            }
        }

        /// <summary>
        /// A renewal application is charged its licence's fee lines (renewal-only ones instead of new-only ones, set on
        /// the Licences page), with the renewal values (renewal.daysLate, …) for late fines. Days late are the ones the
        /// form was saved with (frozen once submitted), otherwise today's.
        /// </summary>
        private async Task AddRenewalAsync(PaymentSubject subject, CancellationToken cancellationToken)
        {
            try
            {
                var licence = await _licensing.GetRenewedByAsync(subject.SubjectId, cancellationToken)
                    ?? await ContinuedAsync(subject, cancellationToken);
                if (licence == null)
                    return;

                var settings = await _licensing.GetSettingsAsync(licence.ServiceCode, cancellationToken);
                var saved = FeeValues.FromJson(subject.DataJson) is Dictionary<string, object?> data && data.TryGetValue(RenewalFormKeys.DaysLate, out var value)
                    ? FeeValues.Number(value)
                    : null;
                var daysLate = saved != null ? (int)saved.Value : licence.Renewal.DaysLate;

                subject.IsRenewal = true;
                subject.FeeServiceCode = licence.ServiceCode;
                subject.Variables[RenewalFeeVariables.Name] = RenewalFeeVariables.Build(daysLate,
                    RenewalFeeVariables.GraceDaysOf(licence.ValidTo, licence.Renewal.GraceEndsOn, settings?.GraceDays ?? 0), licence.ValidTo, licence.LicenceNumber);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // Licensing unavailable: charged as a new application
                _logger.LogError(ex, "Renewal details of {SubjectId} could not be read for its fee", subject.SubjectId);
            }
        }

        /// <summary>
        /// An application continuing a licence of the records by the earlier number it entered (stamped
        /// earlierLicenceFound / renewalLicenceNumber by the renewal form data): charged as its renewal.
        /// </summary>
        private async Task<LicenceDto?> ContinuedAsync(PaymentSubject subject, CancellationToken cancellationToken)
        {
            if (FeeValues.FromJson(subject.DataJson) is not Dictionary<string, object?> data
                || !FeeValues.Truthy(data.GetValueOrDefault(RenewalFormKeys.EarlierLicenceFound))
                || FeeValues.Text(data.GetValueOrDefault(RenewalFormKeys.LicenceNumber)) is not { Length: > 0 } number)
                return null;
            return await _licensing.FindEarlierAsync(subject.ServiceCode, number, cancellationToken);
        }

        public async Task<PaymentPayer?> GetPayerAsync(string userId, CancellationToken cancellationToken = default)
        {
            // Sikkim GO's profile: the signed-in payer's claims, else the synced directory
            var user = await _profiles.GetAsync(userId, cancellationToken);

            return user == null ? null : new PaymentPayer
            {
                UserId = user.UserId,
                Name = string.IsNullOrWhiteSpace(user.Name) ? "Applicant" : user.Name,
                Email = user.Email,
                Phone = user.Phone
            };
        }

        /// <summary>
        /// Anyone allowed to pay (Applications.Write) may pay a set-up fee once per purpose; the workflow is not asked.
        /// When the workflow waits for the purpose, the payment moves it on; otherwise it is remembered for later.
        /// </summary>
        public Task<string?> CheckCanPayAsync(string subjectId, string purpose, string userId, CancellationToken cancellationToken = default) =>
            Task.FromResult<string?>(null);
    }

    /// <summary>A successful payment moves the workflow on: the Wait for Event step for the purpose completes.</summary>
    public class PaymentWorkflowHandler : IPaymentSucceededHandler
    {
        private readonly IWorkflowEngine _engine;
        private readonly ILogger<PaymentWorkflowHandler> _logger;

        public PaymentWorkflowHandler(IWorkflowEngine engine, ILogger<PaymentWorkflowHandler> logger)
        {
            _engine = engine;
            _logger = logger;
        }

        public async Task OnPaymentSucceededAsync(PaymentSucceeded payment, CancellationToken cancellationToken = default)
        {
            var result = await _engine.SignalEventAsync(new EventSignalRequest
            {
                SubjectId = payment.SubjectId,
                EventKey = payment.Purpose,
                Reference = payment.IsOffline ? payment.BankReference ?? payment.OrderId : payment.GatewayPaymentId ?? payment.OrderId,
                Remarks = payment.IsOffline
                    ? $"Paid ₹{payment.Amount:0.00} at the bank (receipt {payment.BankReference}); the receipt was accepted."
                    : $"Paid ₹{payment.Amount:0.00} online ({payment.Gateway}, order {payment.OrderId})."
            }, new WorkflowActor { UserId = payment.PayerUserId, DisplayName = payment.IsOffline ? "Offline payment" : "Online payment" }, cancellationToken);

            if (result.Success)
                return;

            // No workflow running (paid from a page before submission, or not workflow-managed): nothing to move now;
            // the bridge replays successful payments when the workflow starts
            if (result.ErrorCode is WorkflowErrorCode.NotFound or WorkflowErrorCode.Validation)
            {
                _logger.LogInformation("Payment {OrderId} for {SubjectId}: no workflow to update ({Message})", payment.OrderId, payment.SubjectId, result.Message);
                return;
            }

            throw new InvalidOperationException(result.Message ?? "The workflow could not record the payment.");
        }
    }

    /// <summary>
    /// A fee stage that submits once paid ("Pay &amp; submit"): the applicant's saved details are submitted now, as if
    /// they had pressed Submit. Skipped when the application has moved on (already submitted, another stage).
    /// Runs after <see cref="PaymentWorkflowHandler"/>; a failure is retried and shown under Admin → Payments.
    /// </summary>
    public class PaymentAutoSubmitHandler : IPaymentSucceededHandler
    {
        // Resolved when needed: the submission service depends on the payment service, which calls this handler
        private readonly IServiceProvider _services;
        private readonly ILogger<PaymentAutoSubmitHandler> _logger;

        public PaymentAutoSubmitHandler(IServiceProvider services, ILogger<PaymentAutoSubmitHandler> logger)
        {
            _services = services;
            _logger = logger;
        }

        public async Task OnPaymentSucceededAsync(PaymentSucceeded payment, CancellationToken cancellationToken = default)
        {
            if (!payment.AutoSubmit || string.IsNullOrEmpty(payment.StageKey))
                return;

            var gate = await _services.GetRequiredService<IPaymentGateService>().GetGateAsync(null, payment.SubjectId, null, payment.PayerUserId);
            if (gate.Data is not { Active: true, Paid: true } stage
                || !string.Equals(stage.StageKey, payment.StageKey, StringComparison.OrdinalIgnoreCase)
                || stage.Purpose != payment.Purpose)
            {
                _logger.LogInformation("Payment {OrderId}: application {SubjectId} is no longer at stage {Stage}; not submitted again", payment.OrderId, payment.SubjectId, payment.StageKey);
                return;
            }

            var submitted = await _services.GetRequiredService<IFormSubmissionService>().SubmitSavedAsync(payment.SubjectId, payment.PayerUserId);
            if (!submitted.IsSuccess)
                throw new InvalidOperationException("The fee is paid but the application could not be submitted: " + submitted.Message);
        }
    }
}
