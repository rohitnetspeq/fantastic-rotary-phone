using Microsoft.EntityFrameworkCore;
using ATOGRegistration.Workflow.Models.Constants;
using ATOGRegistration.Workflow.Models.Dtos.Graph;
using ATOGRegistration.Workflow.Models.Dtos.Runtime;
using ATOGRegistration.Workflow.Models.Entities;
using System.Globalization;

namespace ATOGRegistration.Workflow.Services
{
    /// <summary>
    /// Bookings of an officer's time by a button (ActionDefinition.Appointment). Shared by the engine (book, check for
    /// clashes) and the query service (what the dialog asks, the calendars).
    /// </summary>
    internal static class WorkflowAppointments
    {
        public const int MaxPerDay = 50;
        public const int MaxDurationMinutes = 24 * 60;

        public static AppointmentSettingsDto Settings(AppointmentParams settings, DateTime today) => new()
        {
            Label = LabelOf(settings),
            Mode = settings.Mode == AppointmentModes.DateTime ? AppointmentModes.DateTime : AppointmentModes.Date,
            Required = settings.Required,
            MinDate = today.Date.AddDays(Math.Max(0, settings.MinDaysAhead)).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            MaxDate = settings.MaxDaysAhead is { } max ? today.Date.AddDays(max).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : null,
            SkipWeekends = settings.SkipWeekends,
            DurationMinutes = settings.Mode == AppointmentModes.DateTime ? settings.DurationMinutes : 0,
            Officer = settings.Officer == AppointmentOfficers.NextOfficer ? AppointmentOfficers.NextOfficer : AppointmentOfficers.Actor
        };

        public static string LabelOf(AppointmentParams settings) =>
            string.IsNullOrWhiteSpace(settings.Label) ? "Appointment" : settings.Label.Trim();

        /// <summary>The booked period: the whole day, or the start time and the duration.</summary>
        public static (DateTime Start, DateTime End, bool WholeDay) Slot(AppointmentParams settings, DateTime chosen)
        {
            if (settings.Mode != AppointmentModes.DateTime)
                return (chosen.Date, chosen.Date.AddDays(1), true);
            var start = new DateTime(chosen.Year, chosen.Month, chosen.Day, chosen.Hour, chosen.Minute, 0);
            return (start, start.AddMinutes(Math.Clamp(settings.DurationMinutes, 5, MaxDurationMinutes)), false);
        }

        /// <summary>Why the chosen day cannot be booked (too early, too late, a weekend), or null.</summary>
        public static string? DateProblem(AppointmentParams settings, DateTime start, DateTime today)
        {
            var label = LabelOf(settings);
            var first = today.Date.AddDays(Math.Max(0, settings.MinDaysAhead));
            if (start.Date < first)
                return settings.MinDaysAhead <= 0
                    ? $"The {label} cannot be booked in the past."
                    : $"The {label} can be booked from {first:dd MMM yyyy}.";
            if (settings.MaxDaysAhead is { } max && start.Date > today.Date.AddDays(max))
                return $"The {label} can be booked up to {today.Date.AddDays(max):dd MMM yyyy}.";
            if (settings.SkipWeekends && start.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday)
                return $"The {label} cannot be booked on a {start.DayOfWeek}.";
            return null;
        }

        /// <summary>
        /// Why the officer cannot be booked then, or null. A whole-day booking counts against the day's limit
        /// (<see cref="AppointmentParams.PerDay"/>) with every other booking that day; a timed booking may not overlap
        /// another booking (a whole-day one takes the day).
        /// </summary>
        public static async Task<string?> ClashAsync(IQueryable<utblWfAppointment> appointments, string officerId, string? officerName,
            AppointmentParams settings, DateTime start, DateTime end, bool wholeDay, IReadOnlyCollection<long> replaced, CancellationToken cancellationToken)
        {
            var overlapping = await appointments
                .Where(a => a.OfficerId == officerId && a.CancelledOn == null && a.StartsOn < end && a.EndsOn > start && !replaced.Contains(a.Id))
                .OrderBy(a => a.StartsOn)
                .ToListAsync(cancellationToken);
            var who = string.IsNullOrWhiteSpace(officerName) ? "The officer" : officerName;
            if (wholeDay)
            {
                var perDay = Math.Clamp(settings.PerDay, 1, MaxPerDay);
                return overlapping.Count < perDay ? null
                    : $"{who} is already booked on {start:dd MMM yyyy} ({Describe(overlapping)}). Choose another day.";
            }
            return overlapping.Count == 0 ? null
                : $"{who} is already booked then ({Describe(overlapping)}). Choose another time.";
        }

        private static string Describe(IEnumerable<utblWfAppointment> bookings) =>
            string.Join("; ", bookings.Take(5).Select(a =>
                (a.WholeDay ? a.Title : $"{a.Title} {a.StartsOn:HH:mm}–{a.EndsOn:HH:mm}") + (a.SubjectNumber == null ? string.Empty : $" for {a.SubjectNumber}")));

        public static string When(utblWfAppointment appointment) =>
            appointment.WholeDay ? appointment.StartsOn.ToString("dd MMM yyyy", CultureInfo.InvariantCulture)
                : $"{appointment.StartsOn.ToString("dd MMM yyyy HH:mm", CultureInfo.InvariantCulture)}–{appointment.EndsOn.ToString("HH:mm", CultureInfo.InvariantCulture)}";

        public static AppointmentDto ToDto(utblWfAppointment a, string? stepName) => new()
        {
            Id = a.Id,
            SubjectId = a.SubjectId,
            SubjectNumber = a.SubjectNumber,
            Title = a.Title,
            StepName = stepName,
            OfficerId = a.OfficerId,
            OfficerName = a.OfficerName,
            StartsOn = a.StartsOn,
            EndsOn = a.EndsOn,
            WholeDay = a.WholeDay,
            BookedByName = a.BookedByName,
            BookedOn = a.BookedOn,
            CancelledOn = a.CancelledOn,
            CancelReason = a.CancelReason
        };
    }
}
