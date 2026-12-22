using System.ComponentModel.DataAnnotations;

namespace ATOGRegistration.Application.DTOs
{
    /// <summary>Take over an application: its number (the applicant is sent a one-time code).</summary>
    public class HandoverRequestDto
    {
        [Required(ErrorMessage = "Enter the application number."), StringLength(100)]
        public string ApplicationNumber { get; set; } = string.Empty;
    }

    /// <summary>The applicant's one-time code.</summary>
    public class HandoverVerifyDto
    {
        [Required]
        public Guid HandoverId { get; set; }

        [Required(ErrorMessage = "Enter the code the applicant received."), RegularExpression(@"^\s*\d{4,8}\s*$", ErrorMessage = "Enter the code the applicant received.")]
        public string Code { get; set; } = string.Empty;
    }

    /// <summary>A code was sent to the applicant.</summary>
    public class HandoverChallengeDto
    {
        public Guid HandoverId { get; set; }
        public string? ApplicationNumber { get; set; }
        public string? MobileMasked { get; set; }
        public DateTime ExpiresOn { get; set; }
    }

    /// <summary>The application is now the requester's.</summary>
    public class HandoverDoneDto
    {
        public string ApplicationId { get; set; } = string.Empty;
        public string? ApplicationNumber { get; set; }
    }
}
