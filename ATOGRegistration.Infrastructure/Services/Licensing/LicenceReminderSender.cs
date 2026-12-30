using Microsoft.Extensions.Logging;
using ATOGRegistration.Licensing.Interfaces.Adapters;
using ATOGRegistration.Licensing.Models.Dtos;
using ATOGRegistration.Workflow.Interfaces.Adapters;
using ATOGRegistration.Workflow.Models.Dtos.Adapters;
using ATOGRegistration.Workflow.Models.Dtos.Notifications;
using ATOGRegistration.Workflow.Services.Directory;

namespace ATOGRegistration.Infrastructure.Services.Licensing
{
    /// <summary>
    /// Renewal reminders (Admin → Licences → Rules → Reminders) sent to the holder through the workflow notifications
    /// (WorkflowNotifier: email when Workflow:Notifications:EmailEnabled, otherwise only logged). The holder's e-mail
    /// comes from their Sikkim GO profile (or the workflow directory for officers). Sent by the licence reminder worker in the API.
    /// </summary>
    public class LicenceReminderSender : ILicenceReminderSender
    {
        public const string EventType = "licence.renewalReminder";

        private readonly IWorkflowNotifier _notifier;
        private readonly WorkflowPeople _people;
        private readonly ILogger<LicenceReminderSender> _logger;

        public LicenceReminderSender(IWorkflowNotifier notifier, WorkflowPeople people, ILogger<LicenceReminderSender> logger)
        {
            _notifier = notifier;
            _people = people;
            _logger = logger;
        }

        public async Task SendAsync(LicenceReminder reminder, CancellationToken cancellationToken = default)
        {
            var licence = reminder.Licence;
            var holder = await _people.GetAsync(licence.HolderUserId, cancellationToken);
            if (holder == null)
            {
                // Nobody to send to: not retried (the reminder is marked sent)
                _logger.LogWarning("Renewal reminder for licence {Number}: holder {User} not found", licence.LicenceNumber, licence.HolderUserId);
                return;
            }

            await _notifier.SendAsync(Build(reminder, holder), cancellationToken);
        }

        public static WorkflowNotification Build(LicenceReminder reminder, WorkflowUser holder)
        {
            var licence = reminder.Licence;
            var renewal = licence.Renewal;
            var expires = licence.ValidTo is { } to ? to.ToString("dd MMM yyyy") : "soon";
            var when = reminder.DaysBefore switch
            {
                <= 0 => "today",
                1 => "tomorrow",
                _ => $"in {reminder.DaysBefore} days"
            };

            var message = $"Your {licence.Name} {licence.LicenceNumber} expires on {expires} ({when}). ";
            message += renewal.OpensOn is { } opens && opens > DateTime.Today
                ? $"Renewal opens on {opens:dd MMM yyyy}: then open My Applications and press Renew on the application it was issued for."
                : "To renew it, open My Applications and press Renew on the application it was issued for.";
            if (renewal.GraceEndsOn is { } graceEnds && licence.ValidTo is { } validTo && graceEnds > validTo.Date)
                message += $" After it expires it can still be renewed, with a late fee, until {graceEnds:dd MMM yyyy}.";

            return new WorkflowNotification
            {
                EventType = EventType,
                SubjectId = licence.SubjectId,
                SubjectNumber = licence.SubjectNumber,
                ServiceName = licence.Name,
                Title = $"{licence.Name} {licence.LicenceNumber} expires {when}",
                Message = message,
                ToApplicant = true,
                Recipients = new() { holder }
            };
        }
    }
}
