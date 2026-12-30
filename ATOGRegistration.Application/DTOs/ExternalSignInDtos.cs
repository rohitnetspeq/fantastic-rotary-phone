namespace ATOGRegistration.Application.DTOs
{
    /// <summary>
    /// The person Sikkim GO signed in, as the API sees them (POST api/account/sso-session): the profile and the roles of
    /// this application, all from Sikkim GO. Not a token: the Web keeps using Sikkim GO's own tokens.
    /// </summary>
    public class SsoSessionDto
    {
        /// <summary>Sikkim GO's sub: the person's id everywhere in this application.</summary>
        public string UserId { get; set; } = string.Empty;

        /// <summary>preferred_username when issued, else the name, e-mail or sub.</summary>
        public string UserName { get; set; } = string.Empty;

        /// <summary>The name to show (name claim), else <see cref="UserName"/>.</summary>
        public string ProfileName { get; set; } = string.Empty;

        public string? Email { get; set; }
        public string? PhoneNumber { get; set; }

        /// <summary>A VLE's CSC id (csc_id), null for everyone else.</summary>
        public string? CscId { get; set; }
        public string[] Roles { get; set; } = Array.Empty<string>();
    }
}
