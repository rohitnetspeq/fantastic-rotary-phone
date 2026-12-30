using ATOGRegistration.Application.DTOs;
using ATOGRegistration.Shared.Models;

namespace ATOGRegistration.Application.Interfaces
{
    /// <summary>
    /// Fee stages (Admin → Payments → Fee stages): the fee an applicant pays when they submit at a stage, with or
    /// without a workflow. The stage is "submit" for a new or draft application, otherwise the workflow step where
    /// the applicant acts (its step id), or a key the page names itself.
    /// </summary>
    public interface IPaymentGateService
    {
        /// <summary>
        /// The fee the applicant must pay before submitting now. <paramref name="applicationId"/> is null for a form
        /// not saved yet (the service is then the form's); <paramref name="stageKey"/> is given by pages with their
        /// own stages, otherwise worked out. Inactive when nothing is collected here.
        /// </summary>
        Task<Result<PaymentGateDto>> GetGateAsync(string? formDefinitionId, string? applicationId, string? stageKey, string userId);

        /// <summary>Null when the applicant may submit now, otherwise why not (the fee of the stage is unpaid).</summary>
        Task<string?> CheckCanSubmitAsync(string? formDefinitionId, string? applicationId, string userId);

        /// <summary>True while a bank receipt of an unpaid fee of the application waits for an officer's verification.</summary>
        Task<bool> IsReceiptAwaitingVerificationAsync(string applicationId);
    }
}
