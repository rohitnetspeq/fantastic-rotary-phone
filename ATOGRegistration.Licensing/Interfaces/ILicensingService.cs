using ATOGRegistration.Licensing.Models.Dtos;

namespace ATOGRegistration.Licensing.Interfaces
{
    /// <summary>
    /// Licences and certificates of services: each service's rules (numbering, when recorded, validity, renewal window,
    /// grace period, reminders), the licences issued, and renewal. PDFs stay with the host.
    /// </summary>
    public interface ILicensingService
    {
        Task<IReadOnlyList<LicenceSettingsDto>> ListSettingsAsync(CancellationToken cancellationToken = default);

        /// <summary>The service's rules; null when it issues no licence through this module.</summary>
        Task<LicenceSettingsDto?> GetSettingsAsync(string serviceCode, CancellationToken cancellationToken = default);

        /// <summary>Adds or updates the rules of a service (one row per service).</summary>
        Task<LicensingResult<LicenceSettingsDto>> SaveSettingsAsync(LicenceSettingsDto request, string userId, CancellationToken cancellationToken = default);

        /// <summary>
        /// Records the licence of an application and returns it; returns the existing one when already recorded, so
        /// the certificate page and the workflow can both call it. A registered renewal (StartRenewalAsync) renews the
        /// licence it belongs to (the old one becomes Renewed). Fails when the service has no active rules.
        /// </summary>
        Task<LicensingResult<LicenceDto>> IssueAsync(IssueLicenceRequest request, string? actorId, CancellationToken cancellationToken = default);

        Task<LicenceDto?> GetAsync(Guid licenceId, CancellationToken cancellationToken = default);

        /// <summary>The latest version of the licence with this number (public verification), or null.</summary>
        Task<LicenceDto?> GetByNumberAsync(string licenceNumber, CancellationToken cancellationToken = default);

        /// <summary>What the licence's document prints, as recorded when it was issued (null: nothing was recorded).</summary>
        Task<string?> GetSnapshotAsync(Guid licenceId, CancellationToken cancellationToken = default);

        /// <summary>The licence issued for an application, if any.</summary>
        Task<LicenceDto?> GetForSubjectAsync(string subjectId, CancellationToken cancellationToken = default);

        /// <summary>
        /// The application's details were changed after approval under control (an authorised officer's edit): the
        /// licence and documents issued for it that are still in force print the new details. Number, validity, title
        /// and template stay. Returns how many were updated.
        /// </summary>
        Task<int> RefreshSnapshotAsync(string subjectId, string snapshotJson, CancellationToken cancellationToken = default);

        /// <summary>Every version of the licence, oldest first: numbers, validity and carried values (their revisions).</summary>
        Task<IReadOnlyList<LicenceHistoryEntryDto>> GetHistoryAsync(Guid licenceId, CancellationToken cancellationToken = default);

        /// <summary>The licence in force of the service that has this number (or had it before), e.g. one entered on a form.</summary>
        Task<LicenceDto?> FindEarlierAsync(string serviceCode, string number, CancellationToken cancellationToken = default);

        /// <summary>The licence a renewal application renews, if it is one.</summary>
        Task<LicenceDto?> GetRenewedByAsync(string renewalSubjectId, CancellationToken cancellationToken = default);

        Task<LicencePage> ListAsync(LicenceQuery query, CancellationToken cancellationToken = default);

        /// <summary>Whether the licence can be renewed today (or on <paramref name="onDate"/>), and how late.</summary>
        Task<LicensingResult<RenewalStatusDto>> GetRenewalAsync(Guid licenceId, DateTime? onDate = null, CancellationToken cancellationToken = default);

        /// <summary>
        /// Registers the renewal application the holder started (refused when it cannot be renewed now or another
        /// renewal is in progress). Returns the renewal status (late, days late) for the host to fill in the form.
        /// </summary>
        Task<LicensingResult<RenewalStatusDto>> StartRenewalAsync(Guid licenceId, string renewalSubjectId, string userId, CancellationToken cancellationToken = default);

        /// <summary>
        /// Registers the holder's change request (the service allows changes; one at a time; not while a renewal is in
        /// progress, nor while it can be renewed unless the service allows that). Approved (IssueAsync of that
        /// application), it becomes a new version of the licence with the same number and validity.
        /// </summary>
        Task<LicensingResult<LicenceDto>> StartAmendmentAsync(Guid licenceId, string amendmentSubjectId, string userId, CancellationToken cancellationToken = default);

        /// <summary>
        /// The same for a change (<see cref="Models.Enums.LicenceAmendmentKind.Change"/>) or an extension: the service
        /// allows extensions, the licence is valid and not expired, nothing else in progress, fewer extensions than
        /// allowed. Approved, the new version's expiry is the one asked for, within the service's maximum.
        /// </summary>
        Task<LicensingResult<LicenceDto>> StartAmendmentAsync(Guid licenceId, string amendmentSubjectId, string userId, Models.Enums.LicenceAmendmentKind kind,
            CancellationToken cancellationToken = default);

        /// <summary>The licence a change request changes, if it is one.</summary>
        Task<LicenceDto?> GetAmendedByAsync(string amendmentSubjectId, CancellationToken cancellationToken = default);

        /// <summary>The renewal or change request was withdrawn or rejected: the licence may be renewed / changed again.</summary>
        Task<LicensingResult> CancelRenewalAsync(string renewalSubjectId, CancellationToken cancellationToken = default);

        /// <summary>Cancels a licence (reason required).</summary>
        Task<LicensingResult<LicenceDto>> RevokeAsync(Guid licenceId, string reason, string userId, CancellationToken cancellationToken = default);

        /// <summary>
        /// Reminders due on <paramref name="today"/>: active licences expiring within one of their service's reminder
        /// days not sent yet. <see cref="MarkRemindedAsync"/> records each once sent.
        /// </summary>
        Task<IReadOnlyList<LicenceReminder>> GetDueRemindersAsync(DateTime today, CancellationToken cancellationToken = default);

        Task MarkRemindedAsync(Guid licenceId, int daysBefore, CancellationToken cancellationToken = default);
    }
}

namespace ATOGRegistration.Licensing.Interfaces.Adapters
{
    /// <summary>
    /// Implemented by the host: sends a renewal reminder (e-mail, SMS, notification). Called by the reminder worker once
    /// per licence and reminder day; an exception leaves it to be retried the next day.
    /// </summary>
    public interface ILicenceReminderSender
    {
        Task SendAsync(LicenceReminder reminder, CancellationToken cancellationToken = default);
    }
}
