using ATOGRegistration.Infrastructure.Services.Applications;
using Xunit;

namespace ATOGRegistration.Infrastructure.Tests
{
    public class ApplicationHandoverTests
    {
        [Theory]
        [InlineData("9876543210", "9876543210")]
        [InlineData("+91 98765 43210", "9876543210")]
        [InlineData("09876543210", "9876543210")]
        [InlineData("12345", null)]
        [InlineData("1876543210", null)]
        [InlineData(null, null)]
        public void Mobile_numbers_are_ten_indian_digits(string? value, string? expected) =>
            Assert.Equal(expected, ApplicationHandoverService.Normalize(value));

        [Fact]
        public void The_first_configured_question_with_a_mobile_wins()
        {
            const string data = """{ "name": "Asha", "phone": "not given", "applicantMobile": 9876543210, "mobile": "+91-9123456789" }""";

            Assert.Equal("9876543210", ApplicationHandoverService.FindMobile(data, new[] { "data.phone", "applicantMobile", "mobile" }));
            Assert.Equal("9123456789", ApplicationHandoverService.FindMobile(data, new[] { "MOBILE" }));
            Assert.Null(ApplicationHandoverService.FindMobile(data, new[] { "phone" }));
            Assert.Null(ApplicationHandoverService.FindMobile("not json", new[] { "mobile" }));
        }

        [Fact]
        public void Only_the_last_four_digits_are_shown() =>
            Assert.Equal("******3210", ApplicationHandoverService.Mask("9876543210"));
    }
}
