namespace ATOGRegistration.Domain.Entities
{
    /// <summary>
    /// Unsaved answers of a form someone is filling in (an application, a correction, an officer's report form),
    /// kept per user and scope while they type, so a closed tab or lost connection loses nothing. Removed when the form
    /// is submitted or the action taken.
    /// </summary>
    public class utblFormAutosave
    {
        public long Id { get; set; }

        /// <summary>Whose answers these are (AspNetUsers.Id).</summary>
        public string UserId { get; set; } = string.Empty;

        /// <summary>
        /// Which form being filled, e.g. "form:{formId}:new", "app:{applicationId}", "task:{taskId}:{formId}" or
        /// "task:{taskId}:{actionKey}:{formId}".
        /// </summary>
        public string Scope { get; set; } = string.Empty;

        public string DataJson { get; set; } = "{}";
        public DateTime SavedOn { get; set; } = DateTime.UtcNow;
    }
}
