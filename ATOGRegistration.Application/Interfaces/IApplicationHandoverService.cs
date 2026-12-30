using ATOGRegistration.Application.DTOs;
using ATOGRegistration.Shared.Models;

namespace ATOGRegistration.Application.Interfaces
{
    /// <summary>
    /// Taking over an application filed by someone else (section "ApplicationHandover"; off by default): e.g. a VLE whose
    /// CSC centre the citizen now visits. The applicant agrees with a one-time code sent to the mobile in their
    /// application; the application is then the requester's, with its open applicant steps (workflow).
    /// </summary>
    public interface IApplicationHandoverService
    {
        /// <summary>Finds the application by number and sends the applicant a code.</summary>
        Task<Result<HandoverChallengeDto>> RequestAsync(string applicationNumber, CancellationToken cancellationToken = default);

        /// <summary>Checks the applicant's code and hands the application over to the signed-in person.</summary>
        Task<Result<HandoverDoneDto>> VerifyAsync(Guid handoverId, string code, CancellationToken cancellationToken = default);
    }
}
