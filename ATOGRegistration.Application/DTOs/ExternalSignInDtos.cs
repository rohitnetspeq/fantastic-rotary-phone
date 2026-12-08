namespace ATOGRegistration.Application.DTOs
{
    /// <summary>A sign-in provider shown on the login page (e.g. the state's single sign-on).</summary>
    public class ExternalProviderDto
    {
        public string Code { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
    }

    /// <summary>How people sign in here, for the login page.</summary>
    public class SignInOptionsDto
    {
        public bool PasswordSignIn { get; set; } = true;
    }

    /// <summary>Who the single sign-on says signed in (its validated access token and user info).</summary>
    public class ExternalIdentityDto
    {
        public string Provider { get; set; } = string.Empty;
        public string ProviderName { get; set; } = string.Empty;

        /// <summary>The provider's stable id of the person (sub).</summary>
        public string Subject { get; set; } = string.Empty;

        public string? Name { get; set; }
        public string? Email { get; set; }
        public string? Phone { get; set; }

        /// <summary>Create an account (with this role) for a person without a role of this application (e.g. a citizen).</summary>
        public bool CreateUser { get; set; }
        public string? NewUserRole { get; set; }

        /// <summary>
        /// The provider's directory says the person holds a role of this application (staff); their roles come from the
        /// synced directory, so an account without a role of its own is created for them.
        /// </summary>
        public bool DirectoryUser { get; set; }

        /// <summary>
        /// The roles taken from the provider's claims (configured names), those the person's claims hold now, and whether
        /// the claims could be read at all (if not, the account's roles are left as they are).
        /// </summary>
        public List<string> ClaimRoles { get; set; } = new();
        public List<string> GrantedClaimRoles { get; set; } = new();
        public bool ClaimRolesKnown { get; set; }

        /// <summary>A new account takes the provider's id (sub) as its own, so the synced directory and the account share one id.</summary>
        public bool SubjectAsUserId { get; set; }
    }
}
