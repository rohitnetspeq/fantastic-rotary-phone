using System.ComponentModel.DataAnnotations;

namespace ATOGRegistration.Application.DTOs
{
    /// <summary>
    /// "Waive charges": a workflow "stay" button whose custom handling is Payments/WaiverForm (dialog), Payments/SubmitWaiver
    /// (submit) and api/payments/waivers/action (API). The officer ticks fee lines that can be waived; the remarks are the
    /// order reference. The workflow decides who may press the button.
    /// </summary>
    public class FeeWaiverActionFormDto : WorkflowActionFormDto
    {
        /// <summary>The fee (payment purpose); from the dialog address (?purpose=), else the fee the step waits for.</summary>
        [Required(ErrorMessage = "The fee to waive is not set for this button.")]
        [RegularExpression("^[a-z0-9_-]{1,50}$", ErrorMessage = "Unknown fee.")]
        public string Purpose { get; set; } = "payment";

        /// <summary>The fee lines ticked (utblPayFeeRules ids).</summary>
        public List<int> RuleIds { get; set; } = new();

        /// <summary>Take the ticked waivers back instead.</summary>
        public bool Revoke { get; set; }

        /// <summary>The fee's lines as they are now (not posted).</summary>
        public List<PaymentFeeLineDto> Lines { get; set; } = new();
        public decimal Total { get; set; }
    }
}
