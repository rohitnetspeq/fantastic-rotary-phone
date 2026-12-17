using System.Security.Claims;

namespace ATOGRegistration.Application.Helpers
{
    /// <summary>
    /// The claim names Sikkim GO (IdentityServer4) issues, used as they are by the API's identity and the Web's cookie.
    /// Sikkim GO owns the people and their roles; this application never keeps accounts of its own.
    /// </summary>
    public static class SsoClaims
    {
        public const string Subject = "sub";
        public const string Name = "name";
        public const string PreferredUsername = "preferred_username";
        public const string Email = "email";
        public const string PhoneNumber = "phone_number";
        public const string Role = "role";
        public const string SessionId = "sid";
        public const string Issuer = "iss";

        /// <summary>A VLE's CSC id (CSC Digital Seva), issued by Sikkim GO to people signed in through CSC Connect.</summary>
        public const string CscId = "csc_id";

        /// <summary>The person's id here: Sikkim GO's sub (ClaimTypes.NameIdentifier carries the same value).</summary>
        public static string? UserId(ClaimsPrincipal? user) =>
            user?.FindFirst(Subject)?.Value ?? user?.FindFirst(ClaimTypes.NameIdentifier)?.Value;

        /// <summary>The value of a claim, null when absent or blank.</summary>
        public static string? Value(ClaimsPrincipal? user, string type) =>
            user?.FindFirst(type)?.Value is { } value && !string.IsNullOrWhiteSpace(value) ? value.Trim() : null;
    }
}
