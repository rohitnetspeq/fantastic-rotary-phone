using ATOGRegistration.Infrastructure.Services.Licensing;
using Xunit;

namespace ATOGRegistration.Infrastructure.Tests
{
    public class RenewalFeeVariablesTests
    {
        [Theory]
        [InlineData(0, 0, 0, false, false)]
        [InlineData(1, 1, 1, true, false)]
        [InlineData(30, 1, 1, true, false)]
        [InlineData(31, 2, 1, false, true)]
        [InlineData(366, 13, 2, false, true)]
        public void Late_renewals_count_started_months_and_years_and_the_grace_period(int days, int months, int years, bool inGrace, bool afterGrace)
        {
            var values = RenewalFeeVariables.Build(days, graceDays: 30, validTo: new DateTime(2026, 3, 31), licenceNumber: "TL/1");

            Assert.Equal((decimal)days, values["daysLate"]);
            Assert.Equal((decimal)months, values["monthsLate"]);
            Assert.Equal((decimal)years, values["yearsLate"]);
            Assert.Equal(inGrace, values["inGrace"]);
            Assert.Equal(afterGrace, values["afterGrace"]);
            Assert.Equal("2026-03-31", values["validTo"]);
        }
    }
}
