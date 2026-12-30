using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ATOGRegistration.Csc.Data;
using ATOGRegistration.Csc.Interfaces;
using ATOGRegistration.Csc.Models;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;

namespace ATOGRegistration.Csc.Services
{
    public class CscWalletService : ICscWalletService
    {
        public const string HttpClientName = "ATOGRegistration.Csc";

        /// <summary>CSC's txn_status of a successful wallet payment.</summary>
        public const string SuccessStatus = "100";

        private static readonly TimeZoneInfo India = FindIndia();

        private readonly CscDbContext _db;
        private readonly ICscSubjectSource _subjects;
        private readonly IHttpClientFactory _http;
        private readonly CscOptions _options;
        private readonly ILogger<CscWalletService> _logger;

        public CscWalletService(CscDbContext db, ICscSubjectSource subjects, IHttpClientFactory http, IOptions<CscOptions> options, ILogger<CscWalletService> logger)
        {
            _db = db;
            _subjects = subjects;
            _http = http;
            _options = options.Value;
            _logger = logger;
        }

        public bool Enabled => _options.Enabled && _options.IsConfigured;

        public decimal FeeFor(string? serviceCode, CscFeeKind kind) => _options.Fees.For(serviceCode, kind);

        public async Task<CscFeeDto> GetFeeAsync(string subjectId, CscVle vle, CancellationToken cancellationToken = default)
        {
            if (!Enabled || !vle.IsVle || string.IsNullOrWhiteSpace(subjectId))
                return new CscFeeDto();

            var attempts = await _db.utblCscPayments.AsNoTracking()
                .Where(p => p.SubjectId == subjectId && p.VleUserId == vle.UserId && p.Status != CscPaymentStatus.Failed)
                .OrderByDescending(p => p.CreatedOn)
                .ToListAsync(cancellationToken);
            var paid = attempts.FirstOrDefault(p => p.Status == CscPaymentStatus.Paid);
            if (paid != null)
                return new CscFeeDto { Paid = ToDto(paid), Amount = paid.Amount, Kind = paid.Kind, Label = Label(paid.Kind) };

            var subject = await _subjects.FindAsync(subjectId, cancellationToken)
                ?? throw new CscException("The application was not found.");
            var kind = subject.SubmittedBefore ? CscFeeKind.NewVle : CscFeeKind.FirstSubmission;
            var amount = _options.Fees.For(subject.ServiceCode, kind);
            var pending = attempts.FirstOrDefault(p => p.Status == CscPaymentStatus.Pending);
            return new CscFeeDto
            {
                Required = amount > 0,
                Amount = amount,
                Kind = kind,
                Label = Label(kind),
                Pending = pending == null ? null : ToDto(pending)
            };
        }

        public async Task<CscCheckoutDto> StartAsync(string subjectId, CscVle vle, string? continueUrl, string? returnUrl, CancellationToken cancellationToken = default)
        {
            if (!Enabled)
                throw new CscException("CSC wallet payments are not set up.");
            if (!vle.IsVle)
                throw new CscException("Only a VLE signed in through CSC Connect pays from a CSC wallet.");

            var fee = await GetFeeAsync(subjectId, vle, cancellationToken);
            if (!fee.Required)
                throw new CscException(fee.Paid != null ? "The VLE service fee of this application is already paid." : "No VLE service fee is due on this application.");

            var target = string.IsNullOrWhiteSpace(_options.ReturnUrl) ? returnUrl : _options.ReturnUrl;
            if (string.IsNullOrWhiteSpace(target) || !Uri.TryCreate(target, UriKind.Absolute, out _))
                throw new CscException("The CSC return address is not set (Csc:ReturnUrl).");

            var subject = await _subjects.FindAsync(subjectId, cancellationToken)
                ?? throw new CscException("The application was not found.");
            var now = IndiaNow();
            var payment = new utblCscPayment
            {
                MerchantTxn = NewMerchantTxn(now),
                SubjectId = subjectId,
                SubjectNumber = subject.SubjectNumber,
                ServiceCode = subject.ServiceCode,
                VleUserId = vle.UserId,
                CscId = vle.CscId!.Trim(),
                VleName = Cut(vle.Name, 200),
                Kind = fee.Kind!.Value,
                Amount = fee.Amount,
                ContinueUrl = Cut(continueUrl, 500)
            };
            _db.utblCscPayments.Add(payment);
            await _db.SaveChangesAsync(cancellationToken);

            var message = CscBridgeCrypto.Message(new Dictionary<string, string?>
            {
                ["merchant_id"] = _options.MerchantId,
                ["csc_id"] = payment.CscId,
                ["merchant_txn"] = payment.MerchantTxn,
                ["merchant_txn_date_time"] = now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
                ["product_id"] = _options.ProductId,
                ["product_name"] = _options.ProductName,
                ["txn_amount"] = Amount(payment.Amount),
                ["amount_parameter"] = "NA",
                ["txn_mode"] = "D",
                ["txn_type"] = "P",
                ["merchant_receipt_no"] = payment.MerchantTxn,
                ["csc_share_amount"] = _options.ShareAmount,
                ["pay_to_email"] = "NA",
                ["return_url"] = target,
                ["cancel_url"] = target,
                ["Currency"] = "INR",
                ["Discount"] = "0",
                ["param_1"] = Safe(payment.SubjectNumber),
                ["param_2"] = payment.Id.ToString("N"),
                ["param_3"] = Safe(payment.SubjectId),
                ["param_4"] = string.Empty
            });

            return new CscCheckoutDto
            {
                PaymentId = payment.Id,
                MerchantTxn = payment.MerchantTxn,
                Amount = payment.Amount,
                Url = _options.PayUrl.TrimEnd('/') + "/" + UriHash(now),
                Fields = new Dictionary<string, string> { ["message"] = _options.MerchantId + "|" + Crypto().Encrypt(message) }
            };
        }

        public async Task<CscPaymentDto?> HandleCallbackAsync(string bridgeResponseMessage, CancellationToken cancellationToken = default)
        {
            if (!_options.IsConfigured || string.IsNullOrWhiteSpace(bridgeResponseMessage))
                return null;

            var text = Crypto().Decrypt(bridgeResponseMessage);
            if (text == null)
            {
                await LogAsync(new utblCscPaymentLog { Source = CscLogSource.Callback, Problem = "Unreadable, or CSC's signature did not check out" }, cancellationToken);
                return null;
            }
            return await ApplyAsync(CscBridgeCrypto.Fields(text), CscLogSource.Callback, null, cancellationToken);
        }

        public async Task<CscPaymentDto?> RefreshAsync(Guid paymentId, CancellationToken cancellationToken = default)
        {
            var payment = await _db.utblCscPayments.FirstOrDefaultAsync(p => p.Id == paymentId, cancellationToken);
            if (payment == null)
                return null;
            if (payment.Status != CscPaymentStatus.Pending || !_options.IsConfigured || string.IsNullOrWhiteSpace(_options.BridgeApiUrl))
                return ToDto(payment);

            payment.LastCheckedOn = DateTime.UtcNow;
            payment.CheckCount++;
            await _db.SaveChangesAsync(cancellationToken);

            var fields = await EnquireAsync(payment, cancellationToken);
            return fields == null ? ToDto(payment) : await ApplyAsync(fields, CscLogSource.Enquiry, payment.Id, cancellationToken) ?? ToDto(payment);
        }

        public Task<bool> HasPaidAsync(string subjectId, string vleUserId, CancellationToken cancellationToken = default) =>
            _db.utblCscPayments.AnyAsync(p => p.SubjectId == subjectId && p.VleUserId == vleUserId && p.Status == CscPaymentStatus.Paid, cancellationToken);

        public async Task<CscPaymentDto?> GetPaymentAsync(Guid paymentId, CancellationToken cancellationToken = default) =>
            await _db.utblCscPayments.AsNoTracking().Where(p => p.Id == paymentId).Select(p => ToDto(p)).FirstOrDefaultAsync(cancellationToken);

        public async Task<CscPagedResult<CscPaymentDto>> SearchPaymentsAsync(CscPaymentFilter filter, CancellationToken cancellationToken = default)
        {
            var query = _db.utblCscPayments.AsNoTracking();
            if (!string.IsNullOrWhiteSpace(filter.SubjectId))
                query = query.Where(p => p.SubjectId == filter.SubjectId);
            if (!string.IsNullOrWhiteSpace(filter.VleUserId))
                query = query.Where(p => p.VleUserId == filter.VleUserId);
            if (!string.IsNullOrWhiteSpace(filter.CscId))
                query = query.Where(p => p.CscId == filter.CscId.Trim());
            if (!string.IsNullOrWhiteSpace(filter.ServiceCode))
                query = query.Where(p => p.ServiceCode == filter.ServiceCode);
            if (filter.Status != null)
                query = query.Where(p => p.Status == filter.Status);
            if (filter.From != null)
                query = query.Where(p => p.CreatedOn >= filter.From);
            if (filter.To != null)
                query = query.Where(p => p.CreatedOn < filter.To.Value.Date.AddDays(1));
            if (!string.IsNullOrWhiteSpace(filter.Search))
            {
                var search = filter.Search.Trim();
                query = query.Where(p => p.MerchantTxn.Contains(search) || (p.CscTxn != null && p.CscTxn.Contains(search))
                    || (p.SubjectNumber != null && p.SubjectNumber.Contains(search)) || p.CscId.Contains(search));
            }

            var page = Math.Max(1, filter.Page);
            var size = Math.Clamp(filter.PageSize, 1, 500);
            return new CscPagedResult<CscPaymentDto>
            {
                TotalCount = await query.CountAsync(cancellationToken),
                Items = await query.OrderByDescending(p => p.CreatedOn).Skip((page - 1) * size).Take(size).Select(p => ToDto(p)).ToListAsync(cancellationToken),
                Page = page,
                PageSize = size
            };
        }

        public async Task<IReadOnlyList<CscPaymentLogDto>> GetLogsAsync(Guid paymentId, CancellationToken cancellationToken = default) =>
            await _db.utblCscPaymentLogs.AsNoTracking()
                .Where(l => l.PaymentId == paymentId)
                .OrderBy(l => l.Id)
                .Select(l => new CscPaymentLogDto
                {
                    Id = l.Id, PaymentId = l.PaymentId, MerchantTxn = l.MerchantTxn, Source = l.Source, Verified = l.Verified,
                    TxnStatus = l.TxnStatus, StatusMessage = l.StatusMessage, CscTxn = l.CscTxn, CscId = l.CscId, TxnAmount = l.TxnAmount,
                    FieldsJson = l.FieldsJson, Problem = l.Problem, CreatedOn = l.CreatedOn
                })
                .ToListAsync(cancellationToken);

        // ------------------------------------------------------------------ CSC's answers

        /// <summary>
        /// Applies a verified answer to its payment: paid on txn_status 100 when it is ours (merchant, CSC id and amount
        /// match), failed otherwise (a callback only; an enquiry that is not 100 leaves the payment pending). A paid
        /// payment is never changed again.
        /// </summary>
        private async Task<CscPaymentDto?> ApplyAsync(Dictionary<string, string> fields, CscLogSource source, Guid? paymentId, CancellationToken cancellationToken)
        {
            var merchantTxn = Value(fields, "merchant_txn") ?? Value(fields, "merchant_receipt_no");
            var payment = paymentId != null
                ? await _db.utblCscPayments.FirstOrDefaultAsync(p => p.Id == paymentId, cancellationToken)
                : merchantTxn == null ? null : await _db.utblCscPayments.FirstOrDefaultAsync(p => p.MerchantTxn == merchantTxn, cancellationToken);

            var status = Value(fields, "txn_status");
            var message = Cut(string.Join(" ", new[] { Value(fields, "status_message"), Value(fields, "txn_status_message") }
                .Where(m => !string.IsNullOrWhiteSpace(m)).Distinct()), 500);
            var log = new utblCscPaymentLog
            {
                PaymentId = payment?.Id,
                MerchantTxn = Cut(merchantTxn, 50),
                Source = source,
                Verified = true,
                TxnStatus = Cut(status, 20),
                StatusMessage = message,
                CscTxn = Cut(Value(fields, "csc_txn"), 100),
                CscId = Cut(Value(fields, "csc_id"), 50),
                TxnAmount = Cut(Value(fields, "txn_amount"), 30),
                FieldsJson = JsonSerializer.Serialize(fields)
            };

            if (payment == null)
            {
                log.Problem = "No payment of ours has this merchant_txn";
                await LogAsync(log, cancellationToken);
                return null;
            }

            log.Problem = Mismatch(payment, fields);
            if (log.Problem == null && payment.Status != CscPaymentStatus.Paid)
            {
                if (status == SuccessStatus)
                {
                    payment.Status = CscPaymentStatus.Paid;
                    payment.PaidOn = DateTime.UtcNow;
                    payment.CscTxn = log.CscTxn ?? payment.CscTxn;
                    payment.StatusMessage = message;
                }
                else if (source == CscLogSource.Callback && payment.Status == CscPaymentStatus.Pending)
                {
                    payment.Status = CscPaymentStatus.Failed;
                    payment.CscTxn = log.CscTxn ?? payment.CscTxn;
                    payment.StatusMessage = message ?? $"CSC status {status}";
                }
            }
            else if (log.Problem != null)
            {
                _logger.LogWarning("CSC answer for {MerchantTxn} not applied: {Problem}", payment.MerchantTxn, log.Problem);
            }

            _db.utblCscPaymentLogs.Add(log);
            await _db.SaveChangesAsync(cancellationToken);
            return ToDto(payment);
        }

        /// <summary>Why the answer is not about this payment as we sent it, or null.</summary>
        private string? Mismatch(utblCscPayment payment, Dictionary<string, string> fields)
        {
            var merchant = Value(fields, "merchant_id");
            if (merchant != null && merchant != _options.MerchantId)
                return $"merchant_id {merchant} is not ours";
            var cscId = Value(fields, "csc_id");
            if (cscId != null && cscId != payment.CscId)
                return $"csc_id {cscId} is not the payer's ({payment.CscId})";
            var amount = Value(fields, "txn_amount");
            if (Value(fields, "txn_status") == SuccessStatus
                && (amount == null || !decimal.TryParse(amount, NumberStyles.Number, CultureInfo.InvariantCulture, out var paid) || paid != payment.Amount))
                return $"txn_amount {amount} is not {Amount(payment.Amount)}";
            return null;
        }

        /// <summary>CSC Bridge transaction enquiry (POST transaction/enquiry/format/xml); null when it gave no readable answer.</summary>
        private async Task<Dictionary<string, string>?> EnquireAsync(utblCscPayment payment, CancellationToken cancellationToken)
        {
            var crypto = Crypto();
            var request = new XDocument(new XDeclaration("1.0", "UTF-8", "yes"),
                new XElement("xml",
                    new XElement("merchant_id", _options.MerchantId),
                    new XElement("request_data", crypto.Encrypt($"merchant_id={_options.MerchantId}|merchant_txn={payment.MerchantTxn}|"))));
            var url = _options.BridgeApiUrl.TrimEnd('/') + "/transaction/enquiry/format/xml";
            try
            {
                var client = _http.CreateClient(HttpClientName);
                using var content = new StringContent(request.Declaration + request.ToString(SaveOptions.DisableFormatting), Encoding.UTF8, "application/xml");
                using var response = await client.PostAsync(url, content, cancellationToken);
                var body = await response.Content.ReadAsStringAsync(cancellationToken);
                var xml = XDocument.Parse(body);
                var status = xml.Descendants("response_status").FirstOrDefault()?.Value;
                var data = xml.Descendants("response_data").FirstOrDefault()?.Value;
                var text = status == "Success" && !string.IsNullOrWhiteSpace(data) ? crypto.Decrypt(data) : null;
                if (text == null)
                {
                    await LogAsync(new utblCscPaymentLog
                    {
                        PaymentId = payment.Id, MerchantTxn = payment.MerchantTxn, Source = CscLogSource.Enquiry,
                        Problem = Cut($"Enquiry answered {(int)response.StatusCode} {status}: {Cut(body, 300)}", 500)
                    }, cancellationToken);
                    return null;
                }
                return CscBridgeCrypto.Fields(text);
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or System.Xml.XmlException)
            {
                if (cancellationToken.IsCancellationRequested)
                    throw;
                await LogAsync(new utblCscPaymentLog
                {
                    PaymentId = payment.Id, MerchantTxn = payment.MerchantTxn, Source = CscLogSource.Enquiry,
                    Problem = Cut("Enquiry failed: " + ex.Message, 500)
                }, cancellationToken);
                return null;
            }
        }

        private async Task LogAsync(utblCscPaymentLog log, CancellationToken cancellationToken)
        {
            _db.utblCscPaymentLogs.Add(log);
            await _db.SaveChangesAsync(cancellationToken);
        }

        // ------------------------------------------------------------------ helpers

        private CscBridgeCrypto Crypto() => new(_options.CscPublicKey, _options.MerchantPrivateKey);

        private static string Label(CscFeeKind kind) =>
            kind == CscFeeKind.FirstSubmission ? "VLE service fee (first submission)" : "VLE service fee (new VLE)";

        /// <summary>Merchant id + India time to the millisecond + 3 random digits: unique and digits only, as CSC expects.</summary>
        private string NewMerchantTxn(DateTime indiaNow) =>
            Cut(_options.MerchantId + indiaNow.ToString("yyyyMMddHHmmssfff", CultureInfo.InvariantCulture) + RandomNumberGenerator.GetInt32(0, 1000).ToString("D3"), 50)!;

        /// <summary>The number CSC's payment page expects after its URL (BridgePG's uriHash: yyMMddHHmmss × 883 + 117).</summary>
        internal static string UriHash(DateTime indiaNow) =>
            (long.Parse(indiaNow.ToString("yyMMddHHmmss", CultureInfo.InvariantCulture), CultureInfo.InvariantCulture) * 883 + (1000 - 883))
                .ToString(CultureInfo.InvariantCulture);

        private static string Amount(decimal amount) => amount.ToString("0.00", CultureInfo.InvariantCulture);

        /// <summary>A value that cannot break the "a=b|" message.</summary>
        private static string Safe(string? value) => (value ?? string.Empty).Replace("|", " ").Replace("=", " ");

        private static string? Value(Dictionary<string, string> fields, string name) =>
            fields.TryGetValue(name, out var value) && !string.IsNullOrWhiteSpace(value) ? value.Trim() : null;

        private static string? Cut(string? value, int length) =>
            string.IsNullOrWhiteSpace(value) ? null : value.Length <= length ? value : value[..length];

        private static DateTime IndiaNow() => TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, India);

        private static TimeZoneInfo FindIndia()
        {
            foreach (var id in new[] { "India Standard Time", "Asia/Kolkata" })
            {
                try
                {
                    return TimeZoneInfo.FindSystemTimeZoneById(id);
                }
                catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException)
                {
                }
            }
            return TimeZoneInfo.CreateCustomTimeZone("IST", TimeSpan.FromHours(5.5), "India Standard Time", "IST");
        }

        internal static CscPaymentDto ToDto(utblCscPayment p) => new()
        {
            Id = p.Id, MerchantTxn = p.MerchantTxn, SubjectId = p.SubjectId, SubjectNumber = p.SubjectNumber, ServiceCode = p.ServiceCode,
            VleUserId = p.VleUserId, CscId = p.CscId, VleName = p.VleName, Kind = p.Kind, Amount = p.Amount, Status = p.Status,
            CscTxn = p.CscTxn, StatusMessage = p.StatusMessage, ContinueUrl = p.ContinueUrl,
            CreatedOn = p.CreatedOn, PaidOn = p.PaidOn, LastCheckedOn = p.LastCheckedOn
        };
    }
}
