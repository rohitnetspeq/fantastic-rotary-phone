using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using ATOGRegistration.Application.DTOs;
using ATOGRegistration.Application.Interfaces;
using ATOGRegistration.Domain.Entities;
using ATOGRegistration.Infrastructure.Data;
using ATOGRegistration.Shared.Models;

namespace ATOGRegistration.Infrastructure.Services
{
    public class UserSignatureService : IUserSignatureService
    {
        private const int MaxImageBytes = 512 * 1024;

        private readonly ApplicationDbContext _db;
        private readonly IFileSecurityScanner _scanner;
        private readonly ILogger<UserSignatureService> _logger;

        public UserSignatureService(ApplicationDbContext db, IFileSecurityScanner scanner, ILogger<UserSignatureService> logger)
        {
            _db = db;
            _scanner = scanner;
            _logger = logger;
        }

        public async Task<ApproverSignatureDto> GetAsync(string userId, CancellationToken cancellationToken = default)
        {
            var rows = await _db.utblAppUserSignatures.AsNoTracking()
                .Where(s => s.UserId == userId && s.ReplacedOn == null)
                .ToListAsync(cancellationToken);
            SignatureImageDto? Of(UserSignatureKind kind) => rows.FirstOrDefault(r => r.Kind == kind) is { } row
                ? new SignatureImageDto { DataUri = DataUri(row), UploadedOn = DateTime.SpecifyKind(row.CreatedOn, DateTimeKind.Utc) }
                : null;
            return new ApproverSignatureDto { UserId = userId, Signature = Of(UserSignatureKind.Signature), Stamp = Of(UserSignatureKind.Stamp) };
        }

        public async Task<IReadOnlySet<(string UserId, UserSignatureKind Kind)>> UploadedAsync(IReadOnlyCollection<string> userIds, CancellationToken cancellationToken = default) =>
            (await _db.utblAppUserSignatures.AsNoTracking()
                .Where(s => userIds.Contains(s.UserId) && s.ReplacedOn == null)
                .Select(s => new { s.UserId, s.Kind })
                .ToListAsync(cancellationToken))
            .Select(s => (s.UserId, s.Kind)).ToHashSet();

        public async Task<Result> SaveAsync(string userId, UserSignatureKind kind, string imageBase64, string adminId, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(userId) || !Enum.IsDefined(kind))
                return Result.Fail("Choose a signature or a stamp.");

            byte[] image;
            try
            {
                image = Convert.FromBase64String(imageBase64 ?? string.Empty);
            }
            catch (FormatException)
            {
                return Result.Fail("The image could not be read.");
            }
            if (image.Length == 0)
                return Result.Fail("Choose an image.");
            if (image.Length > MaxImageBytes)
                return Result.Fail($"The image must be at most {MaxImageBytes / 1024} KB.");
            // PNG and JPG only: the PDF tool (wkhtmltopdf) shows no WebP
            var type = ImageType(image);
            if (type == null)
                return Result.Fail("The image must be a PNG or JPG.");
            var scan = await _scanner.ScanAsync(image, type == "image/png" ? "signature.png" : "signature.jpg", cancellationToken);
            if (!scan.IsSafe)
                return Result.Fail(scan.Reason ?? "The image is not allowed.");

            var now = DateTime.UtcNow;
            await RetireAsync(userId, kind, now, adminId, cancellationToken);
            _db.utblAppUserSignatures.Add(new utblAppUserSignature { UserId = userId, Kind = kind, Image = image, ContentType = type, CreatedOn = now, UploadedById = adminId });
            try
            {
                await _db.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateException ex)
            {
                // Two uploads at once: only one image may be in use (unique index)
                _logger.LogWarning(ex, "{Kind} image of {User} could not be saved", kind, userId);
                return Result.Fail("The image could not be saved. Please try again.");
            }
            _logger.LogInformation("{Kind} image of {User} uploaded by {Admin}", kind, userId, adminId);
            return Result.Succeed($"{kind} saved.");
        }

        public async Task<Result> RemoveAsync(string userId, UserSignatureKind kind, string adminId, CancellationToken cancellationToken = default)
        {
            if (!await RetireAsync(userId, kind, DateTime.UtcNow, adminId, cancellationToken))
                return Result.Fail("There is no image to remove.");
            await _db.SaveChangesAsync(cancellationToken);
            _logger.LogInformation("{Kind} image of {User} removed by {Admin}", kind, userId, adminId);
            return Result.Succeed($"{kind} removed.");
        }

        public async Task<string?> GetForApprovalAsync(string userId, UserSignatureKind kind, DateTime approvedOn, CancellationToken cancellationToken = default)
        {
            var images = _db.utblAppUserSignatures.AsNoTracking().Where(s => s.UserId == userId && s.Kind == kind);
            var row = await images.Where(s => s.CreatedOn <= approvedOn && (s.ReplacedOn == null || s.ReplacedOn > approvedOn))
                    .OrderByDescending(s => s.CreatedOn).FirstOrDefaultAsync(cancellationToken)
                ?? await images.Where(s => s.CreatedOn > approvedOn)
                    .OrderByDescending(s => s.CreatedOn).FirstOrDefaultAsync(cancellationToken);
            return row == null ? null : DataUri(row);
        }

        private async Task<bool> RetireAsync(string userId, UserSignatureKind kind, DateTime now, string adminId, CancellationToken cancellationToken)
        {
            var current = await _db.utblAppUserSignatures
                .Where(s => s.UserId == userId && s.Kind == kind && s.ReplacedOn == null)
                .ToListAsync(cancellationToken);
            foreach (var row in current)
            {
                row.ReplacedOn = now;
                row.ReplacedById = adminId;
            }
            return current.Count > 0;
        }

        private static string DataUri(utblAppUserSignature row) => $"data:{row.ContentType};base64,{Convert.ToBase64String(row.Image)}";

        /// <summary>The image's type from its first bytes, or null when not allowed.</summary>
        private static string? ImageType(byte[] bytes)
        {
            if (bytes.Length > 8 && bytes[0] == 0x89 && bytes[1] == 0x50 && bytes[2] == 0x4E && bytes[3] == 0x47)
                return "image/png";
            return bytes.Length > 3 && bytes[0] == 0xFF && bytes[1] == 0xD8 && bytes[2] == 0xFF ? "image/jpeg" : null;
        }
    }
}
