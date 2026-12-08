using ATOGRegistration.Infrastructure.Services.Licensing;
using ATOGRegistration.Licensing.Models.Dtos;
using ATOGRegistration.Licensing.Models.Enums;
using Xunit;

namespace ATOGRegistration.Infrastructure.Tests
{
    /// <summary>Which payments renew a licence by themselves (payment-only renewal).</summary>
    public class LicenceRenewalPaymentHandlerTests
    {
        private static LicenceSettingsDto Rules(LicenceRenewalMode mode, string? purpose, bool active = true) =>
            new() { ServiceCode = "TRADE", RenewalMode = mode, RenewalFeePurpose = purpose, IsActive = active };

        [Theory]
        [InlineData(LicenceRenewalMode.PaymentOnly, "renewal", true, "Renewal", true)]
        [InlineData(LicenceRenewalMode.PaymentOnly, "renewal", true, "inspection", false)]
        [InlineData(LicenceRenewalMode.PaymentOnly, "renewal", false, "renewal", false)]
        [InlineData(LicenceRenewalMode.SameForm, null, true, "renewal", false)]
        public void Only_the_renewal_fee_of_a_payment_only_service_renews(LicenceRenewalMode mode, string? purpose, bool active, string paid, bool renews) =>
            Assert.Equal(renews, LicenceRenewalPaymentHandler.IsRenewalFee(Rules(mode, purpose, active), paid));

        [Fact]
        public void No_rules_no_renewal() => Assert.False(LicenceRenewalPaymentHandler.IsRenewalFee(null, "renewal"));
    }
}
