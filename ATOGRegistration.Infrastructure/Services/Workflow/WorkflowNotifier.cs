using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using ATOGRegistration.Application.Interfaces;
using ATOGRegistration.Infrastructure.Data;
using ATOGRegistration.Infrastructure.Services.SsoServices;
using ATOGRegistration.Infrastructure.Services.Workflow.Otp;
using ATOGRegistration.Workflow.Interfaces.Adapters;
using ATOGRegistration.Workflow.Models.Dtos.Notifications;
using System.Net;

namespace ATOGRegistration.Infrastructure.Services.Workflow
{
    /// <summary>
    /// Delivers workflow notifications by email. Off unless "Workflow:Notifications:EmailEnabled" is true
    /// (then only logged), so development databases never email real officers.
    /// "Workflow:Notifications:WebBaseUrl" (e.g. https://sdmis.example.gov.in) adds an "Open application" link.
    /// Also by SMS when "Workflow:Notifications:Sms:Enabled" is true, through the gateway of "Otp:Sms", to each
    /// recipient's mobile: only for the kinds of notification given a DLT-registered text under
    /// "Workflow:Notifications:Sms:Templates:&lt;event type&gt;" ({ Text, TemplateId }; event types workflow.taskCreated,
    /// workflow.notify, workflow.taskOverdue, workflow.message). The text's {number}, {step}, {service}, {title},
    /// {message} and {name} are filled in; keep the rest exactly as registered.
    /// Also to the Sikkim GO app and portal when "SsoServices:Notifications:Enabled" is true (ATOGRegistration.SsoServices).
    /// </summary>
    public class WorkflowNotifier : IWorkflowNotifier
    {
        private readonly IEmailService _emailService;
        private readonly ILogger<WorkflowNotifier> _logger;
        private readonly bool _emailEnabled;
        private readonly string? _webBaseUrl;
        private readonly SmsGateway? _sms;
        private readonly UserProfiles? _profiles;
        private readonly IConfiguration _configuration;
        private readonly SsoWorkflowNotifications? _sso;

        public WorkflowNotifier(IEmailService emailService, IConfiguration configuration, ILogger<WorkflowNotifier> logger,
            SmsGateway? sms = null, UserProfiles? profiles = null, SsoWorkflowNotifications? sso = null)
        {
            _emailService = emailService;
            _logger = logger;
            _configuration = configuration;
            _sms = sms;
            _profiles = profiles;
            _sso = sso;
            _emailEnabled = configuration.GetValue<bool>("Workflow:Notifications:EmailEnabled");
            _webBaseUrl = configuration["Workflow:Notifications:WebBaseUrl"]?.TrimEnd('/');
        }

        public async Task SendAsync(WorkflowNotification notification, CancellationToken cancellationToken = default)
        {
            // Sikkim GO app / portal (queued, never throws; keyed per event, so a retried event adds nothing)
            if (_sso != null)
                await _sso.ForwardAsync(notification, cancellationToken);
            await SendSmsAsync(notification, cancellationToken);
            await SendEmailAsync(notification, cancellationToken);
        }

        /// <summary>
        /// The SMS of this kind of notification (its DLT text), to every recipient with a mobile. Best effort: a refused
        /// SMS is logged, never retried (the email carries the notification).
        /// </summary>
        private async Task SendSmsAsync(WorkflowNotification notification, CancellationToken cancellationToken)
        {
            if (_sms == null || _profiles == null || !_configuration.GetValue<bool>("Workflow:Notifications:Sms:Enabled"))
                return;
            var template = _configuration.GetSection($"Workflow:Notifications:Sms:Templates:{notification.EventType}");
            var text = template["Text"];
            if (string.IsNullOrWhiteSpace(text) || !_sms.IsConfigured)
                return;

            var ids = notification.Recipients.Select(r => r.UserId).Where(id => !string.IsNullOrEmpty(id)).Distinct().ToList();
            // Mobiles as Sikkim GO gave them (the synced directory; the signed-in person's claims)
            var profiles = await _profiles.GetManyAsync(ids, cancellationToken);
            foreach (var recipient in notification.Recipients)
            {
                var phone = profiles.GetValueOrDefault(recipient.UserId ?? string.Empty)?.Phone;
                if (string.IsNullOrWhiteSpace(phone))
                    continue;
                var filled = SmsText(text, notification, recipient.DisplayName);
                if (!await _sms.SendAsync(phone, filled, template["TemplateId"], cancellationToken))
                    _logger.LogWarning("Workflow notification {EventId} was not sent by SMS to {User}", notification.EventId, recipient.UserId);
            }
        }

        /// <summary>The DLT text with the notification's values (at most 30 characters each, as DLT variables allow).</summary>
        public static string SmsText(string text, WorkflowNotification notification, string? name)
        {
            static string V(string? value) => (value ?? string.Empty).Length <= 30 ? value ?? string.Empty : value![..30];
            return text
                .Replace("{number}", V(notification.SubjectNumber ?? notification.SubjectId), StringComparison.OrdinalIgnoreCase)
                .Replace("{step}", V(notification.StepName), StringComparison.OrdinalIgnoreCase)
                .Replace("{service}", V(notification.ServiceName), StringComparison.OrdinalIgnoreCase)
                .Replace("{title}", V(notification.Title), StringComparison.OrdinalIgnoreCase)
                .Replace("{message}", V(notification.Message), StringComparison.OrdinalIgnoreCase)
                .Replace("{name}", V(name), StringComparison.OrdinalIgnoreCase);
        }

        private async Task SendEmailAsync(WorkflowNotification notification, CancellationToken cancellationToken)
        {
            var recipients = notification.Recipients.Where(r => !string.IsNullOrWhiteSpace(r.Email)).ToList();

            if (!_emailEnabled)
            {
                _logger.LogInformation("Workflow notification (email off) {EventType} '{Title}' for {Recipients}",
                    notification.EventType, notification.Title, string.Join(", ", notification.Recipients.Select(r => r.DisplayName)));
                return;
            }

            var failed = 0;
            foreach (var recipient in recipients)
            {
                var sent = await _emailService.SendEmailAsync(recipient.Email!, notification.Title, BuildBody(notification, recipient.DisplayName));
                if (!sent)
                    failed++;
            }

            // Retry only when nobody could be reached (partial success is not resent to avoid duplicates)
            if (recipients.Count > 0 && failed == recipients.Count)
                throw new InvalidOperationException($"Workflow notification {notification.EventId} could not be emailed to any recipient.");
        }

        private string BuildBody(WorkflowNotification notification, string recipientName)
        {
            static string E(string? value) => WebUtility.HtmlEncode(value ?? string.Empty);

            var link = string.IsNullOrEmpty(_webBaseUrl) || string.IsNullOrEmpty(notification.SubjectId)
                ? string.Empty
                : $@"<p><a href=""{E(_webBaseUrl + "/WorkflowTasks/Open?subjectId=" + Uri.EscapeDataString(notification.SubjectId))}""
                        style=""display:inline-block;padding:10px 18px;background:#4f46e5;color:#fff;text-decoration:none;border-radius:6px"">Open application</a></p>";

            var service = string.IsNullOrEmpty(notification.ServiceName) ? string.Empty : $"<p style=\"color:#64748b;font-size:13px\">{E(notification.ServiceName)}</p>";

            return $@"<!DOCTYPE html>
<html><body style=""font-family:Arial,sans-serif;line-height:1.6;color:#333"">
<div style=""max-width:600px;margin:0 auto;padding:20px"">
<h3 style=""margin-top:0"">{E(notification.Title)}</h3>
<p>Dear {E(recipientName)},</p>
<p>{E(notification.Message)}</p>
{link}
{service}
<p style=""color:#64748b;font-size:12px"">This is an automated message from SDMIS. Please do not reply.</p>
</div></body></html>";
        }
    }
}
