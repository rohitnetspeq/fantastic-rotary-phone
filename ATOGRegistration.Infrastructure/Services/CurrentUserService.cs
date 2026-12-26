using Microsoft.AspNetCore.Http;
using ATOGRegistration.Application.Helpers;
using ATOGRegistration.Application.Interfaces;

namespace ATOGRegistration.Infrastructure.Services
{
    public class CurrentUserService : ICurrentUserService
    {
        private readonly IHttpContextAccessor _httpContextAccessor;

        public CurrentUserService(IHttpContextAccessor httpContextAccessor)
        {
            _httpContextAccessor = httpContextAccessor;
        }

        /// <summary>Sikkim GO's sub of the signed-in person.</summary>
        public string? UserID => SsoClaims.UserId(_httpContextAccessor.HttpContext?.User);

        /// <summary>The first role of the signed-in person.</summary>
        public string? Role => Roles.FirstOrDefault();

        /// <summary>Every role of the signed-in person, as Sikkim GO's claims give them (Role is the first one only).</summary>
        public IReadOnlyList<string> Roles => UserRoleClaims.GetRoles(_httpContextAccessor.HttpContext?.User);

        /// <summary>The signed-in VLE's CSC id, from Sikkim GO's user info (csc_id).</summary>
        public string? CscId => SsoClaims.Value(_httpContextAccessor.HttpContext?.User, SsoClaims.CscId);
    }
}
