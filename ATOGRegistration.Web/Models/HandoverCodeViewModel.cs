using ATOGRegistration.Application.DTOs;

namespace ATOGRegistration.Web.Models
{
    /// <summary>Handover/Verify: where the code went, and the code form.</summary>
    public class HandoverCodeViewModel
    {
        public HandoverChallengeDto Challenge { get; set; } = new();
        public HandoverVerifyDto Form { get; set; } = new();
    }
}
