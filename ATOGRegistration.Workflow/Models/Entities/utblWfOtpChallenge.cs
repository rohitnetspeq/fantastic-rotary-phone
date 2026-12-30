namespace ATOGRegistration.Workflow.Models.Entities
{
    /// <summary>
    /// A one-time code sent to the user before an action that asks for one (ActionDefinition.Otp). Only a hash of the
    /// code is kept; a provider that checks its own codes keeps none (ProviderReference instead).
    /// </summary>
    public class utblWfOtpChallenge
    {
        public Guid Id { get; set; } = Guid.NewGuid();
        public Guid TaskId { get; set; }
        public string ActionKey { get; set; } = string.Empty;
        public string UserId { get; set; } = string.Empty;

        /// <summary>The provider (IWorkflowOtpProvider.Key) that sent it.</summary>
        public string Channel { get; set; } = string.Empty;

        /// <summary>HMAC-SHA256 of the code, keyed by Id; null when the provider checks its own codes.</summary>
        public string? CodeHash { get; set; }

        /// <summary>The provider's id of the code it sent (for providers that check their own codes).</summary>
        public string? ProviderReference { get; set; }

        /// <summary>Where it went, masked (e.g. ******3210).</summary>
        public string? SentTo { get; set; }

        public DateTime SentOn { get; set; } = DateTime.UtcNow;
        public DateTime ExpiresOn { get; set; }
        public int Attempts { get; set; }
        public int MaxAttempts { get; set; }

        /// <summary>Used for the action, or replaced by a newer code.</summary>
        public DateTime? UsedOn { get; set; }
    }
}
