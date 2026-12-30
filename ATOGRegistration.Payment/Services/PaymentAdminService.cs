using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ATOGRegistration.Payment.Data;
using ATOGRegistration.Payment.Interfaces;
using ATOGRegistration.Payment.Interfaces.Adapters;
using ATOGRegistration.Payment.Models.Dtos;
using ATOGRegistration.Payment.Models.Entities;
using ATOGRegistration.Payment.Models.Enums;
using ATOGRegistration.Payment.Services.Gateways;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace ATOGRegistration.Payment.Services
{
    public class PaymentAdminService : IPaymentAdminService
    {
        private static readonly Regex CodePattern = new("^[A-Za-z0-9_-]{2,50}$", RegexOptions.Compiled);

        private readonly PaymentDbContext _db;
        private readonly MerchantSecrets _secrets;
        private readonly PaymentService _payments;
        private readonly PaymentOptions _options;
        private readonly GatewayUrls _urls;

        public PaymentAdminService(PaymentDbContext db, MerchantSecrets secrets, PaymentService payments, IOptions<PaymentOptions> options, GatewayUrls urls)
        {
            _urls = urls;
            _db = db;
            _secrets = secrets;
            _payments = payments;
            _options = options.Value;
        }

        // ------------------------------------------------------------------ merchant accounts

        public async Task<IReadOnlyList<MerchantDto>> ListMerchantsAsync(CancellationToken cancellationToken = default)
        {
            var merchants = await _db.utblPayMerchants.AsNoTracking().Include(m => m.Services).OrderBy(m => m.ServiceCode).ToListAsync(cancellationToken);
            return merchants.Select(ToDto).ToList();
        }

        /// <summary>The standard URLs of every gateway and mode (used where an account leaves its own empty).</summary>
        public IReadOnlyList<GatewayUrlsDto> GatewayUrlDefaults() => _urls.AllStandard();

        public async Task<PaymentResult<MerchantDto>> SaveMerchantAsync(int? id, SaveMerchantRequest request, string userId, CancellationToken cancellationToken = default)
        {
            var merchant = id == null ? null : await _db.utblPayMerchants.Include(m => m.Services).FirstOrDefaultAsync(m => m.Id == id, cancellationToken);
            if (id != null && merchant == null)
                return PaymentResult<MerchantDto>.Fail(PaymentErrorCode.NotFound, "Merchant account not found.");

            // The account's code stays as saved (it is in the webhook URL registered with the gateway)
            if (merchant != null)
                request.ServiceCode = merchant.ServiceCode;
            var services = (request.ServiceCodes ?? new List<string> { request.ServiceCode ?? string.Empty })
                .Select(c => (c ?? string.Empty).Trim().ToUpperInvariant())
                .Where(c => c.Length > 0)
                .Distinct()
                .ToList();

            var error = await ValidateMerchantAsync(request, services, merchant, cancellationToken);
            if (error != null)
                return PaymentResult<MerchantDto>.Fail(PaymentErrorCode.Validation, error);

            if (merchant == null)
            {
                merchant = new utblPayMerchant { CreatedById = userId, CreatedOn = DateTime.UtcNow };
                _db.utblPayMerchants.Add(merchant);
            }
            else
            {
                merchant.LastModifiedById = userId;
                merchant.LastModifiedOn = DateTime.UtcNow;
            }

            merchant.ServiceCode = request.ServiceCode.Trim();
            merchant.DisplayName = request.DisplayName.Trim();
            merchant.Gateway = request.Gateway;
            merchant.Environment = request.Environment;
            merchant.MerchantKey = request.MerchantKey.Trim();
            merchant.ClientId = Blank(request.ClientId);
            merchant.SigningKeyId = Blank(request.SigningKeyId);
            merchant.EncryptionKeyId = Blank(request.EncryptionKeyId);
            merchant.ItemCode = Blank(request.ItemCode);
            merchant.DefaultEmail = Blank(request.DefaultEmail);
            merchant.DefaultPhone = Blank(request.DefaultPhone);
            merchant.ApiUrl = Url(request.ApiUrl);
            merchant.PaymentPageUrl = request.Gateway is PayGateway.BillDesk or PayGateway.Configured ? null : Url(request.PaymentPageUrl);
            merchant.StatusApiUrl = request.Gateway is PayGateway.Easebuzz or PayGateway.Sbs ? Url(request.StatusApiUrl) : null;
            if (request.Gateway == PayGateway.Sbs)
                merchant.ApiUrl = null; // only the payment page and the status API
            if (request.Gateway == PayGateway.Configured)
                merchant.ApiUrl = null; // its addresses are in its definition
            merchant.ReturnBaseUrl = Url(request.ReturnBaseUrl);
            merchant.WebhookBaseUrl = Url(request.WebhookBaseUrl);
            merchant.ApiConfigJson = request.Gateway == PayGateway.Configured ? request.ApiConfig!.Trim() : null;
            merchant.IsActive = request.IsActive;
            merchant.Services.RemoveAll(s => !services.Contains(s.ServiceCode));
            foreach (var code in services.Where(c => merchant.Services.All(s => s.ServiceCode != c)))
                merchant.Services.Add(new utblPayMerchantService { ServiceCode = code });

            if (!string.IsNullOrWhiteSpace(request.Secret))
                merchant.SecretProtected = _secrets.Protect(request.Secret.Trim());
            if (!string.IsNullOrWhiteSpace(request.WebhookSecret))
                merchant.WebhookSecretProtected = _secrets.Protect(request.WebhookSecret.Trim());
            if (request.ClearEncryptionKey)
                merchant.EncryptionKeyProtected = null;
            else if (!string.IsNullOrWhiteSpace(request.EncryptionKey))
                merchant.EncryptionKeyProtected = _secrets.Protect(request.EncryptionKey.Trim());

            await _db.SaveChangesAsync(cancellationToken);
            return PaymentResult<MerchantDto>.Ok(ToDto(merchant), "Merchant account saved.");
        }

        public async Task<PaymentResult> DeleteMerchantAsync(int id, CancellationToken cancellationToken = default)
        {
            var merchant = await _db.utblPayMerchants.FirstOrDefaultAsync(m => m.Id == id, cancellationToken);
            if (merchant == null)
                return PaymentResult.Fail(PaymentErrorCode.NotFound, "Merchant account not found.");
            if (await _db.utblPayTransactions.AnyAsync(t => t.MerchantId == id, cancellationToken))
                return PaymentResult.Fail(PaymentErrorCode.Conflict, "Payments were made to this account; deactivate it instead.");

            _db.utblPayMerchants.Remove(merchant);
            await _db.SaveChangesAsync(cancellationToken);
            return PaymentResult.Ok("Merchant account deleted.");
        }

        private async Task<string?> ValidateMerchantAsync(SaveMerchantRequest request, List<string> services, utblPayMerchant? existing, CancellationToken cancellationToken)
        {
            if (!Enum.IsDefined(request.Gateway) || request.Gateway == PayGateway.External)
                return "Choose the gateway of the account (payments taken by a service's own code need no account: they are recorded with api/integration/payments).";
            if (!CodePattern.IsMatch(request.ServiceCode ?? string.Empty))
                return "Enter the account code: 2-50 letters, digits, '_' or '-' (e.g. TOURISM_DEPT).";
            if (services.Count == 0)
                return "Choose the application types whose fees are paid into this account.";
            if (!string.IsNullOrWhiteSpace(request.DefaultEmail) && !PayerDetails.IsEmail(request.DefaultEmail))
                return "The default email is not an email address.";
            if (!string.IsNullOrWhiteSpace(request.DefaultPhone) && PayerDetails.Phone(request.DefaultPhone) == null)
                return "The default mobile number needs 10 digits.";
            if (services.FirstOrDefault(c => !CodePattern.IsMatch(c)) is { } badCode)
                return $"'{badCode}' is not a service code: 2-50 letters, digits, '_' or '-'.";
            if (string.IsNullOrWhiteSpace(request.DisplayName))
                return "Enter the name shown to payers.";
            var urlError = GatewayUrls.Check(request.ApiUrl, "API URL")
                ?? GatewayUrls.Check(request.PaymentPageUrl, "payment page URL")
                ?? GatewayUrls.Check(request.StatusApiUrl, "status URL")
                ?? GatewayUrls.Check(request.ReturnBaseUrl, "return address")
                ?? GatewayUrls.Check(request.WebhookBaseUrl, "webhook base address");
            if (urlError != null)
                return urlError;
            if (!string.IsNullOrWhiteSpace(request.ReturnBaseUrl) && Uri.TryCreate(request.ReturnBaseUrl.Trim(), UriKind.Absolute, out var returnBase)
                && returnBase.AbsolutePath.Trim('/').Length > 0)
                return "The return address is only the site's address (e.g. https://sdmis.sikkim.gov.in), without a path.";
            if (!Enum.IsDefined(request.Gateway))
                return "Choose the gateway.";
            if (string.IsNullOrWhiteSpace(request.MerchantKey))
                return request.Gateway switch
                {
                    PayGateway.Razorpay => "Enter the Razorpay key id.",
                    PayGateway.BillDesk => "Enter the BillDesk merchant id.",
                    PayGateway.Sbs => "Enter the merchant code State Bank of Sikkim gave you.",
                    PayGateway.Configured => "Enter the merchant id the bank gave you.",
                    _ => "Enter the Easebuzz merchant key."
                };
            if (request.Gateway == PayGateway.Configured)
            {
                // Its own definition; a secret only when the bank gave one (e.g. no salt at all)
                if (ApiGatewayDefinition.Check(request.ApiConfig) is { } problem)
                    return problem;
                if (request.ApiConfig!.Contains("{secret}", StringComparison.OrdinalIgnoreCase)
                    && string.IsNullOrWhiteSpace(request.Secret) && string.IsNullOrEmpty(existing?.SecretProtected))
                    return "The API configuration uses {secret}: enter the secret key the bank gave you.";
                if (request.ApiConfig.Contains("{secret2}", StringComparison.OrdinalIgnoreCase)
                    && string.IsNullOrWhiteSpace(request.EncryptionKey) && string.IsNullOrEmpty(existing?.EncryptionKeyProtected))
                    return "The API configuration uses {secret2}: enter the encryption key the bank gave you.";
            }
            else if (existing == null && string.IsNullOrWhiteSpace(request.Secret))
                return request.Gateway switch
                {
                    PayGateway.Razorpay => "Enter the Razorpay key secret.",
                    PayGateway.BillDesk => "Enter the BillDesk signing key.",
                    PayGateway.Sbs => "Enter the salt State Bank of Sikkim gave you.",
                    _ => "Enter the Easebuzz salt."
                };
            if (request.Gateway == PayGateway.BillDesk && string.IsNullOrWhiteSpace(request.ClientId))
                return "Enter the BillDesk client id.";
            if (request.Gateway == PayGateway.BillDesk && !string.IsNullOrWhiteSpace(request.EncryptionKey) && request.EncryptionKey.Trim().Length != 16)
                return "The BillDesk encryption key must be 16 characters.";
            if (request.Gateway == PayGateway.Sbs)
            {
                // Government accounting heads the payment is credited to
                if (!System.Text.RegularExpressions.Regex.IsMatch(request.ClientId?.Trim() ?? string.Empty, @"^\d{4}$"))
                    return "Enter the 4-digit major head code (e.g. 0030).";
                if (!System.Text.RegularExpressions.Regex.IsMatch(request.ItemCode?.Trim() ?? string.Empty, @"^[0-9.]{1,13}$"))
                    return "Enter the sub major head (sub major head, minor head and sub-head, e.g. 800.01).";
                var standard = _urls.Standard(PayGateway.Sbs, request.Environment);
                if ((string.IsNullOrWhiteSpace(request.PaymentPageUrl) && standard.PaymentPageUrl == null)
                    || (string.IsNullOrWhiteSpace(request.StatusApiUrl) && standard.StatusApiUrl == null))
                    return "Enter the live payment page URL and status URL State Bank of Sikkim gave you (Gateway URLs).";
            }
            var id = existing?.Id ?? 0;
            if (await _db.utblPayMerchants.AnyAsync(m => m.ServiceCode == request.ServiceCode && m.Id != id, cancellationToken))
                return "Another account already has this account code.";
            var taken = await _db.utblPayMerchantServices.AsNoTracking()
                .Where(s => services.Contains(s.ServiceCode) && s.MerchantId != id)
                .Select(s => new { s.ServiceCode, s.Merchant.DisplayName })
                .FirstOrDefaultAsync(cancellationToken);
            if (taken != null)
                return $"{taken.ServiceCode} already pays into the account \"{taken.DisplayName}\": take it off that account first.";
            return null;
        }

        /// <summary>A URL as stored: trimmed, without a trailing '/'; null when empty.</summary>
        private static string? Url(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim().TrimEnd('/');

        private MerchantDto ToDto(utblPayMerchant m)
        {
            var dto = MerchantDtoOf(m);
            var apiBase = m.WebhookBaseUrl ?? (string.IsNullOrWhiteSpace(_options.PublicApiUrl) ? null : _options.PublicApiUrl.Trim());
            dto.WebhookUrl = apiBase == null ? null : GatewayUrls.Join(apiBase, dto.WebhookPath);
            return dto;
        }

        private static MerchantDto MerchantDtoOf(utblPayMerchant m) => new()
        {
            Id = m.Id,
            ServiceCode = m.ServiceCode,
            ServiceCodes = m.Services.Select(s => s.ServiceCode).OrderBy(c => c).ToList(),
            DefaultEmail = m.DefaultEmail,
            DefaultPhone = m.DefaultPhone,
            DisplayName = m.DisplayName,
            Gateway = m.Gateway,
            Environment = m.Environment,
            MerchantKey = m.MerchantKey,
            ClientId = m.ClientId,
            HasSecret = !string.IsNullOrEmpty(m.SecretProtected),
            HasWebhookSecret = !string.IsNullOrEmpty(m.WebhookSecretProtected),
            HasEncryptionKey = !string.IsNullOrEmpty(m.EncryptionKeyProtected),
            SigningKeyId = m.SigningKeyId,
            EncryptionKeyId = m.EncryptionKeyId,
            ItemCode = m.ItemCode,
            ApiUrl = m.ApiUrl,
            PaymentPageUrl = m.PaymentPageUrl,
            StatusApiUrl = m.StatusApiUrl,
            ReturnBaseUrl = m.ReturnBaseUrl,
            WebhookBaseUrl = m.WebhookBaseUrl,
            ApiConfig = m.ApiConfigJson,
            IsActive = m.IsActive,
            WebhookPath = $"api/payments/webhook/{m.Gateway.ToString().ToLowerInvariant()}/{m.ServiceCode}"
        };

        // ------------------------------------------------------------------ payer details

        public async Task<PayerFieldsDto> GetPayerFieldsAsync(string serviceCode, CancellationToken cancellationToken = default)
        {
            var settings = await _db.utblPayServiceSettings.AsNoTracking().FirstOrDefaultAsync(s => s.ServiceCode == serviceCode, cancellationToken);
            return new PayerFieldsDto
            {
                ServiceCode = serviceCode,
                PayerNameField = settings?.PayerNameField,
                PayerEmailField = settings?.PayerEmailField,
                PayerPhoneField = settings?.PayerPhoneField
            };
        }

        public async Task<PaymentResult<PayerFieldsDto>> SavePayerFieldsAsync(PayerFieldsDto request, string userId, CancellationToken cancellationToken = default)
        {
            var serviceCode = request.ServiceCode?.Trim() ?? string.Empty;
            if (!CodePattern.IsMatch(serviceCode))
                return PaymentResult<PayerFieldsDto>.Fail(PaymentErrorCode.Validation, "Choose the application type.");
            var fields = new[] { request.PayerNameField, request.PayerEmailField, request.PayerPhoneField };
            if (fields.Any(f => f != null && f.Trim().Length > 200) || fields.Any(f => !string.IsNullOrWhiteSpace(f) && !FieldPath.IsMatch(f.Trim())))
                return PaymentResult<PayerFieldsDto>.Fail(PaymentErrorCode.Validation, "Choose the questions from the form (paths like data.email).");

            var settings = await _db.utblPayServiceSettings.FirstOrDefaultAsync(s => s.ServiceCode == serviceCode, cancellationToken);
            if (settings == null)
            {
                settings = new utblPayServiceSettings { ServiceCode = serviceCode };
                _db.utblPayServiceSettings.Add(settings);
            }
            settings.PayerNameField = Blank(request.PayerNameField);
            settings.PayerEmailField = Blank(request.PayerEmailField);
            settings.PayerPhoneField = Blank(request.PayerPhoneField);
            settings.LastModifiedById = userId;
            settings.LastModifiedOn = DateTime.UtcNow;
            await _db.SaveChangesAsync(cancellationToken);
            return PaymentResult<PayerFieldsDto>.Ok(await GetPayerFieldsAsync(serviceCode, cancellationToken), "Payer details saved.");
        }

        private static readonly Regex FieldPath = new(@"^[A-Za-z0-9_.]{1,200}$", RegexOptions.Compiled);

        // ------------------------------------------------------------------ fee lines

        public async Task<IReadOnlyList<FeeRuleDto>> ListFeeRulesAsync(string? serviceCode, CancellationToken cancellationToken = default)
        {
            var rules = await _db.utblPayFeeRules.AsNoTracking()
                .Where(r => serviceCode == null || r.ServiceCode == serviceCode)
                .OrderBy(r => r.ServiceCode).ThenBy(r => r.Purpose).ThenBy(r => r.DistrictID).ThenBy(r => r.SortOrder).ThenBy(r => r.Id)
                .ToListAsync(cancellationToken);
            return rules.Select(ToDto).ToList();
        }

        public async Task<PaymentResult<FeeRuleDto>> SaveFeeRuleAsync(int? id, SaveFeeRuleRequest request, string userId, CancellationToken cancellationToken = default)
        {
            var rule = id == null ? null : await _db.utblPayFeeRules.FirstOrDefaultAsync(r => r.Id == id, cancellationToken);
            if (id != null && rule == null)
                return PaymentResult<FeeRuleDto>.Fail(PaymentErrorCode.NotFound, "Fee line not found.");

            string purpose;
            try
            {
                purpose = PaymentService.NormalizePurpose(request.Purpose);
            }
            catch (PaymentException)
            {
                return PaymentResult<FeeRuleDto>.Fail(PaymentErrorCode.Validation, "The purpose must be 1-50 lowercase letters, digits, '-' or '_' (e.g. payment).");
            }

            var error = !CodePattern.IsMatch(request.ServiceCode ?? string.Empty) ? "Choose the application type."
                : string.IsNullOrWhiteSpace(request.Label) ? "Enter what the line is for (e.g. Application fee)."
                : !Enum.IsDefined(request.Kind) ? "Choose how the amount is worked out."
                : !Enum.IsDefined(request.AppliesTo) ? "Choose which applications the line is charged on."
                : request.Kind is FeeRuleKind.Fixed or FeeRuleKind.PerUnit && request.Amount < 0 ? "The amount cannot be negative."
                : request.Kind == FeeRuleKind.Percent && request.Amount is < -100 or > 1000 ? "The percentage is between -100 and 1000."
                : request.MinAmount != null && request.MaxAmount != null && request.MinAmount > request.MaxAmount ? "The minimum is above the maximum."
                : request.DistrictID is <= 0 ? "Choose a district, or leave it empty for all districts."
                : request.FieldPath?.Trim().Length > 200 || request.RowsPath?.Trim().Length > 200 ? "Field paths are at most 200 characters."
                : request.SourceFormId?.Trim().Length > 100 ? "Choose the report form from the list."
                : request.AppliesWhen?.Trim().Length > 2000 ? "The condition is at most 2000 characters."
                : request.Formula?.Trim().Length > 4000 ? "The formula is at most 4000 characters."
                : new[] { request.AmountFormula, request.MinFormula, request.MaxFormula }.Any(f => f?.Trim().Length > 2000) ? "A value from the form is at most 2000 characters."
                : FeeCalculator.CheckLine(request.Kind, request.FieldPath, request.Formula, request.AppliesWhen, request.TableJson, request.Code, request.RowsPath,
                    request.AmountFormula, request.MinFormula, request.MaxFormula);
            if (error != null)
                return PaymentResult<FeeRuleDto>.Fail(PaymentErrorCode.Validation, error);

            if (rule == null)
            {
                rule = new utblPayFeeRule { CreatedById = userId, CreatedOn = DateTime.UtcNow };
                _db.utblPayFeeRules.Add(rule);
            }
            else
            {
                rule.LastModifiedById = userId;
                rule.LastModifiedOn = DateTime.UtcNow;
            }

            rule.ServiceCode = request.ServiceCode!.Trim();
            rule.Purpose = purpose;
            rule.DistrictID = request.DistrictID;
            rule.Label = request.Label.Trim();
            rule.Kind = request.Kind;
            rule.Amount = request.Kind is FeeRuleKind.Fixed or FeeRuleKind.PerUnit or FeeRuleKind.Percent ? request.Amount : 0;
            rule.FieldPath = request.Kind is FeeRuleKind.PerUnit or FeeRuleKind.FromField or FeeRuleKind.PriceList or FeeRuleKind.Slabs
                ? request.FieldPath!.Trim()
                : null;
            rule.Formula = request.Kind is FeeRuleKind.Formula or FeeRuleKind.Percent ? Blank(request.Formula) : null;
            rule.TableJson = request.Kind switch
            {
                // Stored as read, so the saved table is always well-formed
                FeeRuleKind.PriceList => JsonSerializer.Serialize(FeeCalculator.Prices(request.TableJson).Select(p => new FeePrice { Value = p.Value.Trim(), Amount = p.Amount })),
                FeeRuleKind.Slabs => JsonSerializer.Serialize(FeeCalculator.Slabs(request.TableJson)),
                _ => null
            };
            rule.Code = Blank(request.Code);
            rule.AppliesWhen = Blank(request.AppliesWhen);
            rule.RowsPath = Blank(request.RowsPath);
            rule.SourceFormId = Blank(request.SourceFormId);
            rule.AppliesTo = request.AppliesTo;
            rule.CanBeWaived = request.CanBeWaived;
            rule.AmountFormula = request.Kind is FeeRuleKind.Fixed or FeeRuleKind.PerUnit or FeeRuleKind.Percent ? Blank(request.AmountFormula) : null;
            rule.MinFormula = Blank(request.MinFormula);
            rule.MaxFormula = Blank(request.MaxFormula);
            rule.MinAmount = request.MinAmount;
            rule.MaxAmount = request.MaxAmount;
            rule.SortOrder = request.SortOrder;
            rule.IsActive = request.IsActive;

            await _db.SaveChangesAsync(cancellationToken);
            return PaymentResult<FeeRuleDto>.Ok(ToDto(rule), "Fee line saved.");
        }

        public async Task<PaymentResult> DeleteFeeRuleAsync(int id, CancellationToken cancellationToken = default)
        {
            var rule = await _db.utblPayFeeRules.FirstOrDefaultAsync(r => r.Id == id, cancellationToken);
            if (rule == null)
                return PaymentResult.Fail(PaymentErrorCode.NotFound, "Fee line not found.");

            // Charged fees are kept on each transaction, so lines can be removed safely
            _db.utblPayFeeRules.Remove(rule);
            await _db.SaveChangesAsync(cancellationToken);
            return PaymentResult.Ok("Fee line deleted.");
        }

        // ------------------------------------------------------------------ fee stages

        public async Task<IReadOnlyList<CollectPointDto>> ListCollectPointsAsync(string? serviceCode, CancellationToken cancellationToken = default)
        {
            var points = await _db.utblPayCollectPoints.AsNoTracking()
                .Where(p => serviceCode == null || p.ServiceCode == serviceCode)
                .OrderBy(p => p.ServiceCode).ThenBy(p => p.StageKey == utblPayCollectPoint.SubmitStage ? 0 : 1).ThenBy(p => p.StageKey)
                .ToListAsync(cancellationToken);
            return points.Select(PaymentService.ToDto).ToList();
        }

        public async Task<PaymentResult<CollectPointDto>> SaveCollectPointAsync(int? id, SaveCollectPointRequest request, string userId, CancellationToken cancellationToken = default)
        {
            var point = id == null ? null : await _db.utblPayCollectPoints.FirstOrDefaultAsync(p => p.Id == id, cancellationToken);
            if (id != null && point == null)
                return PaymentResult<CollectPointDto>.Fail(PaymentErrorCode.NotFound, "Fee stage not found.");

            string purpose;
            try
            {
                purpose = PaymentService.NormalizePurpose(request.Purpose);
            }
            catch (PaymentException)
            {
                return PaymentResult<CollectPointDto>.Fail(PaymentErrorCode.Validation, "The purpose must be 1-50 lowercase letters, digits, '-' or '_' (e.g. payment).");
            }

            var serviceCode = request.ServiceCode?.Trim() ?? string.Empty;
            var stageKey = request.StageKey?.Trim() ?? string.Empty;
            var error = !CodePattern.IsMatch(serviceCode) ? "Choose the application type."
                : !PaymentService.IsStageKey(stageKey) ? "The stage is \"submit\" or a step id: 1-100 letters, digits, '_', '-' or '.'."
                : !Enum.IsDefined(request.Mode) ? "Choose how the fee is collected."
                : !request.AllowOnline && !request.AllowOffline ? "Allow online payment, offline payment, or both."
                : request.Label?.Trim().Length > 200 ? "The label is at most 200 characters."
                : request.ChallanDetails?.Trim().Length > 2000 ? "The challan details are at most 2000 characters."
                : request.ChallanValidDays is < 1 or > 365 ? "A challan is valid for 1 to 365 days."
                : !string.IsNullOrWhiteSpace(request.ChallanEndsOn) && !PaymentService.TryYearlyDay(request.ChallanEndsOn, out _, out _)
                    ? "The yearly last day of a challan is month-day, e.g. 03-31."
                : null;
            if (error != null)
                return PaymentResult<CollectPointDto>.Fail(PaymentErrorCode.Validation, error);

            if (await _db.utblPayCollectPoints.AnyAsync(p => p.ServiceCode == serviceCode && p.StageKey == stageKey && p.Id != (id ?? 0), cancellationToken))
                return PaymentResult<CollectPointDto>.Fail(PaymentErrorCode.Validation, $"The stage \"{stageKey}\" already has a fee for this application type.");

            if (point == null)
            {
                point = new utblPayCollectPoint { CreatedById = userId, CreatedOn = DateTime.UtcNow };
                _db.utblPayCollectPoints.Add(point);
            }
            else
            {
                point.LastModifiedById = userId;
                point.LastModifiedOn = DateTime.UtcNow;
            }

            point.ServiceCode = serviceCode;
            point.AllowOnline = request.AllowOnline;
            point.AllowOffline = request.AllowOffline;
            point.ChallanDetails = string.IsNullOrWhiteSpace(request.ChallanDetails) ? null : request.ChallanDetails.Trim();
            point.ChallanValidDays = request.ChallanValidDays;
            point.ChallanEndsOn = PaymentService.TryYearlyDay(request.ChallanEndsOn, out var endMonth, out var endDay) ? $"{endMonth:00}-{endDay:00}" : null;
            point.StageKey = stageKey;
            point.Purpose = purpose;
            point.Mode = request.Mode;
            point.Label = string.IsNullOrWhiteSpace(request.Label) ? null : request.Label.Trim();
            point.IsActive = request.IsActive;

            await _db.SaveChangesAsync(cancellationToken);
            return PaymentResult<CollectPointDto>.Ok(PaymentService.ToDto(point), "Fee stage saved.");
        }

        public async Task<PaymentResult> DeleteCollectPointAsync(int id, CancellationToken cancellationToken = default)
        {
            var point = await _db.utblPayCollectPoints.FirstOrDefaultAsync(p => p.Id == id, cancellationToken);
            if (point == null)
                return PaymentResult.Fail(PaymentErrorCode.NotFound, "Fee stage not found.");

            _db.utblPayCollectPoints.Remove(point);
            await _db.SaveChangesAsync(cancellationToken);
            return PaymentResult.Ok("Fee stage deleted.");
        }

        public async Task<PaymentResult<FeeQuoteDto>> PreviewFeeAsync(FeePreviewRequest request, CancellationToken cancellationToken = default)
        {
            string purpose;
            try
            {
                purpose = PaymentService.NormalizePurpose(request.Purpose);
            }
            catch (PaymentException ex)
            {
                return PaymentResult<FeeQuoteDto>.Fail(ex.Code, ex.Message);
            }

            var variables = FeeValues.FromJson(request.VariablesJson) as Dictionary<string, object?> ?? new(StringComparer.OrdinalIgnoreCase);

            var rules = await ListFeeRulesAsync(request.ServiceCode, cancellationToken);
            var active = FeeCalculator.LinesFor(rules, purpose, request.DistrictID, request.IsRenewal);
            // Lines that read a report form try the sample report answers
            var sampleReport = string.IsNullOrWhiteSpace(request.ReportDataJson) ? request.DataJson : request.ReportDataJson;
            var reports = active.Where(r => !string.IsNullOrWhiteSpace(r.SourceFormId)).Select(r => r.SourceFormId!.Trim()).Distinct(StringComparer.OrdinalIgnoreCase)
                .ToDictionary(id => id, _ => sampleReport ?? "{}", StringComparer.OrdinalIgnoreCase);
            var (lines, error) = FeeCalculator.Calculate(active, FeeContext.From(request.DataJson, variables, request.IsRenewal, reports: reports));
            return PaymentResult<FeeQuoteDto>.Ok(new FeeQuoteDto
            {
                ServiceCode = request.ServiceCode,
                Purpose = purpose,
                Lines = lines,
                Total = Math.Max(0, lines.Sum(l => l.Amount)),
                CanPay = error == null && lines.Count > 0,
                Reason = error ?? (lines.Count == 0 ? "No active fee lines apply." : null)
            });
        }

        internal static FeeRuleDto ToDto(utblPayFeeRule r) => new()
        {
            Id = r.Id,
            ServiceCode = r.ServiceCode,
            Purpose = r.Purpose,
            DistrictID = r.DistrictID,
            Label = r.Label,
            Kind = r.Kind,
            Amount = r.Amount,
            FieldPath = r.FieldPath,
            MinAmount = r.MinAmount,
            MaxAmount = r.MaxAmount,
            Code = r.Code,
            AppliesWhen = r.AppliesWhen,
            Formula = r.Formula,
            TableJson = r.TableJson,
            RowsPath = r.RowsPath,
            SourceFormId = r.SourceFormId,
            AppliesTo = r.AppliesTo,
            AmountFormula = r.AmountFormula,
            MinFormula = r.MinFormula,
            MaxFormula = r.MaxFormula,
            SortOrder = r.SortOrder,
            IsActive = r.IsActive,
            CanBeWaived = r.CanBeWaived
        };

        // ------------------------------------------------------------------ transactions

        public async Task<TransactionPage> ListTransactionsAsync(TransactionQuery query, CancellationToken cancellationToken = default)
        {
            var page = Math.Max(1, query.Page);
            var size = Math.Clamp(query.PageSize, 1, 200);
            var search = query.Search?.Trim();

            var transactions = _db.utblPayTransactions.AsNoTracking()
                .Where(t => query.ServiceCode == null || t.ServiceCode == query.ServiceCode)
                .Where(t => query.Status == null || t.Status == query.Status)
                .Where(t => string.IsNullOrEmpty(search)
                    || t.OrderId.Contains(search) || (t.SubjectNumber != null && t.SubjectNumber.Contains(search))
                    || (t.GatewayPaymentId != null && t.GatewayPaymentId.Contains(search)) || t.PayerName.Contains(search));

            var total = await transactions.CountAsync(cancellationToken);
            var items = await transactions
                .OrderByDescending(t => t.CreatedOn)
                .Skip((page - 1) * size)
                .Take(size)
                .ToListAsync(cancellationToken);

            return new TransactionPage { Items = items.Select(PaymentService.ToDto).ToList(), Total = total, Page = page, PageSize = size };
        }

        public async Task<CollectionsReportDto> GetCollectionsAsync(CollectionsQuery query, CancellationToken cancellationToken = default)
        {
            var today = DateTime.Today;
            var from = (query.From ?? new DateTime(today.Year, today.Month, 1)).Date;
            var to = (query.To ?? today).Date;
            if (to < from)
                (from, to) = (to, from);
            // Completed on is UTC; the period is in local days
            var fromUtc = from.ToUniversalTime();
            var toUtc = to.AddDays(1).ToUniversalTime();

            var paid = await _db.utblPayTransactions.AsNoTracking()
                .Where(t => t.Status == PayStatus.Success && t.CompletedOn >= fromUtc && t.CompletedOn < toUtc)
                .Where(t => query.ServiceCode == null || t.ServiceCode == query.ServiceCode)
                .Where(t => query.Purpose == null || t.Purpose == query.Purpose)
                .Select(t => new { t.ServiceCode, t.Purpose, t.IsOffline, t.Amount, t.BreakdownJson })
                .ToListAsync(cancellationToken);

            var rows = new Dictionary<(string, string, string), CollectionRowDto>();
            foreach (var payment in paid)
            {
                var lines = JsonSerializer.Deserialize<List<FeeLineDto>>(payment.BreakdownJson, GatewayHelpers.Json) ?? new();
                if (lines.Count == 0)
                    lines.Add(new FeeLineDto { Label = "Fee", Amount = payment.Amount });
                foreach (var line in lines)
                {
                    var key = (payment.ServiceCode, payment.Purpose, line.Label);
                    if (!rows.TryGetValue(key, out var row))
                        rows[key] = row = new CollectionRowDto { ServiceCode = payment.ServiceCode, Purpose = payment.Purpose, Line = line.Label };
                    row.Payments++;
                    if (payment.IsOffline)
                        row.Offline += line.Amount;
                    else
                        row.Online += line.Amount;
                    row.Waived += line.WaivedAmount ?? 0;
                }
            }

            var ordered = rows.Values.OrderBy(r => r.ServiceCode).ThenBy(r => r.Purpose).ThenBy(r => r.Line).ToList();
            return new CollectionsReportDto
            {
                From = from,
                To = to,
                Rows = ordered,
                Payments = paid.Count,
                Collected = paid.Sum(p => p.Amount),
                Waived = ordered.Sum(r => r.Waived)
            };
        }

        public async Task<PaymentResult> RetryNotifyAsync(Guid transactionId, CancellationToken cancellationToken = default)
        {
            var transaction = await _db.utblPayTransactions.Include(t => t.Merchant).FirstOrDefaultAsync(t => t.Id == transactionId, cancellationToken);
            if (transaction == null)
                return PaymentResult.Fail(PaymentErrorCode.NotFound, "The payment was not found.");
            if (transaction.Status != PayStatus.Success)
                return PaymentResult.Fail(PaymentErrorCode.InvalidState, "Only successful payments update the application.");

            transaction.NotifiedOn = null;
            await _payments.NotifyAsync(transaction, cancellationToken);
            return transaction.NotifiedOn != null
                ? PaymentResult.Ok("The application was updated.")
                : PaymentResult.Fail(PaymentErrorCode.InvalidState, "The application could not be updated: " + transaction.NotifyError);
        }

        private static string? Blank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }
}
