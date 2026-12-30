namespace ATOGRegistration.Workflow.Interfaces.Adapters
{
    /// <summary>
    /// Optional host adapters (any number): deliver the one-time codes buttons may ask for (ActionDefinition.Otp), e.g.
    /// "sms", "email", or your own. A button names one by <see cref="Key"/> (ActionOtpParams.Channel); without a name
    /// the first registered is used. Either the workflow makes the code and the provider only delivers it, or the
    /// provider makes and checks its own codes (<see cref="VerifiesOwnCodes"/>, e.g. an SMS OTP API).
    /// </summary>
    public interface IWorkflowOtpProvider
    {
        /// <summary>The name buttons use, e.g. "sms" or "email".</summary>
        string Key { get; }

        /// <summary>Shown in the designer, e.g. "SMS to the officer's mobile".</summary>
        string Label { get; }

        /// <summary>
        /// True: the provider makes the code, sends it and checks it (<see cref="VerifyAsync"/>); the message then has no
        /// code. False: it only delivers the workflow's code.
        /// </summary>
        bool VerifiesOwnCodes { get; }

        Task<WorkflowOtpSendResult> SendAsync(WorkflowOtpMessage message, CancellationToken cancellationToken = default);

        /// <summary>Only for providers that check their own codes: whether the code entered is right.</summary>
        Task<bool> VerifyAsync(WorkflowOtpCheck check, CancellationToken cancellationToken = default);
    }

    public class WorkflowOtpMessage
    {
        public string UserId { get; init; } = string.Empty;
        public string? UserName { get; init; }
        public string? Email { get; init; }

        /// <summary>The code to deliver; null for providers that make their own.</summary>
        public string? Code { get; init; }

        public int CodeLength { get; init; }
        public string Characters { get; init; } = string.Empty;
        public int ValidMinutes { get; init; }

        /// <summary>The text with the code and its details filled in (ActionOtpParams.Message).</summary>
        public string Text { get; init; } = string.Empty;

        /// <summary>
        /// The button has no text of its own (<see cref="Text"/> is the built-in one): a provider may send its own
        /// approved template instead (e.g. an SMS text registered for DLT), filled from the values below.
        /// </summary>
        public bool IsDefaultText { get; init; }

        /// <summary>Optional: the template id the SMS operator registered for the text (e.g. DLT in India).</summary>
        public string? TemplateId { get; init; }

        public string ActionLabel { get; init; } = string.Empty;
        public string SubjectId { get; init; } = string.Empty;
        public string? SubjectNumber { get; init; }
        public string? StepName { get; init; }
    }

    public class WorkflowOtpSendResult
    {
        public bool Sent { get; init; }

        /// <summary>Where it went, masked, e.g. "******3210" or "t***@gov.in".</summary>
        public string? SentTo { get; init; }

        /// <summary>The provider's id of the code (providers that check their own codes need it back).</summary>
        public string? Reference { get; init; }

        /// <summary>Why it was not sent (shown to the user), e.g. "No mobile number in your profile".</summary>
        public string? Error { get; init; }

        public static WorkflowOtpSendResult Ok(string? sentTo, string? reference = null) => new() { Sent = true, SentTo = sentTo, Reference = reference };
        public static WorkflowOtpSendResult Fail(string error) => new() { Error = error };
    }

    public class WorkflowOtpCheck
    {
        public string UserId { get; init; } = string.Empty;
        public string Code { get; init; } = string.Empty;
        public string? Reference { get; init; }
        public string? SentTo { get; init; }
    }
}
