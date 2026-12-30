using ATOGRegistration.Application.DTOs;
using ATOGRegistration.Shared.Models;

namespace ATOGRegistration.Application.Interfaces
{
    /// <summary>
    /// Renewing a licence / certificate (ATOGRegistration.Licensing) from the applications: the Renew button starts a new
    /// application of the same form, prefilled from the licence's last application and linked to the licence.
    /// </summary>
    public interface ILicenceRenewalService
    {
        /// <summary>
        /// Starts the renewal of the holder's licence (a draft application, prefilled and linked), or returns the
        /// renewal draft already started. Refused when the licence cannot be renewed today.
        /// </summary>
        Task<Result<RenewalApplicationDto>> StartAsync(Guid licenceId, string userId);

        /// <summary>
        /// Request change: starts the holder's change request of a licence (a draft of the same form, prefilled from the
        /// licence's latest application, only the service's changeable questions editable), or returns the one started.
        /// </summary>
        Task<Result<RenewalApplicationDto>> StartAmendmentAsync(Guid licenceId, string userId);

        /// <summary>Request extension: the extension request of the licence (a draft of the same form, prefilled), or the one started.</summary>
        Task<Result<RenewalApplicationDto>> StartExtensionAsync(Guid licenceId, string userId);

        /// <summary>The licences of these applications (issued for one, or being renewed by one) for the list.</summary>
        Task<IReadOnlyDictionary<string, ApplicationLicenceInfoDto>> GetListInfoAsync(IReadOnlyCollection<string> applicationIds, string userId);
    }

    /// <summary>
    /// Sets the renewal fields of an application's form data on every save, from the licensing records (never from
    /// what the browser sent): data.isRenewal for the workflow's Condition step, data.renewalDaysLate for a late fee
    /// line and data.renewalLicenceNumber.
    /// </summary>
    public interface IRenewalFormData
    {
        /// <summary>
        /// Also data.isAmendment / amendmentLicenceNumber for a change request, and, while the holder edits a renewal or
        /// change request, the answers the service does not let them change are put back from the licence's application.
        /// </summary>
        Task ApplyAsync(string? applicationId, string formDefinitionId, Dictionary<string, object> formData);

        /// <summary>The form of a renewal or change request with the questions the holder may not change set read-only.</summary>
        Task<string?> LockSchemaAsync(string? applicationId, string? schemaJson);
    }
}
