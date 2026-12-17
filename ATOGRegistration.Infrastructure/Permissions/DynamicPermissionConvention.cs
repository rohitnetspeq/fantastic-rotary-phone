using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.ApplicationModels;
using Microsoft.AspNetCore.Mvc.Authorization;
using Microsoft.Extensions.Configuration;

namespace ATOGRegistration.Infrastructure.Permissions
{
    public class DynamicPermissionConvention : IActionModelConvention
    {
        private readonly IEndpointPolicyRegistry _policyRegistry;
        private readonly IConfiguration _configuration;

        public DynamicPermissionConvention(IEndpointPolicyRegistry policyRegistry, IConfiguration configuration)
        {
            _policyRegistry = policyRegistry;
            _configuration = configuration;
        }

        public void Apply(ActionModel action)
        {
            // 1. Skip endpoints explicitly marked [AllowAnonymous]
            if (action.Filters.Any(f => f is AllowAnonymousFilter) ||
                action.Attributes.Any(a => a is AllowAnonymousAttribute) ||
                action.Controller.Attributes.Any(a => a is AllowAnonymousAttribute))
            {
                return;
            }

            string controllerName = action.Controller.ControllerName;
            string actionName = action.ActionName;

            // Check if the controller is ignored in permission settings
            string[] ignoredControllers = _configuration.GetSection("PermissionSettings:IgnoreControllers").Get<string[]>() ?? Array.Empty<string>();

            // The ATOGRegistration's configuration screens always keep their key, even in an ignored controller
            string? platformKey = PlatformPermissionKeys.For(controllerName, actionName);

            bool ignoredCheck = ignoredControllers.Contains(controllerName, StringComparer.OrdinalIgnoreCase);
            if (!ignoredCheck || platformKey != null)
            {
                string routePattern = action.GetFullRoutePattern();

                // 2. Fetch the assigned policy from the database mappings
                string? dbPolicyName = _policyRegistry.GetPolicyForEndpoint(routePattern);

                // Fallback: If no policy mapped in DB, default to "Controller.Action" or skip
                string policyToApply = dbPolicyName
                    ?? platformKey
                    ?? WorkflowPermissionKeys.For(controllerName, actionName)
                    ?? PaymentPermissionKeys.For(controllerName, actionName)
                    ?? LicensingPermissionKeys.For(controllerName, actionName)
                    ?? MasterPermissionKeys.For(controllerName, actionName)
                    ?? $"{controllerName}.{actionName}";

                // 3. Attach the AuthorizeFilter dynamically with the resolved policy
                action.Filters.Add(new AuthorizeFilter(policyToApply));
            }
        }
    }

    public static class ActionModelExtensions
    {
        public static string GetFullRoutePattern(this ActionModel action)
        {
            // 1. Extract Area (if present)
            var areaName = action.Controller.RouteValues.ContainsKey("area") ? action.Controller.RouteValues["area"] : string.Empty;

            // 2. Extract Controller-level route attribute (e.g., "api/[area]/[controller]" or "api/exams")
            var controllerRoute = action.Controller.Selectors
                .FirstOrDefault(s => s.AttributeRouteModel != null)?.AttributeRouteModel?.Template ?? "";

            // 3. Extract Action-level route attribute (e.g., "{id}/approve")
            var actionSelector = action.Selectors.FirstOrDefault();
            var actionRoute = actionSelector?.AttributeRouteModel?.Template ?? "";

            // 4. Combine Controller and Action templates safely
            string combinedRoute;
            if (string.IsNullOrEmpty(controllerRoute))
            {
                combinedRoute = actionRoute;
            }
            else if (string.IsNullOrEmpty(actionRoute))
            {
                combinedRoute = controllerRoute;
            }
            else
            {
                // If actionRoute starts with '/' or '~/', it overrides the controller route
                if (actionRoute.StartsWith('/') || actionRoute.StartsWith("~/", StringComparison.Ordinal))
                {
                    combinedRoute = actionRoute.TrimStart('~');
                }
                else
                {
                    combinedRoute = $"{controllerRoute.TrimEnd('/')}/{actionRoute.TrimStart('/')}";
                }
            }

            // 5. If Area exists and isn't already included in controller template, prepend default format
            if (!string.IsNullOrEmpty(areaName) &&
                !combinedRoute.Contains("[area]", StringComparison.OrdinalIgnoreCase) &&
                !combinedRoute.StartsWith(areaName, StringComparison.OrdinalIgnoreCase))
            {
                combinedRoute = $"{areaName}/{combinedRoute.TrimStart('/')}";
            }

            // 6. Replace route tokens with actual values
            combinedRoute = combinedRoute
                .Replace("[area]", areaName ?? string.Empty, StringComparison.OrdinalIgnoreCase)
                .Replace("[controller]", action.Controller.ControllerName, StringComparison.OrdinalIgnoreCase)
                .Replace("[action]", action.ActionName, StringComparison.OrdinalIgnoreCase);

            // Clean up duplicate slashes and ensure a single leading slash
            combinedRoute = "/" + string.Join('/', combinedRoute.Split('/', StringSplitOptions.RemoveEmptyEntries));

            return combinedRoute.ToLowerInvariant();
        }
    }
}
