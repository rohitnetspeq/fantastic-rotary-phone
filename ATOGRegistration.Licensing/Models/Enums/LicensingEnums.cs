namespace ATOGRegistration.Licensing.Models.Enums
{
    /// <summary>When a service's licence / certificate is recorded (it gets its number and validity).</summary>
    public enum LicenceIssueOn : byte
    {
        /// <summary>When the application is finally approved.</summary>
        FinalApproval = 1,

        /// <summary>When the licence / certificate is marked generated (the workflow's generation step).</summary>
        Generated = 2,

        /// <summary>When a fee of the application is paid (online, or a bank receipt accepted): utblLicSettings.IssueFeePurpose.</summary>
        FeePaid = 3,

        /// <summary>When the workflow finishes approved / completed (its End step).</summary>
        Completed = 4,

        /// <summary>When a given workflow button is taken (utblLicSettings / utblLicDocumentType.IssueActionKey).</summary>
        Action = 5,

        /// <summary>Documents only: right after the service's licence is recorded.</summary>
        WithLicence = 6
    }

    /// <summary>Where a document's number comes from.</summary>
    public enum DocumentNumbering : byte
    {
        /// <summary>Its own running number (utblLicDocumentType.NumberPattern).</summary>
        Own = 1,

        /// <summary>The licence's number (the document goes with the licence).</summary>
        LicenceNumber = 2,

        /// <summary>No number.</summary>
        None = 3
    }

    /// <summary>How long a licence is valid.</summary>
    public enum LicenceValidityKind : byte
    {
        /// <summary>It does not expire (no renewal).</summary>
        None = 0,

        /// <summary>A number of days, months or years from the day it starts.</summary>
        Duration = 1,

        /// <summary>Until a fixed date every year, e.g. 31 March.</summary>
        FixedDate = 2,

        /// <summary>Documents only: the licence's validity.</summary>
        SameAsLicence = 3,

        /// <summary>From the application's answers: a start date, an end date or a duration (ValidFromField…).</summary>
        FromAnswers = 4
    }

    /// <summary>What a request on an issued licence is.</summary>
    public enum LicenceAmendmentKind : byte
    {
        /// <summary>Request change: details change, number and validity stay.</summary>
        Change = 1,

        /// <summary>Request extension: the expiry moves later, the number stays.</summary>
        Extension = 2
    }

    public enum LicenceDurationUnit : byte
    {
        Days = 1,
        Months = 2,
        Years = 3
    }

    /// <summary>Where the validity of a renewed licence starts.</summary>
    public enum LicenceRenewalStart : byte
    {
        /// <summary>The day after the old licence expires (continuous, even when renewed early or late).</summary>
        OldExpiry = 1,

        /// <summary>The day the renewal is issued.</summary>
        Issue = 2
    }

    /// <summary>What the holder does to renew (the Renew button).</summary>
    public enum LicenceRenewalMode : byte
    {
        /// <summary>A new application of the same form, prefilled from the last one.</summary>
        SameForm = 1,

        /// <summary>An application of a separate renewal form (its own application type), prefilled where the questions match.</summary>
        RenewalForm = 2,

        /// <summary>Only the renewal fee: once paid, the licence is renewed (no form, no officer).</summary>
        PaymentOnly = 3
    }

    public enum LicenceStatus : byte
    {
        Active = 1,

        /// <summary>A renewal replaced it (RenewedByLicenceId).</summary>
        Renewed = 2,

        /// <summary>Cancelled by an officer (reason kept).</summary>
        Revoked = 3,

        /// <summary>A change request replaced it with a new version (same number and validity; AmendedByLicenceId).</summary>
        Superseded = 4
    }

    /// <summary>
    /// How a licence is numbered when there is an earlier number (a renewal, a number the applicant entered, a licence
    /// imported from the old records).
    /// </summary>
    public enum LicenceNumbering : byte
    {
        /// <summary>A new number from the pattern (the earlier one is kept as EarlierNumber).</summary>
        New = 1,

        /// <summary>The same number (a renewal or a continued licence: the next version).</summary>
        Keep = 2,

        /// <summary>The earlier number rewritten by ReformatPattern, e.g. its serial kept and the year changed.</summary>
        Reformat = 3
    }

    /// <summary>Where a licence stands for renewal on a given day.</summary>
    public enum LicenceRenewalState : byte
    {
        /// <summary>Valid, renewal not open yet.</summary>
        Active = 1,

        /// <summary>Within the renewal window before it expires.</summary>
        RenewalOpen = 2,

        /// <summary>Expired, but within the grace period (late fee).</summary>
        InGrace = 3,

        /// <summary>Expired and past the grace period.</summary>
        Expired = 4,

        /// <summary>Does not expire, was renewed already, or was revoked.</summary>
        NotRenewable = 5
    }
}
