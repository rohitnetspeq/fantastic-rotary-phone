using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using ATOGRegistration.Payment.Models.Dtos;
using ATOGRegistration.Payment.Models.Entities;
using ATOGRegistration.Payment.Models.Enums;
using System.Text.Json;

namespace ATOGRegistration.Payment.Services
{
    /// <summary>
    /// Fee assessment: an officer (or a service's own code) fixes a record's fee as a list of charges, starting from the
    /// fee worked out from the fee lines, or from nothing when the service has none. Each assessment is kept; the newest
    /// counts until the fee is paid.
    /// </summary>
    public partial class PaymentService
    {
        private const int MaxAssessmentItems = 100;
        private const decimal MaxAssessedAmount = 10_000_000_000m;
        private const string RuleKeyPrefix = "rule:";

        private static readonly JsonSerializerOptions AssessmentJson = new(JsonSerializerDefaults.Web);

        public Task<PaymentResult<FeeAssessmentDto>> GetAssessmentAsync(string subjectId, string purpose, string userId, string? serviceCode = null, CancellationToken cancellationToken = default) =>
            RunAsync(async () =>
            {
                var (quote, _, _) = await QuoteAsync(subjectId, NormalizePurpose(purpose), userId, serviceCode, cancellationToken);
                return await AssessmentOfAsync(quote, cancellationToken);
            });

        public async Task<IReadOnlyList<string>> GetAssessedPurposesAsync(string subjectId, CancellationToken cancellationToken = default) =>
            await _db.utblPayFeeAssessments.AsNoTracking()
                .Where(a => a.SubjectId == subjectId)
                .Select(a => a.Purpose)
                .Distinct()
                .OrderBy(p => p)
                .ToListAsync(cancellationToken);

        public async Task<bool> IsAssessedAsync(string subjectId, string purpose, string? stepName = null, CancellationToken cancellationToken = default)
        {
            var key = NormalizePurpose(purpose);
            return await _db.utblPayFeeAssessments.AsNoTracking()
                .AnyAsync(a => a.SubjectId == subjectId && a.Purpose == key && (stepName == null || a.StepName == stepName), cancellationToken);
        }

        public Task<PaymentResult<FeeAssessmentDto>> SaveAssessmentAsync(SaveFeeAssessmentRequest request, string userId, CancellationToken cancellationToken = default) =>
            RunAsync(async () =>
            {
                var purpose = NormalizePurpose(request.Purpose);
                var (quote, subject, _) = await QuoteAsync(request.SubjectId, purpose, userId, request.ServiceCode, cancellationToken);
                var current = await AssessmentOfAsync(quote, cancellationToken);
                if (current.LockedReason != null)
                    throw new PaymentException(PaymentErrorCode.InvalidState, current.LockedReason);

                var allowed = request.Allowed;
                var remarks = Trim(request.Remarks?.Trim(), 1000);
                List<FeeAssessmentItemDto>? items = null;
                if (request.Recalculate)
                {
                    if (allowed is { CanRecalculate: false })
                        throw new PaymentException(PaymentErrorCode.Forbidden, "You may not take the fee back to its fee lines here.");
                    if (!current.IsAssessed)
                        throw new PaymentException(PaymentErrorCode.Validation, "The fee is already worked out from its fee lines.");
                }
                else
                {
                    items = CheckItems(request.Items, current.Items, allowed);
                }

                var row = new utblPayFeeAssessment
                {
                    ServiceCode = subject!.ServiceCode,
                    SubjectId = quote.SubjectId,
                    Purpose = purpose,
                    ItemsJson = items == null ? null : JsonSerializer.Serialize(items, AssessmentJson),
                    Total = items == null ? 0 : Math.Max(0, items.Where(i => !i.Exempt).Sum(i => i.Amount)),
                    Remarks = remarks,
                    StepName = Trim(request.StepName?.Trim(), 200),
                    Source = request.Source is "integration" or "admin" ? request.Source : "officer",
                    AssessedById = userId,
                    AssessedOn = DateTime.UtcNow
                };
                _db.utblPayFeeAssessments.Add(row);
                await _db.SaveChangesAsync(cancellationToken);

                var saved = await AssessmentOfAsync((await QuoteAsync(quote.SubjectId, purpose, userId, request.ServiceCode, cancellationToken)).Quote, cancellationToken);
                if (items == null)
                {
                    row.Total = saved.Total;
                    await _db.SaveChangesAsync(cancellationToken);
                    saved.History[0].Total = saved.Total;
                }

                // The amount changed: a challan for the old one is not to be paid
                if (saved.Total != current.Total)
                {
                    await CancelChallansAsync(quote.SubjectId, purpose, null, "The fee changed: it was assessed again", null, cancellationToken);
                    await _db.SaveChangesAsync(cancellationToken);
                }
                _logger.LogInformation("Fee {Purpose} of {Subject} {Outcome} by {User} ({Source}): ₹{Total}", purpose, quote.SubjectId,
                    items == null ? "taken back to its fee lines" : "assessed", userId, row.Source, saved.Total);
                return saved;
            });

        /// <summary>
        /// The items as saved: checked, trimmed, keyed, and allowed compared with the fee as it is now (an item kept keeps
        /// its fee line).
        /// </summary>
        private static List<FeeAssessmentItemDto> CheckItems(IReadOnlyList<FeeAssessmentItemDto>? requested, IReadOnlyList<FeeAssessmentItemDto> current, FeeAssessmentPermissions? allowed)
        {
            requested ??= Array.Empty<FeeAssessmentItemDto>();
            if (requested.Count > MaxAssessmentItems)
                throw new PaymentException(PaymentErrorCode.Validation, $"A fee has at most {MaxAssessmentItems} charges.");

            var before = current.Where(i => !string.IsNullOrEmpty(i.Key)).ToDictionary(i => i.Key!, StringComparer.Ordinal);
            var result = new List<FeeAssessmentItemDto>();
            var keys = new HashSet<string>(StringComparer.Ordinal);
            foreach (var item in requested)
            {
                var label = Trim(item.Label?.Trim(), 200) ?? throw new PaymentException(PaymentErrorCode.Validation, "Name every charge.");
                if (item.Amount < 0 || item.Amount > MaxAssessedAmount)
                    throw new PaymentException(PaymentErrorCode.Validation, $"'{label}': the amount must be between ₹0 and ₹{MaxAssessedAmount:N0}.");
                var amount = Math.Round(item.Amount, 2, MidpointRounding.AwayFromZero);
                var reason = item.Exempt ? Trim(item.ExemptReason?.Trim(), 500) ?? throw new PaymentException(PaymentErrorCode.Validation, $"'{label}': give the order reference or reason for the exemption.") : null;

                var key = Trim(item.Key?.Trim(), 50);
                before.TryGetValue(key ?? string.Empty, out var earlier);
                if (earlier == null)
                {
                    if (allowed is { CanAddItems: false })
                        throw new PaymentException(PaymentErrorCode.Forbidden, $"You may not add charges here ('{label}').");
                    if (item.Exempt && allowed is { CanExempt: false })
                        throw new PaymentException(PaymentErrorCode.Forbidden, $"You may not exempt charges here ('{label}').");
                    // A new item never claims a fee line's key
                    key = key == null || key.StartsWith(RuleKeyPrefix, StringComparison.Ordinal) ? "item:" + Guid.NewGuid().ToString("N")[..12] : key;
                }
                else if (allowed != null)
                {
                    if ((amount != earlier.Amount || label != earlier.Label) && !allowed.CanChangeAmounts)
                        throw new PaymentException(PaymentErrorCode.Forbidden, $"You may not change '{earlier.Label}' here.");
                    if ((item.Exempt != earlier.Exempt || (item.Exempt && reason != earlier.ExemptReason)) && !allowed.CanExempt)
                        throw new PaymentException(PaymentErrorCode.Forbidden, $"You may not exempt '{earlier.Label}' here, or take its exemption back.");
                }
                if (!keys.Add(key!))
                    throw new PaymentException(PaymentErrorCode.Validation, $"'{label}' is listed twice.");

                result.Add(new FeeAssessmentItemDto
                {
                    Key = key,
                    RuleId = earlier?.RuleId,
                    Label = label,
                    Amount = amount,
                    Exempt = item.Exempt,
                    ExemptReason = reason,
                    Note = Trim(item.Note?.Trim(), 200)
                });
            }

            var removed = before.Keys.FirstOrDefault(k => !keys.Contains(k));
            if (removed != null && allowed is { CanRemoveItems: false })
                throw new PaymentException(PaymentErrorCode.Forbidden, $"You may not remove charges here ('{before[removed].Label}'); exempt it or set it to ₹0 if allowed.");
            return result;
        }

        /// <summary>The fee of a quote as items, with its assessments and whether it can be assessed now.</summary>
        private async Task<FeeAssessmentDto> AssessmentOfAsync(FeeQuoteDto quote, CancellationToken cancellationToken)
        {
            var rows = await _db.utblPayFeeAssessments.AsNoTracking()
                .Where(a => a.SubjectId == quote.SubjectId && a.Purpose == quote.Purpose)
                .OrderByDescending(a => a.Id)
                .Take(50)
                .ToListAsync(cancellationToken);

            var names = new Dictionary<string, string?>(StringComparer.Ordinal);
            foreach (var id in rows.Where(r => r.Source != "integration").Select(r => r.AssessedById).Distinct())
                names[id] = (await _subjects.GetPayerAsync(id, cancellationToken))?.Name;

            return new FeeAssessmentDto
            {
                SubjectId = quote.SubjectId,
                Purpose = quote.Purpose,
                Items = quote.IsAssessed ? ReadAssessment(rows[0].ItemsJson)! : quote.Lines.Select(ToItem).ToList(),
                Total = quote.Total,
                IsAssessed = quote.IsAssessed,
                CalculationError = quote.IsAssessed ? null : quote.CalculationError,
                LockedReason = quote.Paid != null ? "The fee has already been paid; it cannot be assessed again."
                    : quote.AwaitingVerification != null ? "A bank receipt for this fee is awaiting verification: accept or return it first."
                    : null,
                History = rows.Select(r => new FeeAssessmentHistoryDto
                {
                    Id = r.Id, Total = r.Total, Recalculated = r.ItemsJson == null, ItemCount = ReadAssessment(r.ItemsJson)?.Count ?? 0,
                    Remarks = r.Remarks, StepName = r.StepName, Source = r.Source, AssessedById = r.AssessedById,
                    AssessedByName = names.GetValueOrDefault(r.AssessedById) ?? (r.Source == "integration" ? r.AssessedById : null), AssessedOn = r.AssessedOn
                }).ToList()
            };
        }

        /// <summary>The newest assessment's items, or null when the fee is worked out from its fee lines.</summary>
        private async Task<List<FeeAssessmentItemDto>?> AssessedItemsAsync(string subjectId, string purpose, CancellationToken cancellationToken)
        {
            var json = await _db.utblPayFeeAssessments.AsNoTracking()
                .Where(a => a.SubjectId == subjectId && a.Purpose == purpose)
                .OrderByDescending(a => a.Id)
                .Select(a => new { a.ItemsJson })
                .FirstOrDefaultAsync(cancellationToken);
            return ReadAssessment(json?.ItemsJson);
        }

        private static List<FeeAssessmentItemDto>? ReadAssessment(string? json) =>
            string.IsNullOrWhiteSpace(json) ? null : JsonSerializer.Deserialize<List<FeeAssessmentItemDto>>(json, AssessmentJson) ?? new List<FeeAssessmentItemDto>();

        /// <summary>A line worked out from the fee lines as an item (a waived line is an exempt item).</summary>
        private static FeeAssessmentItemDto ToItem(FeeLineDto line, int index) => new()
        {
            Key = line.RuleId != null ? RuleKeyPrefix + line.RuleId : "line:" + index,
            RuleId = line.RuleId,
            Label = line.Label,
            Amount = line.WaivedAmount ?? line.Amount,
            Exempt = line.WaivedAmount != null,
            ExemptReason = line.WaiverReason,
            Note = line.Detail
        };

        /// <summary>An assessed item as a line of the fee (an exempt one is shown with what it would have been).</summary>
        private static FeeLineDto ToLine(FeeAssessmentItemDto item) => new()
        {
            Label = item.Label,
            Amount = item.Exempt ? 0 : item.Amount,
            Detail = item.Note,
            RuleId = item.RuleId,
            WaivedAmount = item.Exempt ? item.Amount : null,
            WaiverReason = item.Exempt ? item.ExemptReason : null
        };
    }
}
