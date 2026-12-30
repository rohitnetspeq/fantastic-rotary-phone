using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ATOGRegistration.Application.DTOs;
using ATOGRegistration.Application.Helpers;
using ATOGRegistration.Application.Interfaces;
using ATOGRegistration.Domain.Entities;
using ATOGRegistration.Domain.Enums;
using ATOGRegistration.Infrastructure.Data;
using ATOGRegistration.Infrastructure.Services.Workflow.Otp;
using ATOGRegistration.Shared.Models;
using ATOGRegistration.Workflow.Interfaces;
using ATOGRegistration.Workflow.Models.Dtos;
using ATOGRegistration.Workflow.Models.Dtos.Runtime;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace ATOGRegistration.Infrastructure.Services.Applications
{
    /// <summary>Settings of taking over applications with the applicant's one-time code (section "ApplicationHandover").</summary>
    public class ApplicationHandoverOptions
    {
        public const string Section = "ApplicationHandover";

        public bool Enabled { get; set; }

        /// <summary>Only people signed in with a CSC id (VLEs) may take over applications.</summary>
        public bool VlesOnly { get; set; } = true;

        /// <summary>The form questions that may hold the applicant's mobile, tried in order (the first with a number wins).</summary>
        public List<string> MobileFields { get; set; } = new() { "mobile", "mobileNo", "mobileNumber", "applicantMobile", "phone", "phoneNumber", "contactNumber" };

        /// <summary>Per application type (the form's name on the application): its own mobile question, tried first.</summary>
        public Dictionary<string, string> ApplicationTypeMobileFields { get; set; } = new(StringComparer.OrdinalIgnoreCase);

        public int CodeMinutes { get; set; } = 10;
        public int MaxAttempts { get; set; } = 5;

        /// <summary>Codes one person may ask for one application in an hour.</summary>
        public int MaxRequestsPerHour { get; set; } = 3;

        /// <summary>
        /// The SMS, as registered on DLT: {code}, {number} (application) and {vle} (the requester's name, at most 30
        /// characters) are filled in.
        /// </summary>
        public string SmsText { get; set; } = "{code} is the OTP to let CSC operator {vle} handle your application {number}. Share it only if you want this.";
        public string? SmsTemplateId { get; set; }
    }

    /// <summary>
    /// Taking over an application filed by someone else, with the applicant's one-time code: the application, its
    /// workflow applicant and open applicant steps become the requester's. Independent of the VLE service fee: a VLE who
    /// takes an application over simply pays the "new VLE" fee when they submit it.
    /// </summary>
    public class ApplicationHandoverService : IApplicationHandoverService
    {
        private readonly ApplicationDbContext _db;
        private readonly ICurrentUserService _currentUser;
        private readonly IHttpContextAccessor _http;
        private readonly IWorkflowEngine _workflow;
        private readonly SmsGateway _sms;
        private readonly ApplicationHandoverOptions _options;
        private readonly OtpOptions _otp;
        private readonly ILogger<ApplicationHandoverService> _logger;

        public ApplicationHandoverService(ApplicationDbContext db, ICurrentUserService currentUser, IHttpContextAccessor http, IWorkflowEngine workflow,
            SmsGateway sms, IOptions<ApplicationHandoverOptions> options, IOptions<OtpOptions> otp, ILogger<ApplicationHandoverService> logger)
        {
            _db = db;
            _currentUser = currentUser;
            _http = http;
            _workflow = workflow;
            _sms = sms;
            _options = options.Value;
            _otp = otp.Value;
            _logger = logger;
        }

        public async Task<Result<HandoverChallengeDto>> RequestAsync(string applicationNumber, CancellationToken cancellationToken = default)
        {
            if (Refusal() is { } refused)
                return Result<HandoverChallengeDto>.Fail(refused);
            var userId = _currentUser.UserID!;

            var number = (applicationNumber ?? string.Empty).Trim();
            var application = await _db.utblFormBuilderApplications.AsNoTracking()
                .Where(a => a.ApplicationNumber == number)
                .Select(a => new { a.Id, a.ApplicationNumber, a.Status, a.CreatedById })
                .FirstOrDefaultAsync(cancellationToken);
            // Drafts are private to their author: they are not found either
            if (application == null || ApplicationStatuses.IsUnsubmitted(application.Status))
                return Result<HandoverChallengeDto>.Fail("No submitted application has this number.");
            if (application.CreatedById == userId)
                return Result<HandoverChallengeDto>.Fail("This application is already yours.");

            var since = DateTime.UtcNow.AddHours(-1);
            var recent = await _db.utblAppHandovers.CountAsync(h => h.ApplicationId == application.Id && h.RequestedById == userId && h.CreatedOn >= since, cancellationToken);
            if (recent >= Math.Max(1, _options.MaxRequestsPerHour))
                return Result<HandoverChallengeDto>.Fail("Too many codes were sent for this application. Try again in an hour.");

            var mobile = await MobileAsync(application.Id, cancellationToken);
            if (mobile == null)
                return Result<HandoverChallengeDto>.Fail("The application has no mobile number of the applicant to send the code to.");

            var fixedCode = string.IsNullOrWhiteSpace(_otp.FixedCode) ? null : _otp.FixedCode.Trim();
            if (fixedCode == null && !_sms.IsConfigured)
                return Result<HandoverChallengeDto>.Fail("Codes cannot be sent: SMS is not set up (Otp:Sms).");

            // An earlier code for the same application and person stops working
            await _db.utblAppHandovers
                .Where(h => h.ApplicationId == application.Id && h.RequestedById == userId && h.Status == AppHandoverStatus.Pending)
                .ExecuteUpdateAsync(s => s.SetProperty(h => h.Status, AppHandoverStatus.Failed), cancellationToken);

            var code = fixedCode ?? RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6");
            var name = RequesterName();
            var handover = new utblAppHandover
            {
                ApplicationId = application.Id,
                ApplicationNumber = application.ApplicationNumber,
                RequestedById = userId,
                RequestedByName = Cut(name, 200),
                RequestedCscId = Cut(_currentUser.CscId, 50),
                FromUserId = application.CreatedById,
                MobileMasked = Mask(mobile),
                ExpiresOn = DateTime.UtcNow.AddMinutes(Math.Max(1, _options.CodeMinutes))
            };
            handover.CodeHash = Hash(handover.Id, code);

            if (fixedCode == null)
            {
                var text = _options.SmsText
                    .Replace("{code}", code, StringComparison.OrdinalIgnoreCase)
                    .Replace("{number}", Cut(application.ApplicationNumber, 30) ?? string.Empty, StringComparison.OrdinalIgnoreCase)
                    .Replace("{vle}", Cut(name, 30) ?? "a CSC operator", StringComparison.OrdinalIgnoreCase);
                if (!await _sms.SendAsync(mobile, text, _options.SmsTemplateId, cancellationToken))
                    return Result<HandoverChallengeDto>.Fail("The code could not be sent to the applicant's mobile. Please try again.");
            }

            _db.utblAppHandovers.Add(handover);
            await _db.SaveChangesAsync(cancellationToken);
            _logger.LogInformation("{UserId} asked to take over application {Number}; code sent to {Mobile}", userId, application.ApplicationNumber, handover.MobileMasked);
            return Result<HandoverChallengeDto>.Succeed(new HandoverChallengeDto
            {
                HandoverId = handover.Id,
                ApplicationNumber = handover.ApplicationNumber,
                MobileMasked = handover.MobileMasked,
                ExpiresOn = handover.ExpiresOn
            });
        }

        public async Task<Result<HandoverDoneDto>> VerifyAsync(Guid handoverId, string code, CancellationToken cancellationToken = default)
        {
            if (Refusal() is { } refused)
                return Result<HandoverDoneDto>.Fail(refused);
            var userId = _currentUser.UserID!;

            var handover = await _db.utblAppHandovers.FirstOrDefaultAsync(h => h.Id == handoverId && h.RequestedById == userId, cancellationToken);
            if (handover == null || handover.Status != AppHandoverStatus.Pending)
                return Result<HandoverDoneDto>.Fail("This code request is no longer valid. Ask for a new code.");
            if (handover.ExpiresOn < DateTime.UtcNow)
                return Result<HandoverDoneDto>.Fail("The code has expired. Ask for a new code.");

            handover.Attempts++;
            var right = CryptographicOperations.FixedTimeEquals(
                Encoding.ASCII.GetBytes(handover.CodeHash), Encoding.ASCII.GetBytes(Hash(handover.Id, (code ?? string.Empty).Trim())));
            if (!right)
            {
                if (handover.Attempts >= Math.Max(1, _options.MaxAttempts))
                    handover.Status = AppHandoverStatus.Failed;
                await _db.SaveChangesAsync(cancellationToken);
                return Result<HandoverDoneDto>.Fail(handover.Status == AppHandoverStatus.Failed
                    ? "Too many wrong codes. Ask for a new code."
                    : "The code is not right.");
            }

            var application = await _db.utblFormBuilderApplications.FirstOrDefaultAsync(a => a.Id == handover.ApplicationId, cancellationToken);
            if (application == null)
                return Result<HandoverDoneDto>.Fail("The application was not found.");

            // The workflow first: its applicant and open applicant steps (nothing to move when it has no active workflow)
            var moved = await _workflow.ChangeApplicantAsync(new ChangeApplicantRequest
            {
                SubjectId = application.Id,
                NewApplicantUserId = userId,
                Remarks = $"Handed over with the applicant's OTP (sent to {handover.MobileMasked})"
                    + (string.IsNullOrEmpty(handover.RequestedCscId) ? string.Empty : $"; CSC ID {handover.RequestedCscId}")
            }, new WorkflowActor { UserId = userId, DisplayName = handover.RequestedByName }, cancellationToken);
            if (!moved.Success && moved.ErrorCode != WorkflowErrorCode.NotFound)
                return Result<HandoverDoneDto>.Fail(moved.Message ?? "The application could not be handed over.");

            application.CreatedById = userId;
            application.LastModifiedById = userId;
            application.LastModifiedOn = DateTime.UtcNow;
            handover.Status = AppHandoverStatus.Done;
            handover.CompletedOn = DateTime.UtcNow;
            await _db.SaveChangesAsync(cancellationToken);

            _logger.LogInformation("Application {Number} handed over from {From} to {To} with the applicant's OTP",
                application.ApplicationNumber, handover.FromUserId, userId);
            return Result<HandoverDoneDto>.Succeed(new HandoverDoneDto { ApplicationId = application.Id, ApplicationNumber = application.ApplicationNumber });
        }

        /// <summary>Why the signed-in person may not take over applications, or null.</summary>
        private string? Refusal()
        {
            if (!_options.Enabled)
                return "Taking over applications is not turned on.";
            if (string.IsNullOrWhiteSpace(_currentUser.UserID))
                return "Sign in first.";
            if (_options.VlesOnly && string.IsNullOrWhiteSpace(_currentUser.CscId))
                return "Only a VLE signed in through CSC Connect can take over applications.";
            return null;
        }

        /// <summary>The applicant's mobile from the latest answers of the application (10 digits), or null.</summary>
        private async Task<string?> MobileAsync(string applicationId, CancellationToken cancellationToken)
        {
            var submission = await _db.utblFormBuilderFormSubmissions.AsNoTracking()
                .Where(s => s.ApplicationId == applicationId)
                .OrderByDescending(s => s.LastModifiedOn ?? s.SubmittedOn)
                .Select(s => new { s.DataJson, s.FormDefinitionId })
                .FirstOrDefaultAsync(cancellationToken);
            if (string.IsNullOrWhiteSpace(submission?.DataJson))
                return null;

            var applicationType = await _db.utblFormBuilderApplications.AsNoTracking()
                .Where(a => a.Id == applicationId).Select(a => a.ApplicationType).FirstOrDefaultAsync(cancellationToken);
            var fields = new List<string>();
            if (applicationType != null && _options.ApplicationTypeMobileFields.TryGetValue(applicationType, out var own))
                fields.Add(own);
            fields.AddRange(_options.MobileFields);
            return FindMobile(submission.DataJson, fields);
        }

        /// <summary>The first of <paramref name="fields"/> (names or "data.name") whose answer is a mobile number.</summary>
        public static string? FindMobile(string dataJson, IEnumerable<string> fields)
        {
            try
            {
                using var json = JsonDocument.Parse(dataJson);
                if (json.RootElement.ValueKind != JsonValueKind.Object)
                    return null;
                foreach (var field in fields.Where(f => !string.IsNullOrWhiteSpace(f)))
                {
                    var name = field.Trim();
                    if (name.StartsWith("data.", StringComparison.OrdinalIgnoreCase))
                        name = name[5..];
                    foreach (var property in json.RootElement.EnumerateObject())
                    {
                        if (!string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase))
                            continue;
                        var value = property.Value.ValueKind switch
                        {
                            JsonValueKind.String => property.Value.GetString(),
                            JsonValueKind.Number => property.Value.GetRawText(),
                            _ => null
                        };
                        if (Normalize(value) is { } mobile)
                            return mobile;
                    }
                }
            }
            catch (JsonException)
            {
            }
            return null;
        }

        /// <summary>An Indian mobile number as 10 digits (a leading +91 / 0 dropped), or null.</summary>
        public static string? Normalize(string? value)
        {
            var digits = new string((value ?? string.Empty).Where(char.IsDigit).ToArray());
            if (digits.Length == 12 && digits.StartsWith("91"))
                digits = digits[2..];
            else if (digits.Length == 11 && digits.StartsWith('0'))
                digits = digits[1..];
            return digits.Length == 10 && digits[0] >= '6' ? digits : null;
        }

        public static string Mask(string mobile) => new string('*', Math.Max(0, mobile.Length - 4)) + mobile[^4..];

        private static string Hash(Guid id, string code) =>
            Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(id.ToString("N") + ":" + code)));

        private string? RequesterName() =>
            SsoClaims.Value(_http.HttpContext?.User, SsoClaims.Name) ?? SsoClaims.Value(_http.HttpContext?.User, SsoClaims.PreferredUsername);

        private static string? Cut(string? value, int length) =>
            string.IsNullOrWhiteSpace(value) ? null : value.Length <= length ? value : value[..length];
    }
}
