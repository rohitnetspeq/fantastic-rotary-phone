using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using ATOGRegistration.Application.Interfaces;
using ATOGRegistration.Infrastructure.Data;
using ATOGRegistration.Infrastructure.Services.SsoServices;
using ATOGRegistration.Infrastructure.Services.Workflow.Otp;
using ATOGRegistration.Workflow.Interfaces.Adapters;
using ATOGRegistration.Workflow.Models.Constants;
using ATOGRegistration.Workflow.Models.Dtos.Notifications;
using System.Net;

namespace ATOGRegistration.Infrastructure.Services.Workflow
{
    /// <summary>
    /// Delivers workflow notifications by email, SMS and the Sikkim GO app. A Notify step (or message) set up in the
    /// workflow is emailed and texted without any switch: setting it up is the choice. Set
    /// "Workflow:Notifications:EmailEnabled" / "Workflow:Notifications:Sms:Enabled" to false to stop those too (e.g. a
    /// copy of the live database). The automatic notifications (tasks, statuses, reminders) are sent by email only when
    /// EmailEnabled is true, otherwise logged.
    /// "Workflow:Notifications:WebBaseUrl" (e.g. https://sdmis.example.gov.in) adds an "Open application" link.
    /// SMS (automatic notifications: only when "Workflow:Notifications:Sms:Enabled" is true) goes through the gateway of "Otp:Sms", to each
    /// recipient's mobile: only for the kinds of notification given a DLT-registered text under
    /// "Workflow:Notifications:Sms:Templates:&lt;event type&gt;" ({ Text, TemplateId }; event types workflow.taskCreated,
    /// workflow.notify, workflow.taskOverdue, workflow.message). The text's {number}, {step}, {service}, {title},
    /// {message} and {name} are filled in; keep the rest exactly as registered.
    /// Also to the Sikkim GO app and portal when "SsoServices:Notifications:Enabled" is true (ATOGRegistration.SsoServices).
    /// A Notify step may choose its channels (email, sms, app; none chosen: all of them, each still switched on here)
    /// and give its own DLT text and template id, which then replace the configured one. {name} (the recipient) and
    /// {link} (the application's address, with WebBaseUrl) are filled here, in the message and the SMS.
    /// A recipient may carry its own mobile (WorkflowUser.Phone, e.g. the applicant's from the form) and the notification
    /// addresses without an account (Contacts); each mobile and email address is told once.
    /// </summary>
    public class WorkflowNotifier : IWorkflowNotifier
    {
        private readonly IEmailService _emailService;
        private readonly ILogger<WorkflowNotifier> _logger;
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
            _webBaseUrl = configuration["Workflow:Notifications:WebBaseUrl"]?.TrimEnd('/');
        }

        public async Task SendAsync(WorkflowNotification notification, CancellationToken cancellationToken = default)
        {
            // Sikkim GO app / portal (queued, never throws; keyed per event, so a retried event adds nothing)
            if (_sso != null && NotifyChannels.Includes(notification.Channels, NotifyChannels.App))
                await _sso.ForwardAsync(notification, cancellationToken);
            var texted = 0;
            if (NotifyChannels.Includes(notification.Channels, NotifyChannels.Sms))
                texted = await SendSmsAsync(notification, cancellationToken);
            if (NotifyChannels.Includes(notification.Channels, NotifyChannels.Email))
                await SendEmailAsync(notification, texted, cancellationToken);
        }

        /// <summary>The site's switch when set; not set: on for what a workflow's Notify step says, off for the rest.</summary>
        private bool IsOn(string setting, WorkflowNotification notification) =>
            _configuration.GetValue<bool?>("Workflow:Notifications:" + setting) ?? notification.EventType == OutboxEvents.Notify;

        /// <summary>The application's address for {link} and the email button; empty without WebBaseUrl.</summary>
        private string Link(WorkflowNotification notification) =>
            string.IsNullOrEmpty(_webBaseUrl) || string.IsNullOrEmpty(notification.SubjectId)
                ? string.Empty
                : _webBaseUrl + "/WorkflowTasks/Open?subjectId=" + Uri.EscapeDataString(notification.SubjectId);

        private string Personal(string text, WorkflowNotification notification, string? name) => Personal(text, Link(notification), name);

        /// <summary>{name} and {link}, the fill-ins that differ per recipient or need the host (also for Sikkim GO).</summary>
        public static string Personal(string? text, string? link, string? name) => (text ?? string.Empty)
            .Replace("{name}", name ?? string.Empty, StringComparison.OrdinalIgnoreCase)
            .Replace("{link}", link ?? string.Empty, StringComparison.OrdinalIgnoreCase);

        /// <summary>
        /// The SMS of this kind of notification (its DLT text), to every recipient with a mobile. Best effort: a refused
        /// SMS is logged, never retried (the email carries the notification). Returns how many were sent.
        /// </summary>
        private async Task<int> SendSmsAsync(WorkflowNotification notification, CancellationToken cancellationToken)
        {
            if (_sms == null || _profiles == null || !IsOn("Sms:Enabled", notification))
                return 0;
            // The Notify step's own DLT text (already filled in), else the configured one of this kind of notification
            var template = _configuration.GetSection($"Workflow:Notifications:Sms:Templates:{notification.EventType}");
            var own = !string.IsNullOrWhiteSpace(notification.SmsText);
            var text = own ? notification.SmsText : template["Text"];
            var templateId = own ? notification.SmsTemplateId : template["TemplateId"];
            if (string.IsNullOrWhiteSpace(text) || !_sms.IsConfigured)
                return 0;

            var ids = notification.Recipients.Where(r => r.AccountContact).Select(r => r.UserId).Where(id => !string.IsNullOrEmpty(id)).Distinct().ToList();
            // Mobiles as Sikkim GO gave them (the synced directory; the signed-in person's claims), unless one is given
            // (e.g. the applicant's from the form)
            var profiles = await _profiles.GetManyAsync(ids, cancellationToken);
            var texted = new HashSet<string>();
            var sent = 0;
            var to = notification.Recipients
                .Select(r => (Phone: !string.IsNullOrWhiteSpace(r.Phone) ? r.Phone : r.AccountContact ? profiles.GetValueOrDefault(r.UserId ?? string.Empty)?.Phone : null,
                    Name: r.DisplayName, Who: r.UserId))
                .Concat(notification.Contacts.Select(c => (c.Phone, Name: c.Name ?? string.Empty, Who: "form contact")));
            foreach (var (phone, name, who) in to)
            {
                if (string.IsNullOrWhiteSpace(phone) || !texted.Add(Digits(phone)))
                    continue;
                var filled = Personal(own ? text! : SmsText(text!, notification, name), notification, Short(name));
                if (await _sms.SendAsync(phone, filled, templateId, cancellationToken))
                    sent++;
                else
                    _logger.LogWarning("Workflow notification {EventId} was not sent by SMS to {User}", notification.EventId, who);
            }
            return sent;
        }

        /// <summary>The last 10 digits: the same mobile written with or without +91.</summary>
        private static string Digits(string phone)
        {
            var digits = new string(phone.Where(char.IsDigit).ToArray());
            return digits.Length > 10 ? digits[^10..] : digits;
        }

        private static string Short(string? value) => (value ?? string.Empty).Length <= 30 ? value ?? string.Empty : value![..30];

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

        private async Task SendEmailAsync(WorkflowNotification notification, int texted, CancellationToken cancellationToken)
        {
            // Each address once: the recipients', then the form's contacts not among them
            var emailed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var recipients = notification.Recipients.Where(r => !string.IsNullOrWhiteSpace(r.Email))
                .Select(r => (Email: r.Email!.Trim(), Name: r.DisplayName))
                .Concat(notification.Contacts.Where(c => !string.IsNullOrWhiteSpace(c.Email)).Select(c => (Email: c.Email!.Trim(), Name: c.Name ?? string.Empty)))
                .Where(r => emailed.Add(r.Email))
                .ToList();

            if (!IsOn("EmailEnabled", notification))
            {
                _logger.LogInformation("Workflow notification (email off) {EventType} '{Title}' for {Recipients}",
                    notification.EventType, notification.Title, string.Join(", ", notification.Recipients.Select(r => r.DisplayName)));
                return;
            }

            var failed = 0;
            foreach (var recipient in recipients)
            {
                var sent = await _emailService.SendEmailAsync(recipient.Email, Personal(notification.Title, notification, recipient.Name), BuildBody(notification, recipient.Name));
                if (!sent)
                    failed++;
            }

            // Retry only when nobody could be reached (partial success, SMS included, is not resent to avoid duplicates)
            if (texted == 0 && recipients.Count > 0 && failed == recipients.Count)
                throw new InvalidOperationException($"Workflow notification {notification.EventId} could not be emailed to any recipient.");
        }

        private string BuildBody(WorkflowNotification notification, string recipientName)
        {
            static string E(string? value) => WebUtility.HtmlEncode(value ?? string.Empty);

            var message = E(Personal(notification.Message, notification, recipientName)).Replace("\n", "<br>");
            var address = Link(notification);
            var link = address.Length == 0
                ? string.Empty
                : $@"<p><a href=""{E(address)}""
                        style=""display:inline-block;padding:10px 18px;background:#4f46e5;color:#fff;text-decoration:none;border-radius:6px"">Open application</a></p>";

            var service = string.IsNullOrEmpty(notification.ServiceName) ? string.Empty : $"<p style=\"color:#64748b;font-size:13px\">{E(notification.ServiceName)}</p>";

            return $@"<!DOCTYPE html>
<html><body style=""font-family:Arial,sans-serif;line-height:1.6;color:#333"">
<div style=""max-width:600px;margin:0 auto;padding:20px"">
<h3 style=""margin-top:0"">{E(Personal(notification.Title, notification, recipientName))}</h3>
<p>Dear {E(recipientName)},</p>
<p>{message}</p>
{link}
{service}
<p style=""color:#64748b;font-size:12px"">This is an automated message from SDMIS. Please do not reply.</p>
</div></body></html>";
        }
    }
}
