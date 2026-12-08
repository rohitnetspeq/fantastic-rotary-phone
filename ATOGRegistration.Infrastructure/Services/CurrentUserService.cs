using Microsoft.AspNetCore.Http;
using ATOGRegistration.Application.Interfaces;
using System.Security.Claims;

namespace ATOGRegistration.Infrastructure.Services
{
    public class CurrentUserService : ICurrentUserService
    {
        private readonly IHttpContextAccessor _httpContextAccessor;

        public CurrentUserService(IHttpContextAccessor httpContextAccessor)
        {
            _httpContextAccessor = httpContextAccessor;
        }

        public string? UserID =>
            _httpContextAccessor.HttpContext?
                .User?
                .FindFirst(ClaimTypes.NameIdentifier)?
                .Value;

        public string? Role =>
            _httpContextAccessor.HttpContext?
                .User?
                .FindFirst(ClaimTypes.Role)?
                .Value;

        /// <summary>Every role of the signed-in user (Role is the first one only).</summary>
        public IReadOnlyList<string> Roles =>
            _httpContextAccessor.HttpContext?.User?.FindAll(ClaimTypes.Role).Select(c => c.Value).ToList()
            ?? (IReadOnlyList<string>)Array.Empty<string>();
    }
}
