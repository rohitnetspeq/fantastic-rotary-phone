using ATOGRegistration.Payment.Models.Dtos;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace ATOGRegistration.Payment.Services.Gateways
{
    internal static class GatewayHelpers
    {
        public const string HttpClientName = "ATOGRegistration.Payment";

        public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

        private static readonly TimeZoneInfo India = FindIndia();

        /// <summary>Two decimals with a dot, e.g. 1250.00.</summary>
        public static string Amount(decimal amount) => amount.ToString("0.00", CultureInfo.InvariantCulture);

        public static decimal? ParseAmount(string? value) =>
            decimal.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture, out var amount) ? amount : null;

        public static string Sha512Hex(string value) =>
            Convert.ToHexString(SHA512.HashData(Encoding.UTF8.GetBytes(value))).ToLowerInvariant();

        public static string HmacSha256Hex(string key, string value) =>
            Convert.ToHexString(HMACSHA256.HashData(Encoding.UTF8.GetBytes(key), Encoding.UTF8.GetBytes(value))).ToLowerInvariant();

        /// <summary>Constant-time comparison of two hex/base64 strings.</summary>
        public static bool SameText(string? a, string? b) =>
            a != null && b != null && CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(a), Encoding.ASCII.GetBytes(b));

        public static DateTimeOffset IndiaNow() => TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, India);

        /// <summary>Keeps only the characters a gateway field accepts, trimmed to a length; falls back when nothing is left.</summary>
        public static string Clean(string? value, Func<char, bool> allowed, int maxLength, string fallback)
        {
            var cleaned = new string((value ?? string.Empty).Where(allowed).ToArray()).Trim();
            if (cleaned.Length > maxLength)
                cleaned = cleaned[..maxLength].Trim();
            return cleaned.Length == 0 ? fallback : cleaned;
        }

        public static string? Digits(string? phone)
        {
            var digits = new string((phone ?? string.Empty).Where(char.IsDigit).ToArray());
            if (digits.Length > 10 && digits.StartsWith("91"))
                digits = digits[^10..];
            return digits.Length is >= 10 and <= 15 ? digits : null;
        }

        public static async Task<(int Status, string Body)> SendAsync(IHttpClientFactory factory, HttpRequestMessage request, CancellationToken cancellationToken)
        {
            try
            {
                using var response = await factory.CreateClient(HttpClientName).SendAsync(request, cancellationToken);
                return ((int)response.StatusCode, await response.Content.ReadAsStringAsync(cancellationToken));
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
            {
                throw new PaymentException(PaymentErrorCode.Gateway, "The payment gateway could not be reached. Please try again.", ex);
            }
        }

        public static JsonElement? ParseJson(string body)
        {
            try
            {
                using var document = JsonDocument.Parse(body);
                return document.RootElement.Clone();
            }
            catch (JsonException)
            {
                return null;
            }
        }

        public static string? Text(this JsonElement element, string name) =>
            element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value)
                ? value.ValueKind switch
                {
                    JsonValueKind.String => value.GetString(),
                    JsonValueKind.Number or JsonValueKind.True or JsonValueKind.False => value.GetRawText(),
                    _ => null
                }
                : null;

        public static JsonElement? Child(this JsonElement element, string name) =>
            element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) && value.ValueKind != JsonValueKind.Null
                ? value
                : null;

        private static TimeZoneInfo FindIndia()
        {
            foreach (var id in new[] { "Asia/Kolkata", "India Standard Time" })
            {
                try
                {
                    return TimeZoneInfo.FindSystemTimeZoneById(id);
                }
                catch (TimeZoneNotFoundException)
                {
                }
            }
            return TimeZoneInfo.CreateCustomTimeZone("IST", TimeSpan.FromHours(5.5), "IST", "IST");
        }
    }
}
