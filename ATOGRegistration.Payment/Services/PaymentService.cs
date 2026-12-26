using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ATOGRegistration.Payment.Data;
using ATOGRegistration.Payment.Interfaces;
using ATOGRegistration.Payment.Interfaces.Adapters;
using ATOGRegistration.Payment.Models.Dtos;
using ATOGRegistration.Payment.Models.Entities;
using ATOGRegistration.Payment.Models.Enums;
using ATOGRegistration.Payment.Services.Gateways;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace ATOGRegistration.Payment.Services
{
    public partial class PaymentService : IPaymentService
    {
        private static readonly Regex PurposePattern = new("^[a-z0-9_-]{1,50}$", RegexOptions.Compiled);
        private static readonly Regex StagePattern = new("^[A-Za-z0-9_.-]{1,100}$", RegexOptions.Compiled);
        private const int MaxLoggedPayload = 8000;

        private readonly PaymentDbContext _db;
        private readonly IPaymentSubjectProvider _subjects;
        private readonly IEnumerable<IPaymentSucceededHandler> _succeededHandlers;
        private readonly IEnumerable<IOfflineReceiptRejectedHandler> _rejectedHandlers;
        private readonly IReadOnlyDictionary<PayGateway, IPaymentGateway> _gateways;
        private readonly MerchantSecrets _secrets;
        private readonly PaymentOptions _options;
        private readonly ILogger<PaymentService> _logger;

        public PaymentService(
            PaymentDbContext db,
            IPaymentSubjectProvider subjects,
            IEnumerable<IPaymentSucceededHandler> succeededHandlers,
            IEnumerable<IOfflineReceiptRejectedHandler> rejectedHandlers,
            IEnumerable<IPaymentGateway> gateways,
            MerchantSecrets secrets,
            IOptions<PaymentOptions> options,
            ILogger<PaymentService> logger)
        {
            _db = db;
            _subjects = subjects;
            _succeededHandlers = succeededHandlers;
            _rejectedHandlers = rejectedHandlers;
            _gateways = gateways.ToDictionary(g => g.Gateway);
            _secrets = secrets;
            _options = options.Value;
            _logger = logger;
        }

        // ------------------------------------------------------------------ quote and start

        public Task<PaymentResult<FeeQuoteDto>> GetQuoteAsync(string subjectId, string purpose, string userId, string? serviceCode = null, string? stageKey = null, CancellationToken cancellationToken = default) =>
            RunAsync(async () =>
            {
                var (quote, subject, _) = await QuoteAsync(subjectId, NormalizePurpose(purpose), userId, serviceCode, cancellationToken, stageKey);
                var point = await StagePointAsync(quote.ServiceCode, stageKey, quote.Purpose, cancellationToken);
                quote.StageKey = point?.StageKey;
                quote.AutoSubmit = point?.Mode == PayCollectMode.AutoSubmit;
                await OfflineAsync(quote, await OfflinePointAsync(quote.ServiceCode, point, quote.Purpose, subject, cancellationToken), userId, cancellationToken);
                if (quote.OfflineAllowed && quote.Paid == null)
                    quote.Challan = await ReusableChallanAsync(quote.SubjectId, quote.Purpose, userId, quote.Total, cancellationToken) is { } challan ? ToDto(challan) : null;
                return quote;
            });

        public async Task<CollectPointDto?> GetCollectPointAsync(string serviceCode, string stageKey, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(serviceCode) || !IsStageKey(stageKey))
                return null;
            var point = await _db.utblPayCollectPoints.AsNoTracking()
                .FirstOrDefaultAsync(p => p.ServiceCode == serviceCode && p.StageKey == stageKey && p.IsActive, cancellationToken);
            if (point == null)
                return null;

            var dto = ToDto(point);
            dto.Online = point.AllowOnline
                && await _db.utblPayMerchants.AnyAsync(m => m.IsActive && m.Services.Any(s => s.ServiceCode == serviceCode), cancellationToken);
            // Renewal-only lines may sit with the licence's service (a renewal applied with its own form)
            dto.Payable = (dto.Online || point.AllowOffline)
                && await _db.utblPayFeeRules.AnyAsync(r => r.Purpose == point.Purpose && r.IsActive
                    && (r.ServiceCode == serviceCode || r.AppliesTo == FeeAppliesTo.RenewalOnly), cancellationToken);
            return dto;
        }

        /// <summary>The active stage <paramref name="stageKey"/> of the service, when it collects <paramref name="purpose"/>.</summary>
        private async Task<CollectPointDto?> StagePointAsync(string serviceCode, string? stageKey, string purpose, CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(stageKey))
                return null;
            var point = await GetCollectPointAsync(serviceCode, stageKey.Trim(), cancellationToken);
            return point != null && point.Purpose == purpose ? point : null;
        }

        /// <summary>
        /// The fee stage whose offline settings apply: the stage paid at; otherwise (a page that names no stage, e.g.
        /// a Wait for Event payment or a renewal fee) the stage at the step the record's workflow is at now, so the same
        /// fee may be collected at several steps with different settings; otherwise the service's only active stage
        /// collecting the purpose offline.
        /// </summary>
        private async Task<CollectPointDto?> OfflinePointAsync(string serviceCode, CollectPointDto? point, string purpose, PaymentSubject? subject, CancellationToken cancellationToken)
        {
            if (point != null)
                return point;
            if (await OpenStagePointAsync(serviceCode, purpose, subject, cancellationToken) is { } open)
                return open;
            var points = await _db.utblPayCollectPoints.AsNoTracking()
                .Where(p => p.ServiceCode == serviceCode && p.Purpose == purpose && p.IsActive && p.AllowOffline)
                .Take(2)
                .ToListAsync(cancellationToken);
            return points.Count == 1 ? ToDto(points[0]) : null;
        }

        /// <summary>The active stage collecting <paramref name="purpose"/> at a step the record's workflow is at now.</summary>
        private async Task<CollectPointDto?> OpenStagePointAsync(string serviceCode, string purpose, PaymentSubject? subject, CancellationToken cancellationToken)
        {
            foreach (var key in subject?.OpenStageKeys ?? new List<string>())
            {
                if (await StagePointAsync(serviceCode, key, purpose, cancellationToken) is { } point)
                    return point;
            }
            return null;
        }

        /// <summary>
        /// Whether the fee may be paid online: the stage paid at says so (when the page names none, the stage at the step
        /// the workflow is at); otherwise when no active stage collects the purpose, or one of them takes online payment.
        /// </summary>
        private async Task<bool> OnlineAllowedAsync(string serviceCode, string? stageKey, string purpose, IReadOnlyList<string>? openStageKeys, CancellationToken cancellationToken)
        {
            var points = await _db.utblPayCollectPoints.AsNoTracking()
                .Where(p => p.ServiceCode == serviceCode && p.Purpose == purpose && p.IsActive)
                .Select(p => new { p.StageKey, p.AllowOnline })
                .ToListAsync(cancellationToken);
            var stage = string.IsNullOrWhiteSpace(stageKey)
                ? points.FirstOrDefault(p => openStageKeys != null && openStageKeys.Contains(p.StageKey))
                : points.FirstOrDefault(p => p.StageKey == stageKey.Trim());
            return stage?.AllowOnline ?? (points.Count == 0 || points.Any(p => p.AllowOnline));
        }

        public Task<PaymentResult<CheckoutDto>> InitiateAsync(InitiatePaymentRequest request, string userId, CancellationToken cancellationToken = default) =>
            RunAsync(async () =>
            {
                var purpose = NormalizePurpose(request.Purpose);
                var returnUrl = CheckReturnUrl(request.ReturnUrl);

                // An earlier attempt may have been paid meanwhile (another tab, a late bank confirmation)
                await RefreshOpenAttemptsAsync(request.SubjectId, purpose, cancellationToken);

                var (quote, subject, merchant) = await QuoteAsync(request.SubjectId, purpose, userId, request.ServiceCode, cancellationToken, request.StageKey);
                if (!quote.CanPay)
                    throw new PaymentException(PaymentErrorCode.InvalidState, quote.Reason ?? "This fee cannot be paid now.");

                var payer = await PayerAsync(userId, subject!, merchant, cancellationToken);

                // Paid from a fee stage: the host may submit the saved details once it succeeds
                var stage = await StagePointAsync(subject!.ServiceCode, request.StageKey, purpose, cancellationToken);

                var transaction = new utblPayTransaction
                {
                    OrderId = NewOrderId(),
                    ServiceCode = subject!.ServiceCode,
                    SubjectId = subject.SubjectId,
                    SubjectNumber = subject.SubjectNumber,
                    Purpose = purpose,
                    PayerUserId = userId,
                    PayerName = string.IsNullOrWhiteSpace(payer.Name) ? "Applicant" : payer.Name.Trim(),
                    PayerEmail = payer.Email,
                    PayerPhone = payer.Phone,
                    Amount = quote.Total,
                    BreakdownJson = JsonSerializer.Serialize(quote.Lines, GatewayHelpers.Json),
                    ContinueUrl = string.IsNullOrWhiteSpace(request.ContinueUrl) || request.ContinueUrl.Length > 500 ? null : request.ContinueUrl,
                    StageKey = stage?.StageKey,
                    AutoSubmit = stage?.Mode == PayCollectMode.AutoSubmit,
                    MerchantId = merchant!.Id,
                    Gateway = merchant.Gateway,
                    Environment = merchant.Environment,
                    Status = PayStatus.Created,
                    CreatedOn = DateTime.UtcNow
                };
                _db.utblPayTransactions.Add(transaction);
                await _db.SaveChangesAsync(cancellationToken);

                GatewayCheckout checkout;
                try
                {
                    checkout = await Gateway(merchant.Gateway).CreateCheckoutAsync(_secrets.Open(merchant), transaction, new CheckoutContext
                    {
                        ReturnUrl = WithReturnBase(returnUrl, merchant.ReturnBaseUrl).Replace("{id}", transaction.Id.ToString(), StringComparison.OrdinalIgnoreCase),
                        Title = quote.Title,
                        ClientIp = request.ClientIp,
                        UserAgent = request.UserAgent
                    }, cancellationToken);
                }
                catch (PaymentException ex)
                {
                    transaction.Status = PayStatus.Failed;
                    transaction.StatusMessage = Trim(ex.Message, 500);
                    transaction.CompletedOn = DateTime.UtcNow;
                    await _db.SaveChangesAsync(CancellationToken.None);
                    throw;
                }

                transaction.GatewayOrderId = checkout.GatewayOrderId;
                transaction.Status = PayStatus.Pending;
                await _db.SaveChangesAsync(cancellationToken);

                return new CheckoutDto
                {
                    TransactionId = transaction.Id,
                    OrderId = transaction.OrderId,
                    Amount = transaction.Amount,
                    Mode = checkout.Mode,
                    Url = checkout.Url,
                    Fields = checkout.Fields,
                    Options = checkout.Options
                };
            });

        // ------------------------------------------------------------------ gateway messages

        public Task<PaymentResult<TransactionDto>> HandleReturnAsync(Guid transactionId, GatewayMessage message, CancellationToken cancellationToken = default) =>
            RunAsync(async () =>
            {
                var transaction = await LoadAsync(transactionId, cancellationToken);
                if (transaction.IsOffline || transaction.Merchant == null)
                    throw new PaymentException(PaymentErrorCode.InvalidState, "This payment was made offline; no gateway answer is expected.");
                var gateway = transaction.Gateway;

                var account = _secrets.Open(transaction.Merchant);
                var outcome = await Gateway(gateway).ReadReturnAsync(account, transaction, message, cancellationToken);
                Log(transaction.Id, gateway, PayCallbackSource.Return, outcome);

                // A verified message about this order is applied; anything else is checked with the gateway
                if (!outcome.Verified || outcome.Status == null || !SameOrder(transaction, outcome))
                {
                    if (outcome.Verified && !SameOrder(transaction, outcome))
                        _logger.LogWarning("Payment return for {OrderId} carried order {Other}", transaction.OrderId, outcome.OrderId);
                    outcome = await QueryAsync(account, transaction, cancellationToken);
                }

                await ApplyAsync(transaction, outcome, cancellationToken);
                return ToDto(transaction);
            });

        public async Task<PaymentResult> HandleWebhookAsync(PayGateway gateway, string serviceCode, GatewayMessage message, CancellationToken cancellationToken = default)
        {
            try
            {
                // The account's code in the URL (or, for older URLs, an application type it collects for)
                var merchant = await _db.utblPayMerchants.FirstOrDefaultAsync(m => m.ServiceCode == serviceCode && m.Gateway == gateway, cancellationToken)
                    ?? await _db.utblPayMerchants.FirstOrDefaultAsync(m => m.Gateway == gateway && m.Services.Any(s => s.ServiceCode == serviceCode), cancellationToken)
                    ?? throw new PaymentException(PaymentErrorCode.NotFound, "Unknown webhook.");

                var outcome = await Gateway(gateway).ReadWebhookAsync(_secrets.Open(merchant), message, cancellationToken);
                var transaction = await FindByOutcomeAsync(merchant.Id, outcome, cancellationToken);
                Log(transaction?.Id, gateway, PayCallbackSource.Webhook, outcome);

                if (!outcome.Verified)
                {
                    await _db.SaveChangesAsync(cancellationToken);
                    return PaymentResult.Fail(PaymentErrorCode.Forbidden, "The webhook signature is not valid.");
                }

                if (transaction != null && outcome.CheckStatusNow)
                {
                    // Only a nudge: the gateway's status API says what happened
                    await _db.SaveChangesAsync(cancellationToken);
                    if (transaction.Status is PayStatus.Created or PayStatus.Pending)
                        await RefreshAsync(transaction, cancellationToken);
                }
                else if (transaction != null && outcome.Status != null)
                    await ApplyAsync(transaction, outcome, cancellationToken);
                else
                    await _db.SaveChangesAsync(cancellationToken);
                return PaymentResult.Ok();
            }
            catch (PaymentException ex)
            {
                return PaymentResult.Fail(ex.Code, ex.Message);
            }
        }

        public Task<PaymentResult<TransactionDto>> RecordExternalAsync(RecordExternalPaymentRequest request, string actorId, CancellationToken cancellationToken = default) =>
            RunAsync(async () =>
            {
                var orderId = (request.OrderId ?? string.Empty).Trim();
                var provider = (request.Provider ?? string.Empty).Trim();
                var purpose = (request.Purpose ?? string.Empty).Trim();
                var problem = string.IsNullOrWhiteSpace(request.SubjectId) ? "Say which application the payment is for."
                    : orderId.Length is 0 or > 50 ? "Give the payment's own code (at most 50 characters)."
                    : provider.Length is 0 or > 100 ? "Name who took the payment (e.g. BillDesk SDK, CSC Wallet)."
                    : purpose.Length is 0 or > 50 ? "Give the fee's purpose (e.g. application-fee)."
                    : request.Amount <= 0 || request.Amount > 100_000_000 ? "Give the amount paid."
                    : request.Status is not (PayStatus.Pending or PayStatus.Success or PayStatus.Failed or PayStatus.Cancelled)
                        ? "The status is Pending, Success, Failed or Cancelled."
                    : null;
                if (problem != null)
                    throw new PaymentException(PaymentErrorCode.Validation, problem);

                var transaction = await _db.utblPayTransactions.FirstOrDefaultAsync(t => t.OrderId == orderId, cancellationToken);
                if (transaction != null && (transaction.Gateway != PayGateway.External || transaction.SubjectId != request.SubjectId.Trim()))
                    throw new PaymentException(PaymentErrorCode.Conflict, $"Payment code {orderId} is already used by another payment.");

                if (transaction == null)
                {
                    var subject = await _subjects.GetSubjectAsync(request.SubjectId.Trim(), Trim(request.ServiceCode, 50), cancellationToken)
                        ?? throw new PaymentException(PaymentErrorCode.NotFound, "The application was not found.");
                    var payerId = Trim(request.PayerUserId, 450) ?? actorId;
                    var payer = await _subjects.GetPayerAsync(payerId, cancellationToken);
                    transaction = new utblPayTransaction
                    {
                        OrderId = orderId,
                        ServiceCode = subject.ServiceCode,
                        SubjectId = subject.SubjectId,
                        SubjectNumber = subject.SubjectNumber,
                        Purpose = purpose,
                        PayerUserId = payerId,
                        PayerName = Trim(request.PayerName, 200) ?? payer?.Name ?? "Applicant",
                        PayerEmail = payer?.Email,
                        PayerPhone = payer?.Phone,
                        Amount = request.Amount,
                        BreakdownJson = JsonSerializer.Serialize(new[] { new FeeLineDto { Label = Trim(request.Description, 200) ?? purpose, Amount = request.Amount } }, GatewayHelpers.Json),
                        Gateway = PayGateway.External,
                        ExternalProvider = provider,
                        Status = PayStatus.Created,
                        StageKey = Trim(request.StageKey, 50),
                        AutoSubmit = request.AutoSubmit
                    };
                    _db.utblPayTransactions.Add(transaction);
                }
                else if (transaction.Status == PayStatus.Success)
                {
                    // A success is final; reported again (callback and pending job both), it changes nothing
                    await NotifyAsync(transaction, cancellationToken);
                    return ToDto(transaction);
                }
                else if (request.Amount != transaction.Amount)
                    throw new PaymentException(PaymentErrorCode.Validation, $"Payment {orderId} was recorded for ₹{transaction.Amount:0.00}, not ₹{request.Amount:0.00}.");

                transaction.Status = request.Status;
                transaction.GatewayPaymentId = Trim(request.GatewayPaymentId, 100) ?? transaction.GatewayPaymentId;
                transaction.BankReference = Trim(request.BankReference, 100) ?? transaction.BankReference;
                transaction.PaymentMode = Trim(request.PaymentMode, 50) ?? transaction.PaymentMode;
                transaction.StatusMessage = Trim(request.Message, 500);
                transaction.LastCheckedOn = DateTime.UtcNow;
                if (request.Status is PayStatus.Success or PayStatus.Failed or PayStatus.Cancelled)
                    transaction.CompletedOn = request.PaidOn?.ToUniversalTime() ?? DateTime.UtcNow;
                // Paid: a challan generated for the fee is not to be paid at the bank as well
                if (request.Status == PayStatus.Success)
                    await CancelChallansAsync(transaction.SubjectId, transaction.Purpose, null, $"The fee was paid ({provider})", null, cancellationToken);
                await _db.SaveChangesAsync(cancellationToken);
                _logger.LogInformation("External payment {OrderId} ({Provider}) of {Subject} recorded as {Status} by {Actor}",
                    orderId, provider, transaction.SubjectId, request.Status, actorId);

                if (transaction.Status == PayStatus.Success)
                    await NotifyAsync(transaction, cancellationToken);
                return ToDto(transaction);
            });

        public Task<PaymentResult<TransactionDto>> RefreshStatusAsync(Guid transactionId, CancellationToken cancellationToken = default) =>
            RunAsync(async () =>
            {
                var transaction = await LoadAsync(transactionId, cancellationToken);
                await RefreshAsync(transaction, cancellationToken);
                return ToDto(transaction);
            });

        public Task<PaymentResult<TransactionDto>> GetTransactionAsync(Guid transactionId, string userId, bool isAdmin, CancellationToken cancellationToken = default) =>
            RunAsync(async () =>
            {
                var transaction = await LoadAsync(transactionId, cancellationToken);
                if (!isAdmin && transaction.PayerUserId != userId)
                    throw new PaymentException(PaymentErrorCode.Forbidden, "This payment belongs to someone else.");
                return ToDto(transaction);
            });

        public async Task<IReadOnlyList<TransactionDto>> GetForSubjectAsync(string subjectId, CancellationToken cancellationToken = default)
        {
            var transactions = await _db.utblPayTransactions.AsNoTracking()
                .Where(t => t.SubjectId == subjectId)
                .OrderByDescending(t => t.CreatedOn)
                .ToListAsync(cancellationToken);
            return transactions.Select(ToDto).ToList();
        }

        public async Task<IReadOnlyDictionary<string, SubjectPaymentStateDto>> GetPaymentStatesAsync(IReadOnlyCollection<string> subjectIds, CancellationToken cancellationToken = default)
        {
            var ids = subjectIds.Where(id => !string.IsNullOrEmpty(id)).Distinct().ToList();
            if (ids.Count == 0)
                return new Dictionary<string, SubjectPaymentStateDto>();

            var rows = await _db.utblPayTransactions.AsNoTracking()
                .Where(t => ids.Contains(t.SubjectId) && t.Status != PayStatus.Created)
                .Select(t => new { t.SubjectId, t.Purpose, t.Status, t.CreatedOn, t.BankReference, t.StatusMessage, t.IsOffline })
                .ToListAsync(cancellationToken);

            var states = new Dictionary<string, SubjectPaymentStateDto>();
            foreach (var subject in rows.GroupBy(r => r.SubjectId))
            {
                // Per fee: nothing to say once it is paid; otherwise its latest attempt. The most pressing fee is shown.
                var open = subject.GroupBy(r => r.Purpose, StringComparer.OrdinalIgnoreCase)
                    .Where(fee => fee.All(r => r.Status != PayStatus.Success))
                    .Select(fee => fee.OrderByDescending(r => r.CreatedOn).First())
                    .Select(r => r.Status switch
                    {
                        PayStatus.Rejected => new SubjectPaymentStateDto { State = SubjectPaymentStates.ReceiptRejected, Purpose = r.Purpose, ReceiptNumber = r.BankReference, Remarks = r.StatusMessage, Text = "Bank receipt not accepted: upload a valid receipt" },
                        PayStatus.AwaitingVerification => new SubjectPaymentStateDto { State = SubjectPaymentStates.AwaitingVerification, Purpose = r.Purpose, ReceiptNumber = r.BankReference, Text = "Bank receipt awaiting verification" },
                        PayStatus.Pending => new SubjectPaymentStateDto { State = SubjectPaymentStates.AwaitingConfirmation, Purpose = r.Purpose, Text = "Payment awaiting confirmation from the bank" },
                        PayStatus.Failed => new SubjectPaymentStateDto { State = SubjectPaymentStates.Failed, Purpose = r.Purpose, Remarks = r.StatusMessage, Text = "Payment failed: retry" },
                        _ => new SubjectPaymentStateDto { State = SubjectPaymentStates.Cancelled, Purpose = r.Purpose, Text = "Payment not completed: retry" }
                    })
                    .OrderBy(s => SubjectPaymentStates.Rank(s.State))
                    .FirstOrDefault();
                if (open != null)
                    states[subject.Key] = open;
            }
            return states;
        }

        // ------------------------------------------------------------------ waivers

        public Task<PaymentResult<FeeQuoteDto>> WaiveAsync(WaiveFeeRequest request, string userId, CancellationToken cancellationToken = default) =>
            RunAsync(async () =>
            {
                var purpose = NormalizePurpose(request.Purpose);
                var (quote, subject, _) = await QuoteAsync(request.SubjectId, purpose, userId, request.ServiceCode, cancellationToken);
                var reason = Trim(request.Reason?.Trim(), 500);
                var ids = request.RuleIds.Distinct().ToList();

                if (quote.Paid != null)
                    throw new PaymentException(PaymentErrorCode.InvalidState, "The fee has already been paid; nothing can be waived.");
                if (quote.IsAssessed)
                    throw new PaymentException(PaymentErrorCode.InvalidState, "The fee was assessed: exempt charges in its fee assessment.");
                if (quote.AwaitingVerification != null)
                    throw new PaymentException(PaymentErrorCode.InvalidState, "A bank receipt for this fee is awaiting verification: accept or return it first.");
                if (ids.Count == 0)
                    throw new PaymentException(PaymentErrorCode.Validation, request.Revoke ? "Choose the waivers to take back." : "Choose the charges to waive.");
                if (!request.Revoke && reason == null)
                    throw new PaymentException(PaymentErrorCode.Validation, "Give the order reference or reason for the waiver.");

                foreach (var id in ids)
                {
                    var line = quote.Lines.FirstOrDefault(l => l.RuleId == id);
                    if (line == null || !line.CanBeWaived)
                        throw new PaymentException(PaymentErrorCode.Validation, "Only charges of this fee that can be waived can be chosen.");
                    if (request.Revoke ? line.WaivedAmount == null : line.WaivedAmount != null)
                        throw new PaymentException(PaymentErrorCode.Validation, request.Revoke ? $"'{line.Label}' is not waived." : $"'{line.Label}' is already waived.");
                }
                if (request.ValidateOnly)
                    return quote;

                if (request.Revoke)
                {
                    var current = await _db.utblPayFeeWaivers
                        .Where(w => w.SubjectId == quote.SubjectId && w.Purpose == purpose && w.RevokedOn == null && ids.Contains(w.FeeRuleId))
                        .ToListAsync(cancellationToken);
                    foreach (var waiver in current)
                    {
                        waiver.RevokedOn = DateTime.UtcNow;
                        waiver.RevokedById = userId;
                    }
                }
                else
                {
                    foreach (var id in ids)
                        _db.utblPayFeeWaivers.Add(new utblPayFeeWaiver
                        {
                            SubjectId = quote.SubjectId,
                            Purpose = purpose,
                            FeeRuleId = id,
                            Label = Trim(quote.Lines.First(l => l.RuleId == id).Label, 200)!,
                            Reason = reason!,
                            WaivedById = userId,
                            WaivedOn = DateTime.UtcNow
                        });
                }

                // The amount changed: a challan for the old one is not to be paid
                await CancelChallansAsync(quote.SubjectId, purpose, null, request.Revoke ? "The fee changed: a waiver was taken back" : "The fee changed: charges were waived", null, cancellationToken);
                await _db.SaveChangesAsync(cancellationToken);
                _logger.LogInformation("Fee {Purpose} of {Subject}: lines {Lines} {Outcome} by {User}", purpose, quote.SubjectId, string.Join(",", ids), request.Revoke ? "waiver taken back" : "waived", userId);

                return (await QuoteAsync(quote.SubjectId, purpose, userId, request.ServiceCode, cancellationToken)).Quote;
            });

        public async Task<IReadOnlyList<FeeWaiverDto>> GetWaiversAsync(string subjectId, CancellationToken cancellationToken = default) =>
            await _db.utblPayFeeWaivers.AsNoTracking()
                .Where(w => w.SubjectId == subjectId)
                .OrderByDescending(w => w.WaivedOn)
                .Select(w => new FeeWaiverDto
                {
                    Id = w.Id, SubjectId = w.SubjectId, Purpose = w.Purpose, FeeRuleId = w.FeeRuleId, Label = w.Label, Reason = w.Reason,
                    WaivedById = w.WaivedById, WaivedOn = w.WaivedOn, RevokedOn = w.RevokedOn
                })
                .ToListAsync(cancellationToken);

        public async Task<PaymentProofDto?> FindProofAsync(string reference, CancellationToken cancellationToken = default)
        {
            var key = (reference ?? string.Empty).Trim();
            if (key.Length is 0 or > 100)
                return null;

            var challan = await _db.utblPayChallans.AsNoTracking().FirstOrDefaultAsync(c => c.ChallanNumber == key, cancellationToken);
            if (challan != null)
            {
                var paid = challan.TransactionId != null && await _db.utblPayTransactions.AnyAsync(t => t.Id == challan.TransactionId && t.Status == PayStatus.Success, cancellationToken);
                var state = paid ? "Paid"
                    : challan.CancelledOn != null ? "Cancelled: " + (challan.CancelReason ?? "replaced")
                    : challan.ValidUntil.Date < DateTime.Today ? "Expired on " + challan.ValidUntil.ToString("dd MMM yyyy")
                    : "Valid until " + challan.ValidUntil.ToString("dd MMM yyyy");
                return new PaymentProofDto
                {
                    Kind = "challan", Reference = challan.ChallanNumber, ServiceCode = challan.ServiceCode, SubjectNumber = challan.SubjectNumber,
                    PayerName = PayerDetails.Mask(challan.PayerName), Amount = challan.Amount, State = state,
                    IsValid = paid || (challan.CancelledOn == null && challan.ValidUntil.Date >= DateTime.Today), On = challan.CreatedOn
                };
            }

            var upper = key.ToUpperInvariant();
            var payment = await _db.utblPayTransactions.AsNoTracking()
                .Where(t => t.OrderId == key || t.GatewayPaymentId == key
                    || (t.IsOffline && t.BankReference != null && t.BankReference.ToUpper() == upper && (t.Status == PayStatus.Success || t.Status == PayStatus.AwaitingVerification)))
                .OrderByDescending(t => t.Status == PayStatus.Success).ThenByDescending(t => t.CreatedOn)
                .FirstOrDefaultAsync(cancellationToken);
            if (payment == null)
                return null;
            return new PaymentProofDto
            {
                Kind = "payment", Reference = key, ServiceCode = payment.ServiceCode, SubjectNumber = payment.SubjectNumber,
                PayerName = PayerDetails.Mask(payment.PayerName), Amount = payment.Amount,
                State = payment.Status switch
                {
                    PayStatus.Success => "Paid",
                    PayStatus.AwaitingVerification => "Bank receipt being verified",
                    PayStatus.Rejected => "Bank receipt not accepted",
                    PayStatus.Pending => "Awaiting the bank's confirmation",
                    _ => "Not paid"
                },
                IsValid = payment.Status == PayStatus.Success,
                On = payment.CompletedOn ?? payment.CreatedOn,
                Mode = payment.IsOffline ? "At the bank (challan)" : payment.PaymentMode ?? "Online"
            };
        }

        public async Task<IReadOnlyList<TransactionDto>> GetAwaitingVerificationAsync(int take = 500, CancellationToken cancellationToken = default)
        {
            var transactions = await _db.utblPayTransactions.AsNoTracking()
                .Where(t => t.IsOffline && t.Status == PayStatus.AwaitingVerification)
                .OrderBy(t => t.CreatedOn)
                .Take(Math.Clamp(take, 1, 2000))
                .ToListAsync(cancellationToken);
            return transactions.Select(ToDto).ToList();
        }

        public async Task<IReadOnlySet<string>> GetPayablePurposesAsync(string serviceCode, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(serviceCode))
                return new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            // Online through the type's gateway account (unless every stage collecting it is offline only), or at the bank
            var online = await _db.utblPayMerchants.AnyAsync(m => m.IsActive && m.Services.Any(s => s.ServiceCode == serviceCode), cancellationToken);
            var points = _db.utblPayCollectPoints.Where(p => p.ServiceCode == serviceCode && p.IsActive);
            var purposes = await _db.utblPayFeeRules.AsNoTracking()
                .Where(r => r.IsActive && r.ServiceCode == serviceCode
                    && ((online && (!points.Any(p => p.Purpose == r.Purpose) || points.Any(p => p.Purpose == r.Purpose && p.AllowOnline)))
                        || points.Any(p => p.Purpose == r.Purpose && p.AllowOffline)))
                .Select(r => r.Purpose)
                .Distinct()
                .ToListAsync(cancellationToken);
            // A fee stage names a fee without fee lines: it is assessed per application (FeeAssessment)
            purposes.AddRange(await points.Where(p => (online && p.AllowOnline) || p.AllowOffline).Select(p => p.Purpose).Distinct().ToListAsync(cancellationToken));
            return new HashSet<string>(purposes, StringComparer.OrdinalIgnoreCase);
        }

        // ------------------------------------------------------------------ offline payment

        public Task<PaymentResult<TransactionDto>> SubmitOfflineAsync(SubmitOfflinePaymentRequest request, string userId, CancellationToken cancellationToken = default) =>
            RunAsync(async () =>
            {
                var purpose = NormalizePurpose(request.Purpose);
                var (quote, subject, _) = await QuoteAsync(request.SubjectId, purpose, userId, request.ServiceCode, cancellationToken);
                var point = await OfflinePointAsync(quote.ServiceCode, await StagePointAsync(quote.ServiceCode, request.StageKey, purpose, cancellationToken), purpose, subject, cancellationToken);
                await OfflineAsync(quote, point, userId, cancellationToken);
                if (!quote.OfflineAllowed)
                    throw new PaymentException(PaymentErrorCode.InvalidState, "This fee can only be paid online.");
                if (!quote.CanPayOffline)
                    throw new PaymentException(PaymentErrorCode.InvalidState, quote.OfflineReason ?? "A bank receipt cannot be uploaded for this fee now.");

                // The receipt pays a challan the payer generated for this fee
                var challan = request.ChallanId == null ? null
                    : await _db.utblPayChallans.FirstOrDefaultAsync(c => c.Id == request.ChallanId && c.PayerUserId == userId
                        && c.SubjectId == quote.SubjectId && c.Purpose == purpose, cancellationToken);
                if (challan == null)
                    throw new PaymentException(PaymentErrorCode.Validation, "Generate the challan, pay it at the bank, then upload the bank receipt.");
                if (challan.CancelledOn != null)
                    throw new PaymentException(PaymentErrorCode.Validation, $"Challan {challan.ChallanNumber} was cancelled ({challan.CancelReason ?? "replaced"}): generate a new challan.");
                if (challan.Amount != quote.Total)
                    throw new PaymentException(PaymentErrorCode.Validation, $"The fee is now ₹{quote.Total:N2}, not the ₹{challan.Amount:N2} of challan {challan.ChallanNumber}: generate a new challan.");
                if (request.PaidOn != null && (request.PaidOn.Value.Date < challan.CreatedOn.ToLocalTime().Date || request.PaidOn.Value.Date > challan.ValidUntil.Date))
                    throw new PaymentException(PaymentErrorCode.Validation, $"Challan {challan.ChallanNumber} could be paid from {challan.CreatedOn.ToLocalTime():dd MMM yyyy} to {challan.ValidUntil:dd MMM yyyy}; the receipt date is outside it.");

                var number = (request.ReceiptNumber ?? string.Empty).Trim();
                var path = (request.ReceiptPath ?? string.Empty).Trim();
                if (number.Length is 0 or > 100)
                    throw new PaymentException(PaymentErrorCode.Validation, "Enter the bank receipt (BR) number.");
                if (request.PaidOn == null || request.PaidOn.Value.Date > DateTime.Today.AddDays(1))
                    throw new PaymentException(PaymentErrorCode.Validation, "Enter the date on the bank receipt.");
                if (path.Length is 0 or > 500 || path.Contains("..", StringComparison.Ordinal))
                    throw new PaymentException(PaymentErrorCode.Validation, "Attach the bank receipt.");
                if (request.Amount != null && request.Amount.Value != quote.Total)
                    throw new PaymentException(PaymentErrorCode.Validation, $"One receipt must pay the full amount of ₹{quote.Total:N2}.");
                if (await DuplicateReceiptAsync(number, subject!.ServiceCode, null, cancellationToken) is { } used)
                    throw new PaymentException(PaymentErrorCode.Validation, $"Bank receipt {number} is already used ({used}). Upload the receipt you got for this challan.");

                var payer = await PayerAsync(userId, subject!, null, cancellationToken);

                var transaction = new utblPayTransaction
                {
                    OrderId = NewOrderId(),
                    ServiceCode = subject!.ServiceCode,
                    SubjectId = subject.SubjectId,
                    SubjectNumber = subject.SubjectNumber,
                    Purpose = purpose,
                    PayerUserId = userId,
                    PayerName = string.IsNullOrWhiteSpace(payer.Name) ? "Applicant" : payer.Name.Trim(),
                    PayerEmail = payer.Email,
                    PayerPhone = payer.Phone,
                    Amount = quote.Total,
                    BreakdownJson = JsonSerializer.Serialize(quote.Lines, GatewayHelpers.Json),
                    ContinueUrl = string.IsNullOrWhiteSpace(request.ContinueUrl) || request.ContinueUrl.Length > 500 ? null : request.ContinueUrl,
                    StageKey = point?.StageKey,
                    MerchantId = null,
                    Environment = PayEnvironment.Live,
                    Status = PayStatus.AwaitingVerification,
                    IsOffline = true,
                    ChallanId = challan.Id,
                    ChallanNumber = challan.ChallanNumber,
                    PaymentMode = "Offline",
                    BankReference = number,
                    OfflinePaidOn = request.PaidOn.Value.Date,
                    OfflineBank = Trim(request.Bank?.Trim(), 200),
                    ReceiptPath = path,
                    ReceiptName = Trim(request.ReceiptName?.Trim(), 255),
                    CreatedOn = DateTime.UtcNow
                };
                _db.utblPayTransactions.Add(transaction);
                challan.TransactionId = transaction.Id;
                await _db.SaveChangesAsync(cancellationToken);
                return ToDto(transaction);
            });

        public Task<PaymentResult<ChallanDto>> GenerateChallanAsync(GenerateChallanRequest request, string userId, CancellationToken cancellationToken = default) =>
            RunAsync(async () =>
            {
                var purpose = NormalizePurpose(request.Purpose);
                var (quote, subject, _) = await QuoteAsync(request.SubjectId, purpose, userId, request.ServiceCode, cancellationToken);
                var point = await OfflinePointAsync(quote.ServiceCode, await StagePointAsync(quote.ServiceCode, request.StageKey, purpose, cancellationToken), purpose, subject, cancellationToken);
                await OfflineAsync(quote, point, userId, cancellationToken);
                if (!quote.OfflineAllowed)
                    throw new PaymentException(PaymentErrorCode.InvalidState, "This fee can only be paid online.");
                if (!quote.CanPayOffline)
                    throw new PaymentException(PaymentErrorCode.InvalidState, quote.OfflineReason ?? "A challan cannot be generated for this fee now.");

                // The same challan while it can still be paid and the fee has not changed
                var existing = await ReusableChallanAsync(quote.SubjectId, purpose, userId, quote.Total, cancellationToken);
                if (existing != null && existing.ValidUntil.Date >= DateTime.Today)
                    return ToDto(existing);

                // The payer's older challans for this fee are not to be paid any more
                await CancelChallansAsync(quote.SubjectId, purpose, null, "Replaced by a newer challan", userId, cancellationToken);

                var payer = await PayerAsync(userId, subject!, null, cancellationToken);
                var challan = new utblPayChallan
                {
                    ServiceCode = subject!.ServiceCode,
                    SubjectId = subject.SubjectId,
                    SubjectNumber = subject.SubjectNumber,
                    Title = Trim(quote.Title, 300),
                    Purpose = purpose,
                    StageKey = point!.StageKey,
                    PayerUserId = userId,
                    PayerName = string.IsNullOrWhiteSpace(payer.Name) ? "Applicant" : Trim(payer.Name.Trim(), 150)!,
                    Amount = quote.Total,
                    BreakdownJson = JsonSerializer.Serialize(quote.Lines, GatewayHelpers.Json),
                    Details = point.ChallanDetails,
                    CreatedOn = DateTime.UtcNow,
                    ValidUntil = ChallanValidUntil(DateTime.Today, point.ChallanValidDays, point.ChallanEndsOn)
                };
                for (var attempt = 0; ; attempt++)
                {
                    challan.ChallanNumber = NewChallanNumber();
                    if (!await _db.utblPayChallans.AnyAsync(c => c.ChallanNumber == challan.ChallanNumber, cancellationToken))
                        break;
                    if (attempt == 4)
                        throw new PaymentException(PaymentErrorCode.Conflict, "No challan number could be given. Please try again.");
                }
                _db.utblPayChallans.Add(challan);
                await _db.SaveChangesAsync(cancellationToken);
                _logger.LogInformation("Challan {Number} for {Subject} ({Purpose}) ₹{Amount}", challan.ChallanNumber, challan.SubjectId, purpose, challan.Amount);
                return ToDto(challan);
            });

        public Task<PaymentResult<ChallanDto>> GetChallanAsync(Guid challanId, string userId, bool isAdmin, CancellationToken cancellationToken = default) =>
            RunAsync(async () =>
            {
                var challan = await _db.utblPayChallans.AsNoTracking().FirstOrDefaultAsync(c => c.Id == challanId, cancellationToken);
                if (challan == null || (!isAdmin && challan.PayerUserId != userId))
                    throw new PaymentException(PaymentErrorCode.NotFound, "The challan was not found.");
                return ToDto(challan);
            });

        /// <summary>
        /// The payer's latest challan for the fee that a receipt can be uploaded against: same amount, not paid by an
        /// accepted or pending receipt (a rejected one may be uploaded again), and still payable unless a receipt was
        /// already uploaded for it.
        /// </summary>
        private async Task<utblPayChallan?> ReusableChallanAsync(string subjectId, string purpose, string userId, decimal amount, CancellationToken cancellationToken)
        {
            var challan = await _db.utblPayChallans.AsNoTracking()
                .Where(c => c.SubjectId == subjectId && c.Purpose == purpose && c.PayerUserId == userId)
                .OrderByDescending(c => c.CreatedOn)
                .FirstOrDefaultAsync(cancellationToken);
            if (challan == null || challan.Amount != amount || challan.CancelledOn != null)
                return null;
            if (challan.TransactionId == null)
                return challan.ValidUntil.Date >= DateTime.Today ? challan : null;
            var status = await _db.utblPayTransactions.AsNoTracking()
                .Where(t => t.Id == challan.TransactionId).Select(t => (PayStatus?)t.Status).FirstOrDefaultAsync(cancellationToken);
            return status == PayStatus.Rejected ? challan : null;
        }

        /// <summary>
        /// Cancels the open challans of a fee (those not paid by a receipt awaiting verification or accepted), except
        /// <paramref name="exceptId"/>; only those of <paramref name="payerUserId"/> when given. Saved with the caller's changes.
        /// </summary>
        private async Task CancelChallansAsync(string subjectId, string purpose, Guid? exceptId, string reason, string? payerUserId, CancellationToken cancellationToken)
        {
            var open = await _db.utblPayChallans
                .Where(c => c.SubjectId == subjectId && c.Purpose == purpose && c.CancelledOn == null && c.Id != exceptId
                    && (payerUserId == null || c.PayerUserId == payerUserId))
                .ToListAsync(cancellationToken);
            foreach (var challan in open)
            {
                if (challan.TransactionId != null && await _db.utblPayTransactions.AnyAsync(t => t.Id == challan.TransactionId
                        && (t.Status == PayStatus.AwaitingVerification || t.Status == PayStatus.Success), cancellationToken))
                    continue;
                challan.CancelledOn = DateTime.UtcNow;
                challan.CancelReason = reason;
            }
        }

        /// <summary>
        /// The last day a challan generated on <paramref name="today"/> can be paid: <paramref name="days"/> on, but never
        /// past the yearly last day <paramref name="endsOn"/> (MM-dd) when one is set.
        /// </summary>
        internal static DateTime ChallanValidUntil(DateTime today, int days, string? endsOn)
        {
            var until = today.Date.AddDays(Math.Max(1, days));
            if (!TryYearlyDay(endsOn, out var month, out var day))
                return until;
            var last = YearlyDay(today.Year, month, day);
            if (last < today.Date)
                last = YearlyDay(today.Year + 1, month, day);
            return last < until ? last : until;
        }

        /// <summary>"MM-dd", e.g. "03-31"; 29 February counts as the last day of February.</summary>
        internal static bool TryYearlyDay(string? value, out int month, out int day)
        {
            month = day = 0;
            if (string.IsNullOrWhiteSpace(value))
                return false;
            var parts = value.Trim().Split('-');
            return parts.Length == 2 && int.TryParse(parts[0], out month) && int.TryParse(parts[1], out day)
                && month is >= 1 and <= 12 && day >= 1 && day <= DateTime.DaysInMonth(2024, month);
        }

        private static DateTime YearlyDay(int year, int month, int day) => new(year, month, Math.Min(day, DateTime.DaysInMonth(year, month)));

        internal static string NewChallanNumber()
        {
            const string digits = "0123456789";
            var random = RandomNumberGenerator.GetBytes(6);
            return "CH" + DateTime.Now.ToString("yyMMdd") + new string(random.Select(b => digits[b % digits.Length]).ToArray());
        }

        internal static ChallanDto ToDto(utblPayChallan c) => new()
        {
            Id = c.Id,
            ChallanNumber = c.ChallanNumber,
            ServiceCode = c.ServiceCode,
            SubjectId = c.SubjectId,
            SubjectNumber = c.SubjectNumber,
            Title = c.Title,
            Purpose = c.Purpose,
            StageKey = c.StageKey,
            PayerName = c.PayerName,
            Amount = c.Amount,
            Currency = c.Currency,
            Lines = JsonSerializer.Deserialize<List<FeeLineDto>>(c.BreakdownJson, GatewayHelpers.Json) ?? new(),
            Details = c.Details,
            CreatedOn = c.CreatedOn,
            ValidUntil = c.ValidUntil,
            IsExpired = c.ValidUntil.Date < DateTime.Today,
            TransactionId = c.TransactionId,
            IsCancelled = c.CancelledOn != null,
            CancelReason = c.CancelReason
        };

        public Task<PaymentResult<TransactionDto>> VerifyOfflineAsync(VerifyOfflinePaymentRequest request, string verifierId, CancellationToken cancellationToken = default) =>
            RunAsync(async () =>
            {
                var transaction = await LoadAsync(request.TransactionId, cancellationToken);
                if (!transaction.IsOffline)
                    throw new PaymentException(PaymentErrorCode.InvalidState, "Only offline payments are verified.");
                if (transaction.Status != PayStatus.AwaitingVerification)
                    throw new PaymentException(PaymentErrorCode.InvalidState, "This bank receipt has already been verified.");
                var remarks = Trim(request.Remarks?.Trim(), 500);
                if (!request.Approve && remarks == null)
                    throw new PaymentException(PaymentErrorCode.Validation, "Say why the bank receipt is not accepted.");

                // Another receipt for the same fee may have been accepted meanwhile
                if (request.Approve && await _db.utblPayTransactions.AnyAsync(t => t.SubjectId == transaction.SubjectId
                        && t.Purpose == transaction.Purpose && t.Status == PayStatus.Success && t.Id != transaction.Id, cancellationToken))
                    throw new PaymentException(PaymentErrorCode.InvalidState, "This fee has already been paid.");
                // The same receipt number accepted elsewhere meanwhile
                if (request.Approve && await DuplicateReceiptAsync(transaction.BankReference, transaction.ServiceCode, transaction.Id, cancellationToken) is { } used)
                    throw new PaymentException(PaymentErrorCode.InvalidState, $"Bank receipt {transaction.BankReference} is already used ({used}): return it with the reason.");

                transaction.Status = request.Approve ? PayStatus.Success : PayStatus.Rejected;
                transaction.StatusMessage = remarks;
                transaction.VerifiedById = verifierId;
                transaction.VerifiedOn = DateTime.UtcNow;
                transaction.CompletedOn = DateTime.UtcNow;
                if (request.Approve)
                    await CancelChallansAsync(transaction.SubjectId, transaction.Purpose, transaction.ChallanId, "The fee was paid with another receipt", null, cancellationToken);
                await SaveAsync(cancellationToken);

                // An accepted receipt is a payment like any other: the host is told (retried in the background if it fails)
                if (transaction.Status == PayStatus.Success)
                    await NotifyAsync(transaction, cancellationToken);
                else if (request.NotifyPayer)
                    await TellRejectedAsync(transaction, remarks!, cancellationToken);
                return ToDto(transaction);
            });

        /// <summary>
        /// Where a bank receipt number is already used (Payment:DuplicateReceipts): another payment awaiting verification
        /// or accepted with the same number, compared without spaces, '-', '/' and case. Null when it is free.
        /// </summary>
        private async Task<string?> DuplicateReceiptAsync(string? receiptNumber, string serviceCode, Guid? exceptId, CancellationToken cancellationToken)
        {
            if (string.Equals(_options.DuplicateReceipts, DuplicateReceiptScopes.Off, StringComparison.OrdinalIgnoreCase))
                return null;
            var key = ReceiptKey(receiptNumber);
            if (key.Length == 0)
                return null;
            var perService = string.Equals(_options.DuplicateReceipts, DuplicateReceiptScopes.Service, StringComparison.OrdinalIgnoreCase);
            var other = await _db.utblPayTransactions.AsNoTracking()
                .Where(t => t.IsOffline && t.Id != exceptId && t.BankReference != null
                    && (t.Status == PayStatus.AwaitingVerification || t.Status == PayStatus.Success)
                    && (!perService || t.ServiceCode == serviceCode)
                    && t.BankReference.ToUpper().Replace(" ", "").Replace("-", "").Replace("/", "") == key)
                .Select(t => new { t.SubjectNumber, t.SubjectId, t.Status })
                .FirstOrDefaultAsync(cancellationToken);
            return other == null ? null
                : $"on application {other.SubjectNumber ?? other.SubjectId}, {(other.Status == PayStatus.Success ? "accepted" : "awaiting verification")}";
        }

        internal static string ReceiptKey(string? receiptNumber) =>
            new string((receiptNumber ?? string.Empty).Where(c => !char.IsWhiteSpace(c) && c is not '-' and not '/').ToArray()).ToUpperInvariant();

        /// <summary>The payer is told why the receipt was not accepted; a failure does not undo the rejection.</summary>
        private async Task TellRejectedAsync(utblPayTransaction transaction, string remarks, CancellationToken cancellationToken)
        {
            var rejection = new OfflineReceiptRejected
            {
                TransactionId = transaction.Id,
                ServiceCode = transaction.ServiceCode,
                SubjectId = transaction.SubjectId,
                SubjectNumber = transaction.SubjectNumber,
                Purpose = transaction.Purpose,
                StageKey = transaction.StageKey,
                PayerUserId = transaction.PayerUserId,
                ReceiptNumber = transaction.BankReference,
                ChallanNumber = transaction.ChallanNumber,
                Amount = transaction.Amount,
                Remarks = remarks
            };
            foreach (var handler in _rejectedHandlers)
            {
                try
                {
                    await handler.OnReceiptRejectedAsync(rejection, cancellationToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    _logger.LogWarning(ex, "The payer of {OrderId} could not be told that the bank receipt was rejected", transaction.OrderId);
                }
            }
        }

        /// <summary>Whether the stage takes offline payment, and whether a receipt can be uploaded now.</summary>
        private async Task OfflineAsync(FeeQuoteDto quote, CollectPointDto? point, string userId, CancellationToken cancellationToken)
        {
            quote.OfflineAllowed = point?.AllowOffline == true;
            if (!quote.OfflineAllowed)
                return;

            quote.OfflineReason = quote.Paid != null ? "This fee has already been paid."
                : quote.AwaitingVerification != null ? "Your bank receipt is awaiting verification by an officer."
                : quote.Total < 1 ? "There is nothing to pay."
                : await _subjects.CheckCanPayAsync(quote.SubjectId, quote.Purpose, userId, cancellationToken);
            quote.CanPayOffline = quote.OfflineReason == null;
        }

        // ------------------------------------------------------------------ used by the background worker

        /// <summary>Asks the gateway about an unfinished transaction and applies the answer.</summary>
        internal async Task RefreshAsync(utblPayTransaction transaction, CancellationToken cancellationToken)
        {
            // Offline and external payments are not asked of a gateway: their owners report them
            if (transaction.Status is PayStatus.Success or PayStatus.Failed or PayStatus.Cancelled or PayStatus.Rejected || transaction.IsOffline
                || transaction.Gateway == PayGateway.External)
            {
                await NotifyAsync(transaction, cancellationToken);
                return;
            }

            transaction.LastCheckedOn = DateTime.UtcNow;
            transaction.CheckCount++;
            var outcome = await QueryAsync(_secrets.Open(transaction.Merchant!), transaction, cancellationToken);
            await ApplyAsync(transaction, outcome, cancellationToken);
        }

        /// <summary>Tells the host about a successful payment it has not accepted yet.</summary>
        internal async Task NotifyAsync(utblPayTransaction transaction, CancellationToken cancellationToken)
        {
            if (transaction.Status != PayStatus.Success || transaction.NotifiedOn != null)
                return;

            var payment = new PaymentSucceeded
            {
                TransactionId = transaction.Id,
                OrderId = transaction.OrderId,
                ServiceCode = transaction.ServiceCode,
                SubjectId = transaction.SubjectId,
                Purpose = transaction.Purpose,
                Amount = transaction.Amount,
                Gateway = transaction.Gateway,
                GatewayPaymentId = transaction.GatewayPaymentId,
                BankReference = transaction.BankReference,
                PayerUserId = transaction.PayerUserId,
                PaidOn = transaction.CompletedOn ?? DateTime.UtcNow,
                StageKey = transaction.StageKey,
                AutoSubmit = transaction.AutoSubmit,
                IsOffline = transaction.IsOffline
            };

            try
            {
                foreach (var handler in _succeededHandlers)
                    await handler.OnPaymentSucceededAsync(payment, cancellationToken);
                transaction.NotifiedOn = DateTime.UtcNow;
                transaction.NotifyError = null;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogError(ex, "Payment {OrderId} succeeded but the application could not be updated", transaction.OrderId);
                transaction.NotifyError = Trim(ex.Message, 1000);
            }

            await SaveAsync(cancellationToken);
        }

        // ------------------------------------------------------------------ helpers

        /// <summary>
        /// The payer's name, email and mobile: the form's answers to the questions set for the application type (Payment
        /// Settings → Fees → Payer details), else the payer's profile, else the gateway account's defaults.
        /// </summary>
        private async Task<PaymentPayer> PayerAsync(string userId, PaymentSubject subject, utblPayMerchant? merchant, CancellationToken cancellationToken)
        {
            var payer = await _subjects.GetPayerAsync(userId, cancellationToken)
                ?? throw new PaymentException(PaymentErrorCode.Forbidden, "Your account could not be found.");
            var settings = await _db.utblPayServiceSettings.AsNoTracking().FirstOrDefaultAsync(s => s.ServiceCode == subject.ServiceCode, cancellationToken);
            return PayerDetails.Resolve(payer, settings, subject.DataJson, merchant);
        }

        private async Task<(FeeQuoteDto Quote, PaymentSubject? Subject, utblPayMerchant? Merchant)> QuoteAsync(string subjectId, string purpose, string userId, string? serviceCode, CancellationToken cancellationToken, string? stageKey = null)
        {
            if (string.IsNullOrWhiteSpace(subjectId))
                throw new PaymentException(PaymentErrorCode.Validation, "Say what is being paid for.");
            serviceCode = string.IsNullOrWhiteSpace(serviceCode) ? null : serviceCode.Trim();

            var subject = await _subjects.GetSubjectAsync(subjectId, serviceCode, cancellationToken)
                ?? throw new PaymentException(PaymentErrorCode.NotFound, serviceCode == null
                    ? "The application was not found, or no payment is set up for it."
                    : "The record to pay for was not found.");

            var quote = new FeeQuoteDto
            {
                SubjectId = subject.SubjectId,
                SubjectNumber = subject.SubjectNumber,
                Title = subject.Title,
                ServiceCode = subject.ServiceCode,
                Purpose = purpose
            };

            var attempts = await _db.utblPayTransactions.AsNoTracking()
                .Where(t => t.SubjectId == subjectId && t.Purpose == purpose)
                .OrderByDescending(t => t.CreatedOn)
                .Take(20)
                .ToListAsync(cancellationToken);
            quote.Attempts = attempts.Select(ToDto).ToList();
            quote.Paid = quote.Attempts.FirstOrDefault(a => a.Status == PayStatus.Success);
            quote.AwaitingVerification = quote.Paid == null ? quote.Attempts.FirstOrDefault(a => a.Status == PayStatus.AwaitingVerification) : null;
            // The newest offline attempt was rejected: say why (attempts are newest first)
            var lastOffline = quote.Attempts.FirstOrDefault(a => a.IsOffline);
            quote.LastRejected = quote.Paid == null && lastOffline?.Status == PayStatus.Rejected ? lastOffline : null;

            var merchant = await _db.utblPayMerchants.AsNoTracking()
                .FirstOrDefaultAsync(m => m.IsActive && m.Services.Any(s => s.ServiceCode == subject.ServiceCode), cancellationToken);
            quote.MerchantName = merchant?.DisplayName;
            quote.Gateway = merchant?.Gateway;

            // A renewal applied with its own form is charged its licence's fee lines (FeeServiceCode)
            var feeService = string.IsNullOrWhiteSpace(subject.FeeServiceCode) ? subject.ServiceCode : subject.FeeServiceCode;
            var rules = (await _db.utblPayFeeRules.AsNoTracking()
                .Where(r => r.ServiceCode == feeService && r.Purpose == purpose && r.IsActive)
                .ToListAsync(cancellationToken))
                .Select(PaymentAdminService.ToDto)
                .ToList();
            // Lines an officer waived for this record
            var waived = await _db.utblPayFeeWaivers.AsNoTracking()
                .Where(w => w.SubjectId == subject.SubjectId && w.Purpose == purpose && w.RevokedOn == null)
                .Select(w => new { w.FeeRuleId, w.Reason })
                .ToListAsync(cancellationToken);
            var (lines, feeError) = FeeCalculator.Calculate(
                FeeCalculator.LinesFor(rules, purpose, subject.DistrictID, subject.IsRenewal),
                FeeContext.From(subject.DataJson, subject.Variables, subject.IsRenewal,
                    waived.GroupBy(w => w.FeeRuleId).ToDictionary(g => g.Key, g => g.First().Reason), subject.Reports));
            quote.CalculationError = feeError;

            // Assessed by an officer (or the service's own code): the assessment fixes the fee
            var assessed = await AssessedItemsAsync(subject.SubjectId, purpose, cancellationToken);
            if (assessed != null)
            {
                lines = assessed.Select(ToLine).Where(l => l.Amount != 0 || l.WaivedAmount != null).ToList();
                feeError = null;
                quote.IsAssessed = true;
            }
            quote.Lines = lines;
            quote.Total = Math.Max(0, lines.Sum(l => l.Amount));
            // Worked out, and no line applies or they come to nothing (e.g. a condition not met, rate × 0)
            quote.NothingDue = feeError == null && quote.Total < 1;

            quote.Reason = quote.Paid != null ? "This fee has already been paid."
                : quote.AwaitingVerification != null ? "Your bank receipt is awaiting verification by an officer."
                : !await OnlineAllowedAsync(subject.ServiceCode, stageKey, purpose, subject.OpenStageKeys, cancellationToken) ? "This fee is paid at the bank: generate the challan and upload the bank receipt."
                : merchant == null ? "Online payment is not set up for this application type yet."
                : feeError
                ?? (rules.Count == 0 && assessed == null ? "No fee is set up for this application type, or it has not been assessed yet." : null)
                ?? (quote.Total < 1 ? "There is nothing to pay." : null)
                ?? await _subjects.CheckCanPayAsync(subjectId, purpose, userId, cancellationToken);
            quote.CanPay = quote.Reason == null;

            return (quote, subject, merchant);
        }

        /// <summary>Re-checks this application's unfinished attempts with the gateway before a new one starts.</summary>
        private async Task RefreshOpenAttemptsAsync(string subjectId, string purpose, CancellationToken cancellationToken)
        {
            var open = await _db.utblPayTransactions
                .Include(t => t.Merchant)
                .Where(t => t.SubjectId == subjectId && t.Purpose == purpose && t.Status == PayStatus.Pending && t.GatewayOrderId != null)
                .OrderByDescending(t => t.CreatedOn)
                .Take(5)
                .ToListAsync(cancellationToken);

            foreach (var transaction in open)
            {
                try
                {
                    await RefreshAsync(transaction, cancellationToken);
                }
                catch (PaymentException ex)
                {
                    // The gateway may be down; a pending earlier attempt must not block paying again
                    _logger.LogWarning(ex, "Could not check earlier payment {OrderId}", transaction.OrderId);
                }
            }
        }

        private async Task<GatewayOutcome> QueryAsync(GatewayAccount account, utblPayTransaction transaction, CancellationToken cancellationToken)
        {
            var outcome = await Gateway(transaction.Gateway).QueryStatusAsync(account, transaction, cancellationToken);
            Log(transaction.Id, transaction.Gateway, PayCallbackSource.StatusCheck, outcome);

            // The gateway knows nothing about an old attempt: the payer gave up
            if (outcome.Status == null && transaction.CreatedOn < DateTime.UtcNow.AddMinutes(-_options.AbandonAfterMinutes))
                return new GatewayOutcome { Verified = true, Status = PayStatus.Cancelled, OrderId = transaction.OrderId, Message = "The payment was not completed." };
            return outcome;
        }

        /// <summary>
        /// Applies what the gateway said. A success is final (never downgraded) and is only accepted for the full
        /// amount; the host is told once, by whoever records the success.
        /// </summary>
        private async Task ApplyAsync(utblPayTransaction transaction, GatewayOutcome outcome, CancellationToken cancellationToken)
        {
            if (outcome.Status == null || transaction.Status == PayStatus.Success)
            {
                await SaveAsync(cancellationToken);
                await NotifyAsync(transaction, cancellationToken);
                return;
            }

            var status = outcome.Status.Value;
            if (status == PayStatus.Success && outcome.Amount != null && outcome.Amount.Value != transaction.Amount)
            {
                _logger.LogError("Payment {OrderId}: gateway amount {Paid} differs from {Due}", transaction.OrderId, outcome.Amount, transaction.Amount);
                transaction.Status = PayStatus.Pending;
                transaction.StatusMessage = $"Amount mismatch: the gateway reports ₹{outcome.Amount:0.00} for a fee of ₹{transaction.Amount:0.00}. Check with the gateway.";
                Copy(transaction, outcome);
                await SaveAsync(cancellationToken);
                return;
            }

            transaction.Status = status;
            transaction.StatusMessage = Trim(outcome.Message, 500) ?? (status == PayStatus.Success ? null : transaction.StatusMessage);
            Copy(transaction, outcome);
            if (status is PayStatus.Success or PayStatus.Failed or PayStatus.Cancelled)
                transaction.CompletedOn ??= DateTime.UtcNow;
            // Paid online: a challan generated for the fee is not to be paid at the bank as well
            if (status == PayStatus.Success)
                await CancelChallansAsync(transaction.SubjectId, transaction.Purpose, null, "The fee was paid online", null, cancellationToken);

            try
            {
                await _db.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateConcurrencyException)
            {
                // Another request (return, webhook, worker) recorded it first; take its result, keep the logs
                _db.Entry(transaction).State = EntityState.Detached;
                var current = await _db.utblPayTransactions.AsNoTracking().FirstAsync(t => t.Id == transaction.Id, cancellationToken);
                CopyState(current, transaction);
                await _db.SaveChangesAsync(cancellationToken);
                return;
            }

            if (transaction.Status == PayStatus.Success)
                await NotifyAsync(transaction, cancellationToken);
        }

        private static void Copy(utblPayTransaction transaction, GatewayOutcome outcome)
        {
            transaction.GatewayPaymentId = Trim(outcome.GatewayPaymentId, 100) ?? transaction.GatewayPaymentId;
            transaction.BankReference = Trim(outcome.BankReference, 100) ?? transaction.BankReference;
            transaction.PaymentMode = Trim(outcome.PaymentMode, 50) ?? transaction.PaymentMode;
        }

        private static void CopyState(utblPayTransaction from, utblPayTransaction to)
        {
            to.Status = from.Status;
            to.StatusMessage = from.StatusMessage;
            to.GatewayPaymentId = from.GatewayPaymentId;
            to.BankReference = from.BankReference;
            to.PaymentMode = from.PaymentMode;
            to.CompletedOn = from.CompletedOn;
            to.NotifiedOn = from.NotifiedOn;
            to.NotifyError = from.NotifyError;
        }

        private async Task SaveAsync(CancellationToken cancellationToken)
        {
            try
            {
                await _db.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateConcurrencyException ex)
            {
                // Only bookkeeping (checks, logs, notify markers) is lost; the next check repeats it
                _logger.LogInformation(ex, "Payment bookkeeping skipped: the transaction changed meanwhile");
            }
        }

        private static bool SameOrder(utblPayTransaction transaction, GatewayOutcome outcome) =>
            outcome.OrderId == null || string.Equals(outcome.OrderId, transaction.OrderId, StringComparison.Ordinal);

        private async Task<utblPayTransaction?> FindByOutcomeAsync(int merchantId, GatewayOutcome outcome, CancellationToken cancellationToken)
        {
            if (!string.IsNullOrEmpty(outcome.OrderId))
            {
                var byOrder = await _db.utblPayTransactions.Include(t => t.Merchant)
                    .FirstOrDefaultAsync(t => t.OrderId == outcome.OrderId && t.MerchantId == merchantId, cancellationToken);
                if (byOrder != null)
                    return byOrder;
            }
            return string.IsNullOrEmpty(outcome.GatewayOrderId)
                ? null
                : await _db.utblPayTransactions.Include(t => t.Merchant)
                    .FirstOrDefaultAsync(t => t.GatewayOrderId == outcome.GatewayOrderId && t.MerchantId == merchantId, cancellationToken);
        }

        private async Task<utblPayTransaction> LoadAsync(Guid id, CancellationToken cancellationToken) =>
            await _db.utblPayTransactions.Include(t => t.Merchant).FirstOrDefaultAsync(t => t.Id == id, cancellationToken)
            ?? throw new PaymentException(PaymentErrorCode.NotFound, "The payment was not found.");

        private void Log(Guid? transactionId, PayGateway gateway, PayCallbackSource source, GatewayOutcome outcome)
        {
            var payload = outcome.Payload == null ? "{}" : JsonSerializer.Serialize(outcome.Payload, GatewayHelpers.Json);
            _db.utblPayCallbackLogs.Add(new utblPayCallbackLog
            {
                TransactionId = transactionId,
                Gateway = gateway,
                Source = source,
                PayloadJson = payload.Length > MaxLoggedPayload ? payload[..MaxLoggedPayload] : payload,
                Verified = outcome.Verified,
                Note = Trim($"{outcome.Status?.ToString() ?? "no status"}{(outcome.Message == null ? string.Empty : ": " + outcome.Message)}", 500),
                ReceivedOn = DateTime.UtcNow
            });
        }

        private IPaymentGateway Gateway(PayGateway gateway) =>
            _gateways.TryGetValue(gateway, out var implementation)
                ? implementation
                : throw new PaymentException(PaymentErrorCode.InvalidState, $"The {gateway} gateway is not available.");

        private string CheckReturnUrl(string url)
        {
            if (!Uri.TryCreate(url.Replace("{id}", Guid.Empty.ToString(), StringComparison.OrdinalIgnoreCase), UriKind.Absolute, out var uri)
                || uri.Scheme is not ("https" or "http"))
                throw new PaymentException(PaymentErrorCode.Validation, "The return address must be an absolute http(s) URL.");

            var origin = uri.GetLeftPart(UriPartial.Authority);
            if (_options.AllowedReturnOrigins.Count > 0
                && !_options.AllowedReturnOrigins.Any(o => string.Equals(o.TrimEnd('/'), origin, StringComparison.OrdinalIgnoreCase)))
                throw new PaymentException(PaymentErrorCode.Validation, $"Returning to {origin} is not allowed (Payment:AllowedReturnOrigins).");
            return url;
        }

        /// <summary>
        /// The return URL on the account's own site address (its scheme, host and port; path and query kept), e.g. the
        /// public address when the site runs behind a proxy. Empty: the URL as the site built it.
        /// </summary>
        internal static string WithReturnBase(string url, string? returnBaseUrl)
        {
            if (string.IsNullOrWhiteSpace(returnBaseUrl))
                return url;
            var scheme = url.IndexOf("://", StringComparison.Ordinal);
            var path = scheme < 0 ? -1 : url.IndexOf('/', scheme + 3);
            return returnBaseUrl.Trim().TrimEnd('/') + (path < 0 ? "/" : url[path..]);
        }

        internal static string NormalizePurpose(string? purpose)
        {
            var value = string.IsNullOrWhiteSpace(purpose) ? "payment" : purpose.Trim().ToLowerInvariant();
            return PurposePattern.IsMatch(value) ? value : throw new PaymentException(PaymentErrorCode.Validation, "Unknown payment purpose.");
        }

        /// <summary>"P" + UTC yyMMddHHmmss + 7 random characters: unique, sortable, accepted by every gateway.</summary>
        internal static string NewOrderId()
        {
            const string alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
            var random = RandomNumberGenerator.GetBytes(7);
            return "P" + DateTime.UtcNow.ToString("yyMMddHHmmss") + new string(random.Select(b => alphabet[b % alphabet.Length]).ToArray());
        }

        internal static TransactionDto ToDto(utblPayTransaction t) => new()
        {
            Id = t.Id,
            OrderId = t.OrderId,
            ServiceCode = t.ServiceCode,
            SubjectId = t.SubjectId,
            SubjectNumber = t.SubjectNumber,
            Purpose = t.Purpose,
            PayerName = t.PayerName,
            Amount = t.Amount,
            Currency = t.Currency,
            Lines = JsonSerializer.Deserialize<List<FeeLineDto>>(t.BreakdownJson, GatewayHelpers.Json) ?? new(),
            Gateway = t.Gateway,
            ExternalProvider = t.ExternalProvider,
            Environment = t.Environment,
            Status = t.Status,
            GatewayPaymentId = t.GatewayPaymentId,
            BankReference = t.BankReference,
            PaymentMode = t.PaymentMode,
            StatusMessage = t.StatusMessage,
            CreatedOn = t.CreatedOn,
            CompletedOn = t.CompletedOn,
            NotifiedOn = t.NotifiedOn,
            NotifyError = t.NotifyError,
            ContinueUrl = t.ContinueUrl,
            StageKey = t.StageKey,
            AutoSubmit = t.AutoSubmit,
            IsOffline = t.IsOffline,
            ChallanId = t.ChallanId,
            ChallanNumber = t.ChallanNumber,
            OfflinePaidOn = t.OfflinePaidOn,
            OfflineBank = t.OfflineBank,
            ReceiptPath = t.ReceiptPath,
            ReceiptName = t.ReceiptName,
            VerifiedById = t.VerifiedById,
            VerifiedOn = t.VerifiedOn
        };

        internal static CollectPointDto ToDto(utblPayCollectPoint p) => new()
        {
            Id = p.Id,
            ServiceCode = p.ServiceCode,
            StageKey = p.StageKey,
            Purpose = p.Purpose,
            Mode = p.Mode,
            Label = p.Label,
            IsActive = p.IsActive,
            AllowOnline = p.AllowOnline,
            AllowOffline = p.AllowOffline,
            ChallanDetails = p.ChallanDetails,
            ChallanValidDays = p.ChallanValidDays,
            ChallanEndsOn = p.ChallanEndsOn
        };

        /// <summary>"submit", a workflow step id or a page's own key: letters, digits, '_', '-', '.'.</summary>
        internal static bool IsStageKey(string? stageKey) => stageKey != null && StagePattern.IsMatch(stageKey);

        private static string? Trim(string? value, int max) =>
            string.IsNullOrWhiteSpace(value) ? null : value.Length > max ? value[..max] : value;

        private async Task<PaymentResult<T>> RunAsync<T>(Func<Task<T>> action)
        {
            try
            {
                return PaymentResult<T>.Ok(await action());
            }
            catch (PaymentException ex)
            {
                return PaymentResult<T>.Fail(ex.Code, ex.Message);
            }
        }
    }
}
