using Microsoft.AspNetCore.Http;
using ATOGRegistration.DynamicDashboard.Services.Interfaces;
using System.Security.Claims;

namespace ATOGRegistration.DynamicDashboard.Services
{
    internal class HttpContextCurrentUserContext : ICurrentUserContext
    {
        private readonly IHttpContextAccessor _httpContextAccessor;

        public HttpContextCurrentUserContext(
            IHttpContextAccessor httpContextAccessor)
        {
            _httpContextAccessor = httpContextAccessor;
        }

        private ClaimsPrincipal? User => _httpContextAccessor.HttpContext?.User;

        public bool IsAuthenticated => User?.Identity?.IsAuthenticated == true;

        public string UserID =>
            User?.FindFirstValue(ClaimTypes.NameIdentifier)
            ?? throw new InvalidOperationException(
                "Authenticated user ID claim is missing.");

        public IReadOnlyCollection<string> Roles =>
            User?.FindAll(ClaimTypes.Role)
                .Select(x => x.Value)
                .Distinct()
                .ToArray()
            ?? [];
    }
}
