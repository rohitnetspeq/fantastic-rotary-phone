namespace ATOGRegistration.SsoServices
{
    /// <summary>
    /// Settings of the sign-on server's service APIs (section "SsoServices"). The service calls them as its own SSO client
    /// with a client_credentials token. Authority, ClientId and ClientSecret left empty are taken from
    /// <see cref="CredentialsFrom"/> (by default the directory sync's "Workflow:Directory:Sso"), so one client is set once.
    /// </summary>
    public class SsoServicesOptions
    {
        public const string Section = "SsoServices";

        /// <summary>Sign-on server address, e.g. https://sso.sikkim.gov.in.</summary>
        public string? Authority { get; set; }

        /// <summary>Where the service APIs are (api/v1/...); Authority when empty.</summary>
        public string? ApiBaseUrl { get; set; }

        /// <summary>The token endpoint; Authority + /connect/token when empty.</summary>
        public string? TokenEndpoint { get; set; }

        /// <summary>The service's own SSO client and its plain secret.</summary>
        public string? ClientId { get; set; }
        public string? ClientSecret { get; set; }

        /// <summary>Configuration section whose Authority / ClientId / ClientSecret / TokenEndpoint fill the empty ones above.</summary>
        public string? CredentialsFrom { get; set; } = "Workflow:Directory:Sso";

        /// <summary>
        /// Send a client_credentials token with each call. The server accepts calls without one while its
        /// ServiceApi:RequireAuth is false; with a token it also knows which client sent them.
        /// </summary>
        public bool UseToken { get; set; } = true;

        public int TimeoutSeconds { get; set; } = 30;

        /// <summary>Shown to citizens as the source of the notifications ("clientName"), e.g. "Trade Licence Service".</summary>
        public string? ClientName { get; set; }

        /// <summary>
        /// The sign-on server's numeric service id of each of this application's services, by service code
        /// (Admin → Workflow → Services), e.g. { "TRADE-LICENCE": 101 }. Sent as "serviceId" with notifications; services
        /// without one are left out of the statistics.
        /// </summary>
        public Dictionary<string, int> ServiceIds { get; set; } = new(StringComparer.OrdinalIgnoreCase);

        public SsoNotificationOptions Notifications { get; set; } = new();

        public SsoStatisticsOptions Statistics { get; set; } = new();

        public bool IsConfigured => !string.IsNullOrWhiteSpace(Authority) || !string.IsNullOrWhiteSpace(ApiBaseUrl);

        public bool HasClient => !string.IsNullOrWhiteSpace(ClientId) && !string.IsNullOrWhiteSpace(ClientSecret);

        public string ResolvedApiBaseUrl => (string.IsNullOrWhiteSpace(ApiBaseUrl) ? Authority ?? string.Empty : ApiBaseUrl).TrimEnd('/');

        public string ResolvedTokenEndpoint =>
            string.IsNullOrWhiteSpace(TokenEndpoint) ? (Authority ?? string.Empty).TrimEnd('/') + "/connect/token" : TokenEndpoint.Trim();

        public int? ServiceIdOf(string? serviceCode) =>
            !string.IsNullOrWhiteSpace(serviceCode) && ServiceIds.TryGetValue(serviceCode.Trim(), out var id) ? id : null;
    }

    /// <summary>POST api/v1/notifications: notifications shown to people in the Sikkim GO app and portal (with a push).</summary>
    public class SsoNotificationOptions
    {
        public bool Enabled { get; set; }

        /// <summary>"Applicants" (default): only notifications to applicants. "All": officers' notifications too.</summary>
        public string Audience { get; set; } = SsoAudiences.Applicants;

        public string? Category { get; set; }
        public string NotificationType { get; set; } = "ApplicationStatus";
        public int? Priority { get; set; }

        /// <summary>
        /// The web link opened from a notification; {subjectId} and {number} are filled in. Empty: the host's own link
        /// (Workflow:Notifications:WebBaseUrl + the application). Its host must match the client's ClientUri on the
        /// sign-on server, or the citizen lands on the SSO home page.
        /// </summary>
        public string? RedirectUrl { get; set; }

        /// <summary>Optional in-app link, e.g. sikkimapp://applications/{number}.</summary>
        public string? DeepLink { get; set; }

        /// <summary>Seconds between runs of the sender.</summary>
        public int IntervalSeconds { get; set; } = 30;

        public int BatchSize { get; set; } = 50;

        /// <summary>Attempts before a notification is given up (dead).</summary>
        public int MaxAttempts { get; set; } = 8;

        /// <summary>Sent and dead rows are deleted after this many days (0: kept).</summary>
        public int KeepDays { get; set; } = 90;
    }

    /// <summary>POST api/v1/statistics: the counts of applications of each service, upserted by the server.</summary>
    public class SsoStatisticsOptions
    {
        public bool Enabled { get; set; }

        /// <summary>Minutes between pushes; counts are only sent when they changed.</summary>
        public int IntervalMinutes { get; set; } = 30;

        /// <summary>"sourceService" sent with the counts; ClientName or ClientId when empty.</summary>
        public string? SourceService { get; set; }
    }

    public static class SsoAudiences
    {
        public const string Applicants = "Applicants";
        public const string All = "All";
    }
}
