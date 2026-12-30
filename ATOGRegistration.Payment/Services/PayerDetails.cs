using ATOGRegistration.Payment.Models.Dtos;
using ATOGRegistration.Payment.Models.Entities;
using ATOGRegistration.Payment.Services.Gateways;
using System.Text.RegularExpressions;

namespace ATOGRegistration.Payment.Services
{
    /// <summary>
    /// The payer's name, email and mobile sent to the gateway: the application form's answers (the questions set for the
    /// application type), else the payer's profile, else the gateway account's defaults. Answers that are not a valid
    /// email / mobile are passed over.
    /// </summary>
    public static class PayerDetails
    {
        private static readonly Regex Email = new(@"^[^@\s]+@[^@\s]+\.[^@\s]+$", RegexOptions.Compiled);

        public static bool IsEmail(string? value) => !string.IsNullOrWhiteSpace(value) && value.Trim().Length <= 200 && Email.IsMatch(value.Trim());

        /// <summary>A mobile number as digits (10-15, a leading 91 dropped), or null.</summary>
        public static string? Phone(string? value) => GatewayHelpers.Digits(value);

        /// <summary>A name for public pages: the first two letters of each word, e.g. "Ra•••• Sh••••".</summary>
        public static string Mask(string? name) =>
            string.Join(" ", (name ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries)
                .Select(w => w.Length <= 2 ? w : w[..2] + new string('•', w.Length - 2)));

        public static PaymentPayer Resolve(PaymentPayer profile, utblPayServiceSettings? settings, string? dataJson, utblPayMerchant? merchant)
        {
            var data = settings == null ? null : FeeValues.FromJson(dataJson);
            string? Answer(string? path) =>
                data == null || string.IsNullOrWhiteSpace(path) ? null
                : FeeValues.Text(new FeeScope { Data = data }.ResolveField(path.Trim().Split('.', StringSplitOptions.RemoveEmptyEntries))).Trim() is { Length: > 0 } text ? text
                : null;

            var name = Answer(settings?.PayerNameField);
            var email = new[] { Answer(settings?.PayerEmailField), profile.Email, merchant?.DefaultEmail }.FirstOrDefault(IsEmail);
            var phone = new[] { Answer(settings?.PayerPhoneField), profile.Phone, merchant?.DefaultPhone }.FirstOrDefault(p => Phone(p) != null);

            return new PaymentPayer
            {
                UserId = profile.UserId,
                Name = string.IsNullOrWhiteSpace(name) ? profile.Name : name.Length > 150 ? name[..150] : name,
                Email = email?.Trim(),
                Phone = phone == null ? null : Phone(phone)
            };
        }
    }
}
