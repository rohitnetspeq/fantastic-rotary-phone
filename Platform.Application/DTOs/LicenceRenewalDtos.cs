namespace Platform.Application.DTOs
{
    /// <summary>Form data keys set on renewal applications (and set to false / 0 on new ones of a service with licence rules).</summary>
    public static class RenewalFormKeys
    {
        public const string IsRenewal = "isRenewal";
        public const string DaysLate = "renewalDaysLate";
        public const string LicenceNumber = "renewalLicenceNumber";

        /// <summary>A change request of an issued licence (Request change), and the licence it changes.</summary>
        public const string IsAmendment = "isAmendment";
        public const string AmendmentLicenceNumber = "amendmentLicenceNumber";

        /// <summary>
        /// An extension request (Request extension): the licence it extends, its current expiry (yyyy-MM-dd) and the
        /// longest extension in days the service allows (absent: no fixed limit), for the form's own checks.
        /// </summary>
        public const string IsExtension = "isExtension";
        public const string ExtensionLicenceNumber = "extensionLicenceNumber";
        public const string ExtensionCurrentValidTo = "extensionCurrentValidTo";
        public const string ExtensionMaxDays = "extensionMaxDays";

        /// <summary>
        /// The earlier licence number entered (the service's "earlier licence number" question) is a licence in the
        /// records (imported or issued here): the application continues it (isRenewal is true too).
        /// </summary>
        public const string EarlierLicenceFound = "earlierLicenceFound";

        /// <summary>The carried values of the licence renewed or continued (e.g. licenceValues.renewalAmount).</summary>
        public const string LicenceValues = "licenceValues";

        public static readonly string[] All = { IsRenewal, DaysLate, LicenceNumber, IsAmendment, AmendmentLicenceNumber, IsExtension, ExtensionLicenceNumber, ExtensionCurrentValidTo,
            ExtensionMaxDays, EarlierLicenceFound, LicenceValues };
    }

    /// <summary>
    /// The renewal application the Renew button opens: its form (same or renewal form), or, when renewing is only
    /// paying the fee, the payment of <see cref="PaymentPurpose"/>.
    /// </summary>
    public class RenewalApplicationDto
    {
        public string ApplicationId { get; set; } = string.Empty;
        public string FormDefinitionId { get; set; } = string.Empty;

        /// <summary>Payment-only renewal: the purpose to pay; once paid the licence is renewed.</summary>
        public string? PaymentPurpose { get; set; }
        public string LicenceNumber { get; set; } = string.Empty;
        public bool IsLate { get; set; }
        public int DaysLate { get; set; }

        /// <summary>The renewal had been started before: the existing draft is continued.</summary>
        public bool Continued { get; set; }
    }

    /// <summary>The licence shown on an application row of the list, with the Renew button when it can be renewed.</summary>
    public class ApplicationLicenceInfoDto
    {
        public Guid LicenceId { get; set; }
        public string Name { get; set; } = string.Empty;
        public string LicenceNumber { get; set; } = string.Empty;
        public DateTime? ValidTo { get; set; }

        /// <summary>Active, RenewalOpen, InGrace, Expired, NotRenewable (Platform.Licensing LicenceRenewalState).</summary>
        public string RenewalState { get; set; } = string.Empty;

        /// <summary>Active, Renewed, Revoked.</summary>
        public string Status { get; set; } = string.Empty;

        /// <summary>The holder may renew it now (open, in grace, or allowed late; none in progress).</summary>
        public bool CanRenew { get; set; }
        public bool IsLate { get; set; }
        public int DaysLate { get; set; }
        public string? Reason { get; set; }

        /// <summary>This row is the renewal application of the licence (not the one it was issued for).</summary>
        public bool IsRenewalApplication { get; set; }

        /// <summary>The licence issued for this application is the first renewal here of an external licence.</summary>
        public bool IsExternalRenewal { get; set; }

        /// <summary>The renewal application in progress, if any.</summary>
        public string? RenewalApplicationId { get; set; }

        /// <summary>Renewing is only paying the renewal fee (no form to fill in).</summary>
        public bool PaymentOnly { get; set; }

        /// <summary>The holder may ask to change it now (Request change); this application is a change request of it.</summary>
        public bool CanAmend { get; set; }
        public bool IsAmendmentApplication { get; set; }

        /// <summary>The holder may ask to extend it now (Request extension); this application is an extension request of it.</summary>
        public bool CanExtend { get; set; }
        public bool IsExtensionApplication { get; set; }

        /// <summary>The download button's text (the service's document settings); the document is Certificates/Download/{LicenceId}.</summary>
        public string DocumentLabel { get; set; } = "Download";

        /// <summary>The user may download the document: not the holder when the service's rules keep it to officers.</summary>
        public bool CanDownload { get; set; } = true;
    }
}
