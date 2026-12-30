using ATOGRegistration.Application.DTOs;
using ATOGRegistration.Shared.Models;
using System.Security.Claims;

namespace ATOGRegistration.Application.Interfaces
{
    /// <summary>
    /// The single sign-on (Sikkim GO, section "Sso"): the Web app signs people in there (OpenID Connect) and calls this API
    /// with the access token Sikkim GO gave it. Sikkim GO is the only source of people, profiles and roles.
    /// </summary>
    public interface ISsoSessionService
    {
        /// <summary>The single sign-on's name for messages, e.g. "Sikkim GO".</summary>
        string ProviderName { get; }

        /// <summary>
        /// Right after a sign-in, with the identity the API built from Sikkim GO's token: refreshes the person in the
        /// workflow directory (staff), refuses a person blocked there, and answers with the profile and roles.
        /// No account is looked up, linked or created.
        /// </summary>
        Task<Result<SsoSessionDto>> StartSessionAsync(ClaimsPrincipal user, CancellationToken cancellationToken = default);
    }
}
