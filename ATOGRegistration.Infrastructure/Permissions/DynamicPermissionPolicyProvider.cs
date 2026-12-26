using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;

namespace ATOGRegistration.Infrastructure.Permissions
{
    public class DynamicPermissionPolicyProvider : DefaultAuthorizationPolicyProvider
    {
        public DynamicPermissionPolicyProvider(IOptions<AuthorizationOptions> options)
            : base(options)
        {
        }

        public override async Task<AuthorizationPolicy?> GetPolicyAsync(string policyName)
        {
            // Check if the policy already exists in the default system fallback
            var policy = await base.GetPolicyAsync(policyName);
            if (policy != null)
            {
                return policy;
            }

            // Dynamically create the policy on-the-fly and bind it to a requirement
            // The framework naturally caches this result after the first hit
            var policyBuilder = new AuthorizationPolicyBuilder();
            policyBuilder.AddRequirements(new PermissionRequirement(policyName));

            return policyBuilder.Build();
        }
    }
}
