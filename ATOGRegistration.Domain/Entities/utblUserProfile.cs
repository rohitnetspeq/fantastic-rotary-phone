namespace ATOGRegistration.Domain.Entities
{
    /// <summary>
    /// What Sikkim GO said about a person at their last sign-in, so lists, exports, payments and SMS can show their name
    /// and reach them when they are not signed in. Not an account: no password, role or login. Sikkim GO stays the only
    /// source of identity; this row is overwritten at every sign-in. Form answers (an applicant's details) stay on the
    /// applications.
    /// </summary>
    public class utblUserProfile
    {
        /// <summary>Sikkim GO's sub: the id every record here uses for the person.</summary>
        public string UserId { get; set; } = string.Empty;

        /// <summary>The name to show (Sikkim GO's name claim).</summary>
        public string Name { get; set; } = string.Empty;

        /// <summary>preferred_username when Sikkim GO issues one.</summary>
        public string? UserName { get; set; }

        public string? Email { get; set; }
        public string? PhoneNumber { get; set; }

        public DateTime CreatedOn { get; set; } = DateTime.UtcNow;
        public DateTime? LastSignInOn { get; set; }
    }
}
