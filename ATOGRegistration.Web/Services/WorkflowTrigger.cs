using ATOGRegistration.Http.Abstractions;
using ATOGRegistration.Shared.Models;
using System.Net.Http.Json;
using System.Text.Json;

namespace ATOGRegistration.Web.Services
{
    /// <summary>
    /// For your own controllers and pages (a service's own payment page, an officer's custom screen, a background job):
    /// do your work as you do today, then tell the workflow and the payment module, so the application's stage, status,
    /// fees, receipts and lists stay right. See docs/custom_code.md.
    ///
    /// As the signed-in user: <see cref="TakeActionAsync"/>. Server to server, with the integration key
    /// (configuration "Integrations:Key", by environment variable Integrations__Key):
    /// <see cref="RecordPaymentAsync"/>, <see cref="AssessFeeAsync"/>, <see cref="SubmittedAsync"/>, <see cref="SignalAsync"/>,
    /// <see cref="ActForAsync"/>, <see cref="StatusAsync"/>. The answers are the API's { success, message, data }.
    /// </summary>
    public interface IWorkflowTrigger
    {
        /// <summary>Takes one of the signed-in user's buttons on the application (e.g. "approve", "resubmit"), with the usual checks.</summary>
        Task<ApiResponseDto<JsonElement>?> TakeActionAsync(string applicationId, string actionKey, string? remarks = null, string? nextOfficerId = null,
            string? stageFormData = null, CancellationToken cancellationToken = default);

        /// <summary>
        /// Records a payment your own code took (own gateway page or SDK, CSC wallet…) by your payment code; send it again
        /// as it changes (pending → success). A success settles the fee and moves the workflow (Wait for Event of the
        /// purpose, pay &amp; submit).
        /// </summary>
        Task<ApiResponseDto<JsonElement>?> RecordPaymentAsync(ExternalPayment payment, CancellationToken cancellationToken = default);

        /// <summary>
        /// Fixes an application's fee as your own code worked it out (your own fee rules, a fee page of your own…): the
        /// charges replace the fee until it is assessed again; <see cref="FeeAssessment.Recalculate"/> takes it back to
        /// the fee lines. Refused once the fee is paid or while a bank receipt for it awaits verification.
        /// </summary>
        Task<ApiResponseDto<JsonElement>?> AssessFeeAsync(FeeAssessment assessment, CancellationToken cancellationToken = default);

        /// <summary>Your code submitted (or resubmitted) the application: the workflow starts, or the correction goes back to the officer.</summary>
        Task<ApiResponseDto<JsonElement>?> SubmittedAsync(string applicationId, CancellationToken cancellationToken = default);

        /// <summary>Something happened outside the workflow (a report received, an NOC): a Wait for Event step waiting for it moves on. Not for fees.</summary>
        Task<ApiResponseDto<JsonElement>?> SignalAsync(string applicationId, string eventKey, string? reference = null, string? remarks = null,
            CancellationToken cancellationToken = default);

        /// <summary>Takes a button for an officer (or the applicant) your code acted for (e.g. in a background job); they must be allowed to take it now.</summary>
        Task<ApiResponseDto<JsonElement>?> ActForAsync(string applicationId, string actionKey, string actingUserId, string? remarks = null,
            CancellationToken cancellationToken = default);

        /// <summary>Where the application is (status, step, approval, open tasks).</summary>
        Task<ApiResponseDto<JsonElement>?> StatusAsync(string applicationId, CancellationToken cancellationToken = default);
    }

    /// <summary>A payment your own code took (see IWorkflowTrigger.RecordPaymentAsync).</summary>
    public class ExternalPayment
    {
        public string ApplicationId { get; set; } = string.Empty;

        /// <summary>The fee's purpose as the fee stages and the workflow name it (e.g. application-fee, csc-fee).</summary>
        public string Purpose { get; set; } = string.Empty;
        public decimal Amount { get; set; }

        /// <summary>Who took it, e.g. "BillDesk SDK", "CSC Wallet".</summary>
        public string Provider { get; set; } = string.Empty;

        /// <summary>Your payment code (unique), e.g. the BillDesk orderid you created.</summary>
        public string PaymentCode { get; set; } = string.Empty;

        /// <summary>The provider's transaction id and bank reference, when known.</summary>
        public string? TransactionId { get; set; }
        public string? BankReference { get; set; }
        public string? PaymentMode { get; set; }

        /// <summary>Pending, Success, Failed or Cancelled.</summary>
        public string Status { get; set; } = "Success";
        public DateTime? PaidOn { get; set; }
        public string? Message { get; set; }

        /// <summary>Optional: the payer (default the applicant), the fee stage it pays, and "pay &amp; submit".</summary>
        public string? PayerUserId { get; set; }
        public string? StageKey { get; set; }
        public bool SubmitOnSuccess { get; set; }
    }

    /// <summary>An application's fee as your own code works it out (see IWorkflowTrigger.AssessFeeAsync).</summary>
    public class FeeAssessment
    {
        public string ApplicationId { get; set; } = string.Empty;

        /// <summary>The fee's purpose (e.g. licence-fee), as its fee stage / Wait for Event step names it.</summary>
        public string Purpose { get; set; } = "payment";
        public List<FeeCharge> Charges { get; set; } = new();

        /// <summary>Instead of charges: the fee is worked out from its fee lines again.</summary>
        public bool Recalculate { get; set; }
        public string? Remarks { get; set; }

        /// <summary>Shown in the assessment history, e.g. "Assessment by the department's fee module".</summary>
        public string? StepName { get; set; }
    }

    public class FeeCharge
    {
        public string Label { get; set; } = string.Empty;
        public decimal Amount { get; set; }
        public bool Exempt { get; set; }
        public string? ExemptReason { get; set; }
        public string? Note { get; set; }

        /// <summary>Optional: your own id for the charge, kept across assessments (up to 50 characters).</summary>
        public string? Key { get; set; }
    }

    public class WorkflowTrigger : IWorkflowTrigger
    {
        public const string HttpClientName = "ATOGRegistration.Integration";

        private readonly IHttpService _http;
        private readonly IHttpClientFactory _clients;
        private readonly IConfiguration _configuration;
        private readonly ILogger<WorkflowTrigger> _logger;

        public WorkflowTrigger(IHttpService http, IHttpClientFactory clients, IConfiguration configuration, ILogger<WorkflowTrigger> logger)
        {
            _http = http;
            _clients = clients;
            _configuration = configuration;
            _logger = logger;
        }

        public Task<ApiResponseDto<JsonElement>?> TakeActionAsync(string applicationId, string actionKey, string? remarks = null, string? nextOfficerId = null,
            string? stageFormData = null, CancellationToken cancellationToken = default) =>
            _http.PostAsync<ApiResponseDto<JsonElement>>($"api/workflow/tasks/subject/{Uri.EscapeDataString(applicationId)}/action",
                new { actionKey, remarks, nextOfficerId, stageFormData, idempotencyKey = Guid.NewGuid().ToString("N") }, cancellationToken);

        public Task<ApiResponseDto<JsonElement>?> RecordPaymentAsync(ExternalPayment payment, CancellationToken cancellationToken = default) =>
            SendAsync(HttpMethod.Post, "api/integration/payments", new
            {
                subjectId = payment.ApplicationId,
                purpose = payment.Purpose,
                amount = payment.Amount,
                provider = payment.Provider,
                orderId = payment.PaymentCode,
                gatewayPaymentId = payment.TransactionId,
                bankReference = payment.BankReference,
                paymentMode = payment.PaymentMode,
                status = StatusCode(payment.Status),
                paidOn = payment.PaidOn,
                message = payment.Message,
                payerUserId = payment.PayerUserId,
                stageKey = payment.StageKey,
                autoSubmit = payment.SubmitOnSuccess
            }, cancellationToken);

        public Task<ApiResponseDto<JsonElement>?> AssessFeeAsync(FeeAssessment assessment, CancellationToken cancellationToken = default) =>
            SendAsync(HttpMethod.Post, "api/integration/payments/assessment", new
            {
                subjectId = assessment.ApplicationId,
                purpose = assessment.Purpose,
                recalculate = assessment.Recalculate,
                remarks = assessment.Remarks,
                stepName = assessment.StepName,
                items = assessment.Charges.Select(c => new { key = c.Key, label = c.Label, amount = c.Amount, exempt = c.Exempt, exemptReason = c.ExemptReason, note = c.Note })
            }, cancellationToken);

        public Task<ApiResponseDto<JsonElement>?> SubmittedAsync(string applicationId, CancellationToken cancellationToken = default) =>
            SendAsync(HttpMethod.Post, "api/integration/workflow/submitted", new { subjectId = applicationId }, cancellationToken);

        public Task<ApiResponseDto<JsonElement>?> SignalAsync(string applicationId, string eventKey, string? reference = null, string? remarks = null,
            CancellationToken cancellationToken = default) =>
            SendAsync(HttpMethod.Post, "api/integration/workflow/event", new { subjectId = applicationId, eventKey, reference, remarks }, cancellationToken);

        public Task<ApiResponseDto<JsonElement>?> ActForAsync(string applicationId, string actionKey, string actingUserId, string? remarks = null,
            CancellationToken cancellationToken = default) =>
            SendAsync(HttpMethod.Post, "api/integration/workflow/action",
                new { subjectId = applicationId, actionKey, actingUserId, remarks, idempotencyKey = Guid.NewGuid().ToString("N") }, cancellationToken);

        public Task<ApiResponseDto<JsonElement>?> StatusAsync(string applicationId, CancellationToken cancellationToken = default) =>
            SendAsync(HttpMethod.Get, $"api/integration/workflow/{Uri.EscapeDataString(applicationId)}", null, cancellationToken);

        /// <summary>The payment module's status numbers (Pending 1, Success 2, Failed 3, Cancelled 4).</summary>
        private static int StatusCode(string? status) => (status ?? string.Empty).Trim().ToLowerInvariant() switch
        {
            "pending" => 1,
            "success" or "paid" => 2,
            "failed" => 3,
            "cancelled" or "canceled" => 4,
            _ => throw new ArgumentException("The status is Pending, Success, Failed or Cancelled.", nameof(status))
        };

        /// <summary>A server-to-server call with the integration key (never sent to a browser).</summary>
        private async Task<ApiResponseDto<JsonElement>?> SendAsync(HttpMethod method, string url, object? body, CancellationToken cancellationToken)
        {
            var key = _configuration["Integrations:Key"];
            if (string.IsNullOrWhiteSpace(key))
                return ApiResponseDto<JsonElement>.Error("The integration key is not set (Integrations:Key, by environment variable Integrations__Key).");
            using var request = new HttpRequestMessage(method, url);
            request.Headers.Add("X-Integration-Key", key);
            if (body != null)
                request.Content = JsonContent.Create(body);
            try
            {
                using var response = await _clients.CreateClient(HttpClientName).SendAsync(request, cancellationToken);
                var text = await response.Content.ReadAsStringAsync(cancellationToken);
                try
                {
                    return JsonSerializer.Deserialize<ApiResponseDto<JsonElement>>(text, new JsonSerializerOptions(JsonSerializerDefaults.Web))
                        ?? ApiResponseDto<JsonElement>.Error($"No answer ({(int)response.StatusCode}).");
                }
                catch (JsonException)
                {
                    return ApiResponseDto<JsonElement>.Error($"The API answered {(int)response.StatusCode}.");
                }
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
            {
                _logger.LogError(ex, "Integration call {Url} failed", url);
                return ApiResponseDto<JsonElement>.Error("The API could not be reached.");
            }
        }
    }
}
