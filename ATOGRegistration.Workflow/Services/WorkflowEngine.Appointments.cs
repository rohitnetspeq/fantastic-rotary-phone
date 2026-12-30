using Microsoft.EntityFrameworkCore;
using ATOGRegistration.Workflow.Models.Constants;
using ATOGRegistration.Workflow.Models.Dtos;
using ATOGRegistration.Workflow.Models.Dtos.Graph;
using ATOGRegistration.Workflow.Models.Dtos.Runtime;
using ATOGRegistration.Workflow.Models.Entities;

namespace ATOGRegistration.Workflow.Services
{
    /// <summary>
    /// Buttons that book an officer's time (ActionDefinition.Appointment): the booking is made with the action, in its
    /// transaction, and refused when the officer is already booked then.
    /// </summary>
    public partial class WorkflowEngine
    {
        private async Task BookAppointmentAsync(RunContext run, utblWfTask task, WorkflowNode node, ActionDefinition action,
            ExecuteActionRequest request, WorkflowActor actor, CancellationToken cancellationToken)
        {
            var settings = action.Appointment;
            if (settings == null)
                return;
            var label = WorkflowAppointments.LabelOf(settings);
            if (request.AppointmentOn == null)
            {
                if (settings.Required)
                    throw new WorkflowException(WorkflowErrorCode.Validation, $"Choose when the {label} is.");
                return;
            }

            var forNext = settings.Officer == AppointmentOfficers.NextOfficer;
            var officerId = forNext ? request.NextOfficerId : actor.UserId;
            if (string.IsNullOrEmpty(officerId))
                throw new WorkflowException(WorkflowErrorCode.Validation,
                    forNext ? $"Choose the officer for the {label}." : "You must be signed in to book this.");

            var (start, end, wholeDay) = WorkflowAppointments.Slot(settings, request.AppointmentOn.Value);
            if (WorkflowAppointments.DateProblem(settings, start, DateTime.Now) is { } problem)
                throw new WorkflowException(WorkflowErrorCode.Validation, problem);

            // Booking again with the same button moves the earlier booking
            var earlier = await _db.utblWfAppointments
                .Where(a => a.InstanceId == run.Instance.Id && a.NodeId == node.Id && a.ActionKey == action.Key && a.CancelledOn == null)
                .ToListAsync(cancellationToken);
            var officerName = officerId == actor.UserId && !string.IsNullOrWhiteSpace(actor.DisplayName)
                ? actor.DisplayName
                : (await _directory.GetUserAsync(officerId, cancellationToken))?.DisplayName ?? officerId;
            if (await WorkflowAppointments.ClashAsync(_db.utblWfAppointments, officerId, officerName, settings, start, end, wholeDay,
                    earlier.Select(a => a.Id).ToList(), cancellationToken) is { } clash)
                throw new WorkflowException(WorkflowErrorCode.Validation, clash);

            foreach (var old in earlier)
            {
                old.CancelledOn = DateTime.UtcNow;
                old.CancelReason = "Booked again";
            }
            var booking = new utblWfAppointment
            {
                InstanceId = run.Instance.Id,
                SubjectId = run.Instance.SubjectId,
                SubjectNumber = run.Instance.SubjectNumber,
                NodeId = node.Id,
                ActionKey = action.Key,
                Title = label,
                OfficerId = officerId,
                OfficerName = officerName,
                StartsOn = start,
                EndsOn = end,
                WholeDay = wholeDay,
                BookedById = actor.UserId ?? string.Empty,
                BookedByName = actor.DisplayName
            };
            _db.utblWfAppointments.Add(booking);
            AddAudit(run, AuditEvents.AppointmentBooked, task, node.Id, node.Id, null,
                $"{label} booked for {WorkflowAppointments.When(booking)} with {officerName}"
                + (earlier.Count > 0 ? $" (was {WorkflowAppointments.When(earlier[0])})" : string.Empty), null);
        }

        /// <summary>An application that ended cancels the bookings still ahead of it.</summary>
        private async Task CancelLaterAppointmentsAsync(RunContext run, CancellationToken cancellationToken)
        {
            if (run.Instance.CompletedOn == null)
                return;
            var now = DateTime.Now;
            var ahead = await _db.utblWfAppointments
                .Where(a => a.InstanceId == run.Instance.Id && a.CancelledOn == null && a.StartsOn > now)
                .ToListAsync(cancellationToken);
            foreach (var booking in ahead)
            {
                booking.CancelledOn = DateTime.UtcNow;
                booking.CancelReason = $"The application ended ({run.Instance.CurrentNodeName ?? run.Instance.Status.ToString()})";
            }
        }
    }
}
