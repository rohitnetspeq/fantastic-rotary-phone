using ATOGRegistration.Application.DTOs;

namespace ATOGRegistration.Application.Interfaces
{
    /// <summary>
    /// The VLE service fee of the signed-in person on an application: a VLE (signed in with a CSC id) pays it from
    /// their CSC wallet before paying the department's fee and before submitting (section "Csc"). Everyone else, and
    /// everyone while it is turned off, has nothing to pay.
    /// </summary>
    public interface IVleFeeGate
    {
        /// <summary>The fee box for the payment gate; null when the signed-in person pays no VLE fee here.</summary>
        /// <param name="serviceCode">The form's service when the application is not saved yet (its fee).</param>
        Task<CscGateDto?> GetAsync(string? applicationId, string? serviceCode = null, CancellationToken cancellationToken = default);

        /// <summary>Null when nothing stops the signed-in VLE now, otherwise what to do first (pay the VLE fee).</summary>
        Task<string?> CheckAsync(string? applicationId, CancellationToken cancellationToken = default);
    }
}
