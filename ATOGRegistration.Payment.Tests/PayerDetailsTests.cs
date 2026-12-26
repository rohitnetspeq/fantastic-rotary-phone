using ATOGRegistration.Payment.Models.Dtos;
using ATOGRegistration.Payment.Models.Entities;
using ATOGRegistration.Payment.Services;
using Xunit;

namespace ATOGRegistration.Payment.Tests
{
    public class PayerDetailsTests
    {
        private static readonly utblPayServiceSettings Fields = new()
        {
            ServiceCode = "S", PayerNameField = "data.applicantName", PayerEmailField = "data.email", PayerPhoneField = "data.contact.mobile"
        };

        private static readonly utblPayMerchant Account = new() { DefaultEmail = "office@dept.gov.in", DefaultPhone = "+91 98000 00000" };

        [Fact]
        public void The_form_answers_come_first()
        {
            var payer = PayerDetails.Resolve(new PaymentPayer { UserId = "u1", Name = "user1", Email = "me@x.in", Phone = "9111111111" }, Fields,
                """{ "applicantName": "Tashi Bhutia", "email": "tashi@mail.com", "contact": { "mobile": "98321-12345" } }""", Account);

            Assert.Equal(("Tashi Bhutia", "tashi@mail.com", "9832112345"), (payer.Name, payer.Email, payer.Phone));
        }

        [Fact]
        public void Unanswered_or_invalid_answers_fall_back_to_the_profile_then_the_account()
        {
            var fromProfile = PayerDetails.Resolve(new PaymentPayer { UserId = "u1", Name = "user1", Email = "me@x.in", Phone = "9111111111" }, Fields,
                """{ "email": "not an email", "contact": { "mobile": "123" } }""", Account);
            Assert.Equal(("user1", "me@x.in", "9111111111"), (fromProfile.Name, fromProfile.Email, fromProfile.Phone));

            var fromAccount = PayerDetails.Resolve(new PaymentPayer { UserId = "u1", Name = "user1" }, null, null, Account);
            Assert.Equal(("office@dept.gov.in", "9800000000"), (fromAccount.Email, fromAccount.Phone));

            var none = PayerDetails.Resolve(new PaymentPayer { UserId = "u1", Name = "user1" }, null, null, null);
            Assert.Equal(((string?)null, (string?)null), (none.Email, none.Phone));
        }
    }
}
