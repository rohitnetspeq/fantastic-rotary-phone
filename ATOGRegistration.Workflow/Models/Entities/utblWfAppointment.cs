namespace ATOGRegistration.Workflow.Models.Entities
{
    /// <summary>
    /// An officer's booked time for an application (ActionDefinition.Appointment), e.g. a field inspection. Times are the
    /// local times entered; a whole-day booking runs from midnight to midnight. Rebooking with the same button cancels
    /// the earlier booking; it is cancelled too when the application ends before it.
    /// </summary>
    public class utblWfAppointment
    {
        public long Id { get; set; }
        public Guid InstanceId { get; set; }
        public string SubjectId { get; set; } = string.Empty;
        public string? SubjectNumber { get; set; }
        public string NodeId { get; set; } = string.Empty;
        public string ActionKey { get; set; } = string.Empty;

        /// <summary>What is booked (AppointmentParams.Label).</summary>
        public string Title { get; set; } = string.Empty;

        public string OfficerId { get; set; } = string.Empty;
        public string? OfficerName { get; set; }

        public DateTime StartsOn { get; set; }
        public DateTime EndsOn { get; set; }
        public bool WholeDay { get; set; }

        public string BookedById { get; set; } = string.Empty;
        public string? BookedByName { get; set; }
        public DateTime BookedOn { get; set; } = DateTime.UtcNow;

        public DateTime? CancelledOn { get; set; }
        public string? CancelReason { get; set; }
    }
}
