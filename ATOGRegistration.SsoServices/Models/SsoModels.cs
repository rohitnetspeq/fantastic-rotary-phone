namespace ATOGRegistration.SsoServices.Models
{
    /// <summary>
    /// A notification for the sign-on server, queued until sent (at-least-once, retried with back-off). The
    /// <see cref="IdempotencyKey"/> is sent as the Idempotency-Key header, so a retry never creates a second notification.
    /// </summary>
    public class utblSsoNotification
    {
        public long Id { get; set; }

        /// <summary>Unique per logical notification, e.g. "wf:1234:&lt;user id&gt;". Queuing the same key twice is ignored.</summary>
        public string IdempotencyKey { get; set; } = string.Empty;

        /// <summary>The recipient's SSO user id (the "sub" claim).</summary>
        public string CitizenId { get; set; } = string.Empty;

        public string Title { get; set; } = string.Empty;
        public string Message { get; set; } = string.Empty;
        public string? Status { get; set; }
        public string? ClientName { get; set; }
        public string? ApplicationReferenceNumber { get; set; }
        public string? Category { get; set; }
        public string? NotificationType { get; set; }
        public int? Priority { get; set; }
        public int? ServiceId { get; set; }
        public string? RedirectLink { get; set; }
        public string? DeepLink { get; set; }

        public SsoSendState State { get; set; } = SsoSendState.Pending;
        public int Attempts { get; set; }
        public DateTime NextAttemptOn { get; set; } = DateTime.UtcNow;

        /// <summary>Taken by a sender until then (several API instances may run the sender).</summary>
        public DateTime? LockedUntil { get; set; }

        /// <summary>The server's answer: HTTP status, error code and message.</summary>
        public int? ResponseCode { get; set; }
        public string? LastError { get; set; }

        /// <summary>The server's notification id; "duplicate" answers keep the original one.</summary>
        public string? SsoNotificationId { get; set; }

        public string CorrelationId { get; set; } = Guid.NewGuid().ToString("N");
        public DateTime CreatedOn { get; set; } = DateTime.UtcNow;
        public DateTime? SentOn { get; set; }
    }

    public enum SsoSendState : byte
    {
        Pending = 1,
        Sent = 2,

        /// <summary>Refused for good (400 / 422, e.g. the person is not a registered user) or out of attempts.</summary>
        Dead = 3
    }

    /// <summary>What a host queues: one notification to one person.</summary>
    public class SsoNotificationRequest
    {
        public string IdempotencyKey { get; set; } = string.Empty;
        public string CitizenId { get; set; } = string.Empty;
        public string Title { get; set; } = string.Empty;
        public string Message { get; set; } = string.Empty;
        public string? Status { get; set; }

        /// <summary>The application number: the server groups notifications into a timeline per number.</summary>
        public string? ApplicationReferenceNumber { get; set; }

        /// <summary>This application's service code (mapped to the server's id through SsoServices:ServiceIds).</summary>
        public string? ServiceCode { get; set; }

        /// <summary>Values for {subjectId} / {number} in the configured links, and the host's own link when none is configured.</summary>
        public string? SubjectId { get; set; }
        public string? RedirectLink { get; set; }

        /// <summary>Overrides the configured ones when set.</summary>
        public string? Category { get; set; }
        public string? NotificationType { get; set; }
        public int? Priority { get; set; }
    }

    /// <summary>The application counts of one service, by this application's service code.</summary>
    public class SsoServiceCounts
    {
        public string ServiceCode { get; set; } = string.Empty;
        public int Received { get; set; }
        public int Processing { get; set; }
        public int Approved { get; set; }
        public int Rejected { get; set; }
    }

    /// <summary>The server's answer to one call.</summary>
    public class SsoCallResult
    {
        public int StatusCode { get; init; }
        public bool Success { get; init; }
        public string? ErrorCode { get; init; }
        public string? ErrorMessage { get; init; }

        /// <summary>notificationId / stored ("created", "updated", "duplicate").</summary>
        public string? Id { get; init; }
        public string? Outcome { get; init; }

        /// <summary>The call never reached the server or it failed on its side: worth trying again.</summary>
        public bool Retry { get; init; }
    }
}
