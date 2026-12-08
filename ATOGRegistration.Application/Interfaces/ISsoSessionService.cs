using ATOGRegistration.Application.DTOs;
using ATOGRegistration.Shared.Models;
using System.Security.Claims;

namespace ATOGRegistration.Application.Interfaces
{
    /// <summary>
    /// The single sign-on (Sikkim GO, section "Sso"): the Web app signs people in there (OpenID Connect) and calls this API
    /// with the access token Sikkim GO gave it.
    /// </summary>
    public interface ISsoSessionService
    {
        /// <summary>Sikkim GO is set up (authority and the client ids whose access tokens are accepted).</summary>
        bool IsConfigured { get; }

        /// <summary>Username/password sign-in is allowed (off when every account comes from the single sign-on).</summary>
        bool PasswordSignIn { get; }

        /// <summary>The single sign-on's name for messages, e.g. "Sikkim GO".</summary>
        string ProviderName { get; }

        /// <summary>
        /// Right after a sign-in: refreshes the person from the directory, makes their account when they may have one,
        /// and answers with their name and roles here.
        /// </summary>
        Task<Result<TokenDto>> StartSessionAsync(ClaimsPrincipal token, string accessToken, CancellationToken cancellationToken = default);
    }
}
