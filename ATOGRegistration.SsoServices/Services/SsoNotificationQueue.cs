using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ATOGRegistration.SsoServices.Data;
using ATOGRegistration.SsoServices.Interfaces;
using ATOGRegistration.SsoServices.Models;

namespace ATOGRegistration.SsoServices.Services
{
    public class SsoNotificationQueue : ISsoNotificationQueue
    {
        private readonly SsoServicesDbContext _db;
        private readonly SsoServicesOptions _options;
        private readonly ILogger<SsoNotificationQueue> _logger;

        public SsoNotificationQueue(SsoServicesDbContext db, IOptions<SsoServicesOptions> options, ILogger<SsoNotificationQueue> logger)
        {
            _db = db;
            _options = options.Value;
            _logger = logger;
        }

        public bool Enabled => _options.Notifications.Enabled && _options.IsConfigured;

        public async Task<bool> EnqueueAsync(SsoNotificationRequest request, CancellationToken cancellationToken = default)
        {
            if (!Enabled)
                return false;
            if (string.IsNullOrWhiteSpace(request.IdempotencyKey) || string.IsNullOrWhiteSpace(request.CitizenId)
                || string.IsNullOrWhiteSpace(request.Title) || string.IsNullOrWhiteSpace(request.Message))
                throw new ArgumentException("An SSO notification needs an idempotency key, a recipient, a title and a message.", nameof(request));

            var key = Cut(request.IdempotencyKey.Trim(), 200)!;
            if (await _db.utblSsoNotifications.AnyAsync(n => n.IdempotencyKey == key, cancellationToken))
                return false;

            var notifications = _options.Notifications;
            var row = new utblSsoNotification
            {
                IdempotencyKey = key,
                CitizenId = request.CitizenId.Trim(),
                Title = Cut(request.Title.Trim(), 200)!,
                Message = Cut(request.Message.Trim(), 2000)!,
                Status = Cut(request.Status, 100),
                ClientName = Cut(_options.ClientName, 200),
                ApplicationReferenceNumber = Cut(request.ApplicationReferenceNumber, 100),
                Category = Cut(request.Category ?? notifications.Category, 100),
                NotificationType = Cut(request.NotificationType ?? notifications.NotificationType, 100),
                Priority = request.Priority ?? notifications.Priority,
                ServiceId = _options.ServiceIdOf(request.ServiceCode),
                RedirectLink = Cut(Fill(notifications.RedirectUrl, request) ?? request.RedirectLink, 1000),
                DeepLink = Cut(Fill(notifications.DeepLink, request), 1000)
            };
            _db.utblSsoNotifications.Add(row);
            try
            {
                await _db.SaveChangesAsync(cancellationToken);
                return true;
            }
            catch (DbUpdateException ex)
            {
                _db.Entry(row).State = EntityState.Detached;
                // Queued at the same moment by another caller (unique key)
                if (!await _db.utblSsoNotifications.AsNoTracking().AnyAsync(n => n.IdempotencyKey == key, cancellationToken))
                    throw;
                _logger.LogDebug(ex, "SSO notification {Key} was already queued", key);
                return false;
            }
        }

        private static string? Fill(string? template, SsoNotificationRequest request) =>
            string.IsNullOrWhiteSpace(template) || (template.Contains("{number}") && string.IsNullOrEmpty(request.ApplicationReferenceNumber))
                ? null
                : template
                    .Replace("{subjectId}", Uri.EscapeDataString(request.SubjectId ?? string.Empty), StringComparison.OrdinalIgnoreCase)
                    .Replace("{number}", Uri.EscapeDataString(request.ApplicationReferenceNumber ?? string.Empty), StringComparison.OrdinalIgnoreCase);

        private static string? Cut(string? value, int length) =>
            string.IsNullOrWhiteSpace(value) ? null : value.Length <= length ? value : value[..length];
    }
}
