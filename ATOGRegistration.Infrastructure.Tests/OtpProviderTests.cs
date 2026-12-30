using ATOGRegistration.Infrastructure.Services.Workflow.Otp;
using ATOGRegistration.Workflow.Interfaces.Adapters;
using Xunit;

namespace ATOGRegistration.Infrastructure.Tests
{
    /// <summary>The SMS provider fills the gateway's request from Otp:Sms; mobiles and addresses are masked.</summary>
    public class OtpProviderTests
    {
        private static readonly Dictionary<string, string> Values = new(StringComparer.OrdinalIgnoreCase)
        {
            ["mobile"] = "9876543210",
            ["message"] = "123456 is your OTP & valid 5 min",
            ["code"] = "123456",
            ["minutes"] = "5",
            ["templateId"] = "1107",
            ["senderId"] = "SKMGOV"
        };

        [Fact]
        public void Url_values_are_escaped_and_body_values_are_not()
        {
            Assert.Equal("https://sms.example/send?to=9876543210&text=123456%20is%20your%20OTP%20%26%20valid%205%20min&tid=1107",
                SmsOtpProvider.Fill("https://sms.example/send?to={mobile}&text={message}&tid={templateId}", Values, escape: true));
            Assert.Equal("{\"to\":\"9876543210\",\"otp\":\"123456\"}",
                SmsOtpProvider.Fill("{\"to\":\"{Mobile}\",\"otp\":\"{code}\"}", Values, escape: false));
        }

        [Theory]
        [InlineData("+91 98765-43210", "9876543210")]
        [InlineData("919876543210", "9876543210")]
        [InlineData("09876543210", "9876543210")]
        [InlineData("12345", null)]
        [InlineData(null, null)]
        public void Mobiles_are_ten_digits(string? phone, string? digits) =>
            Assert.Equal(digits, SmsOtpProvider.Digits(phone));

        [Fact]
        public void An_smsc_url_is_filled_from_the_settings_with_the_dlt_text_word_for_word()
        {
            const string dlt = "Dear User, {code} is your OTP to approve application {number}. Valid for {minutes} minutes. -Govt of Sikkim";
            var message = new WorkflowOtpMessage
            {
                Code = "482913", ValidMinutes = 5, ActionLabel = "Approve", SubjectId = "s1", SubjectNumber = "EC-2026-7",
                Text = "482913 is your OTP to Approve application EC-2026-7. It is valid for 5 minutes. Do not share it.", IsDefaultText = true
            };
            var text = SmsOtpProvider.Text(message, dlt);
            Assert.Equal("Dear User, 482913 is your OTP to approve application EC-2026-7. Valid for 5 minutes. -Govt of Sikkim", text);

            var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["mobile"] = "919876543210", ["message"] = text, ["apiKey"] = "K3Y", ["senderId"] = "SIKGOV"
            };
            Assert.Equal("http://smsc.co.in/api/mt/SendSMS?APIKey=K3Y&senderid=SIKGOV&channel=2&DCS=0&flashsms=0&number=919876543210&text="
                + Uri.EscapeDataString(text) + "&route=1",
                SmsOtpProvider.Fill("http://smsc.co.in/api/mt/SendSMS?APIKey={apiKey}&senderid={senderId}&channel=2&DCS=0&flashsms=0&number={mobile}&text={message}&route=1", values, escape: true));

            // A button with its own text keeps it
            Assert.Equal("Own text", SmsOtpProvider.Text(new WorkflowOtpMessage { Text = "Own text", IsDefaultText = false }, dlt));
        }

        [Theory]
        [InlineData("{\"ErrorCode\":\"000\",\"ErrorMessage\":\"Done\"}", true)]
        [InlineData("{\"ErrorCode\":\"013\",\"ErrorMessage\":\"Invalid template\"}", false)]
        [InlineData("not json", false)]
        public void A_json_answer_can_say_whether_it_was_sent(string body, bool sent) =>
            Assert.Equal(sent, SmsOtpProvider.Accepted(body, new SmsGatewayOptions { SuccessField = "ErrorCode", SuccessValue = "000" }));

        [Fact]
        public void Where_the_code_went_is_masked()
        {
            Assert.Equal("******3210", OtpChannels.MaskMobile("9876543210"));
            Assert.Equal("t*****@sikkim.gov.in", OtpChannels.MaskEmail("tashinamgyal@sikkim.gov.in"));
        }
    }
}
