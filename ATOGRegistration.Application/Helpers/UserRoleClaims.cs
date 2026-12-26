using System.Security.Claims;

namespace ATOGRegistration.Application.Helpers
{
    /// <summary>Reads the role names of the signed-in user from the token or cookie claims.</summary>
    public static class UserRoleClaims
    {
        public static List<string> GetRoles(ClaimsPrincipal? user)
        {
            if (user == null) return new List<string>();

            var roleClaimType = (user.Identity as ClaimsIdentity)?.RoleClaimType ?? ClaimTypes.Role;

            return user.Claims
                .Where(c => c.Type == roleClaimType || c.Type == ClaimTypes.Role || c.Type == "role")
                .Select(c => c.Value)
                .Where(v => !string.IsNullOrWhiteSpace(v))
                .Select(v => v.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
        }
    }
}