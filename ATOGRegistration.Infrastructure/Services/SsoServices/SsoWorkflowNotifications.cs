using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ATOGRegistration.SsoServices;
using ATOGRegistration.SsoServices.Interfaces;
using ATOGRegistration.SsoServices.Models;
using ATOGRegistration.Workflow.Data;
using ATOGRegistration.Workflow.Models.Constants;
using ATOGRegistration.Workflow.Models.Dtos.Notifications;
using System.Security.Cryptography;
using System.Text;
using ATOGRegistration.Infrastructure.Services.Workflow;

namespace ATOGRegistration.Infrastructure.Services.SsoServices
{
    /// <summary>
    /// Queues workflow notifications for the sign-on server (Sikkim GO app and portal), next to email and SMS. Only
    /// queues (a local write); ATOGRegistration.SsoServices sends them in the background, so a slow or failing sign-on server
    /// never delays or repeats the workflow's own notifications. The key "wf:&lt;event&gt;:&lt;user&gt;" makes a retried
    /// workflow event queue nothing new.
    /// </summary>
    public class SsoWorkflowNotifications
    {
        private readonly ISsoNotificationQueue _queue;
        private readonly WorkflowDbContext _db;
        private readonly SsoServicesOptions _options;
        private readonly ILogger<SsoWorkflowNotifications> _logger;
        private readonly string? _webBaseUrl;

        public SsoWorkflowNotifications(ISsoNotificationQueue queue, WorkflowDbContext db, IOptions<SsoServicesOptions> options,
            IConfiguration configuration, ILogger<SsoWorkflowNotifications> logger)
        {
            _queue = queue;
            _db = db;
            _options = options.Value;
            _logger = logger;
            _webBaseUrl = configuration["Workflow:Notifications:WebBaseUrl"]?.TrimEnd('/');
        }

        /// <summary>Queues the notification for each recipient. Never throws: email and SMS carry on regardless.</summary>
        public async Task ForwardAsync(WorkflowNotification notification, CancellationToken cancellationToken = default)
        {
            if (!_queue.Enabled)
                return;
            if (!notification.ToApplicant && !string.Equals(_options.Notifications.Audience, SsoAudiences.All, StringComparison.OrdinalIgnoreCase))
                return;

            try
            {
                var application = await ApplicationAsync(notification, cancellationToken);
                var link = string.IsNullOrEmpty(_webBaseUrl) || string.IsNullOrEmpty(notification.SubjectId)
                    ? null
                    : _webBaseUrl + "/WorkflowTasks/Open?subjectId=" + Uri.EscapeDataString(notification.SubjectId);
                if (link == null && !string.IsNullOrEmpty(notification.SubjectId) && string.IsNullOrWhiteSpace(_options.Notifications.RedirectUrl))
                    _logger.LogWarning("Workflow notification {EventId} goes to the sign-on server without a link, so it cannot be clicked: set Workflow:Notifications:WebBaseUrl to the public address of the web app",
                        notification.EventId);
                foreach (var recipient in notification.Recipients.Where(r => !string.IsNullOrWhiteSpace(r.UserId)).GroupBy(r => r.UserId).Select(g => g.First()))
                {
                    var userId = recipient.UserId;
                    await _queue.EnqueueAsync(new SsoNotificationRequest
                    {
                        IdempotencyKey = Key(notification, userId!),
                        CitizenId = userId!,
                        Title = WorkflowNotifier.Personal(notification.Title, link, recipient.DisplayName),
                        Message = WorkflowNotifier.Personal(notification.Message, link, recipient.DisplayName),
                        Status = application.Status,
                        ApplicationReferenceNumber = notification.SubjectNumber ?? application.Number,
                        ServiceCode = application.ServiceCode,
                        SubjectId = notification.SubjectId,
                        RedirectLink = link
                    }, cancellationToken);
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
            {
                _logger.LogError(ex, "Workflow notification {EventId} ({EventType}) could not be queued for the sign-on server",
                    notification.EventId, notification.EventType);
            }
        }

        /// <summary>
        /// One key per event and person. Notifications sent outside the outbox (EventId 0, e.g. licence reminders) are
        /// keyed by their content and day instead, so the same reminder is not repeated on the same day.
        /// </summary>
        public static string Key(WorkflowNotification notification, string userId)
        {
            if (notification.EventId > 0)
                return $"wf:{notification.EventId}:{userId}";
            var content = $"{notification.EventType}|{notification.SubjectId}|{notification.Title}|{notification.Message}|{DateTime.UtcNow:yyyyMMdd}";
            var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(content)))[..32];
            return $"wf:{hash}:{userId}";
        }

        private async Task<(string? Status, string? Number, string? ServiceCode)> ApplicationAsync(WorkflowNotification notification, CancellationToken cancellationToken)
        {
            var instances = _db.utblWfInstances.AsNoTracking();
            var query = notification.InstanceId != null
                ? instances.Where(i => i.Id == notification.InstanceId)
                : !string.IsNullOrEmpty(notification.SubjectId)
                    ? instances.Where(i => i.SubjectId == notification.SubjectId).OrderByDescending(i => i.StartedOn)
                    : null;
            if (query == null)
                return (null, null, null);

            var instance = await query
                .Select(i => new
                {
                    i.Status,
                    i.SubjectNumber,
                    ServiceCode = i.Service.Code,
                    // The status as the service names it (Admin ? Workflow ? Statuses), else the built-in name
                    Custom = _db.utblWfStatuses.Where(s => s.Id == i.StatusId).Select(s => s.Name).FirstOrDefault()
                })
                .FirstOrDefaultAsync(cancellationToken);
            return instance == null
                ? (null, null, null)
                : (instance.Custom ?? WorkflowStatusDefaults.Name(instance.Status), instance.SubjectNumber, instance.ServiceCode);
        }
    }
}
