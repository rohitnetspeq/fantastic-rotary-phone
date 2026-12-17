namespace ATOGRegistration.Domain.Entities
{
    /// <summary>
    /// A request by someone (a VLE) to take over an application filed by another person, confirmed by the applicant
    /// with a one-time code sent to the mobile in the application. Once confirmed the application is theirs: they are
    /// its applicant from then on (the earlier filer is kept here).
    /// </summary>
    public class utblAppHandover
    {
        public Guid Id { get; set; } = Guid.NewGuid();
        public string ApplicationId { get; set; } = string.Empty;
        public string? ApplicationNumber { get; set; }

        /// <summary>Who asks to take it over (Sikkim GO sub), their name and CSC id.</summary>
        public string RequestedById { get; set; } = string.Empty;
        public string? RequestedByName { get; set; }
        public string? RequestedCscId { get; set; }

        /// <summary>Whose it was when asked.</summary>
        public string FromUserId { get; set; } = string.Empty;

        /// <summary>The mobile the code went to, masked (e.g. ******4321).</summary>
        public string? MobileMasked { get; set; }

        /// <summary>SHA-256 of the request id and the code; the code itself is never kept.</summary>
        public string CodeHash { get; set; } = string.Empty;
        public DateTime ExpiresOn { get; set; }
        public int Attempts { get; set; }

        public AppHandoverStatus Status { get; set; } = AppHandoverStatus.Pending;
        public DateTime CreatedOn { get; set; } = DateTime.UtcNow;
        public DateTime? CompletedOn { get; set; }
    }

    public enum AppHandoverStatus : byte
    {
        Pending = 1,

        /// <summary>The applicant's code was right: the application was handed over.</summary>
        Done = 2,

        /// <summary>Too many wrong codes, or replaced by a newer request.</summary>
        Failed = 3
    }
}
