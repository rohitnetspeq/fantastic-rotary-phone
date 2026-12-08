using ATOGRegistration.Application.DTOs;
using ATOGRegistration.Shared.Models;

namespace ATOGRegistration.Application.Interfaces
{
    /// <summary>
    /// Fee assessment by officers: the officer who can act at a workflow step that assesses a fee (ReviewParams
    /// .FeeAssessment) saves it, changing what the step allows. A service's own code assesses through
    /// api/integration/payments/assessment instead.
    /// </summary>
    public interface IFeeAssessmentDeskService
    {
        Task<Result> SaveAsync(FeeAssessmentSaveDto request, string userId, CancellationToken cancellationToken = default);
    }
}
