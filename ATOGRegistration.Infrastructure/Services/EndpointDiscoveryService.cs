using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using ATOGRegistration.Infrastructure.Permissions;
using ATOGRegistration.Shared.Attributes;
using System.Reflection;

namespace ATOGRegistration.Infrastructure.Services
{
    public class EndpointDiscoveryService
    {
        private readonly EndpointDataSource _endpointDataSource;
        private readonly IConfiguration _configuration;

        public EndpointDiscoveryService(EndpointDataSource endpointDataSource, IConfiguration configuration)
        {
            _endpointDataSource = endpointDataSource;
            _configuration = configuration;
        }

        public List<DiscoveredEndpoint> GetAllEndpoints()
        {
            var endpoints = new List<DiscoveredEndpoint>();

            var ignoredControllers = _configuration
                .GetSection("PermissionSettings:IgnoreControllers")
                .Get<string[]>() ?? Array.Empty<string>();

            foreach (var endpoint in _endpointDataSource.Endpoints)
            {
                if (endpoint.Metadata.GetMetadata<ControllerActionDescriptor>()
                    is not ControllerActionDescriptor descriptor)
                {
                    continue;
                }

                if (endpoint.Metadata.GetMetadata<Microsoft.AspNetCore.Authorization.IAllowAnonymous>() != null)
                {
                    continue;
                }

                var areaName = descriptor.RouteValues.ContainsKey("area")
                    ? descriptor.RouteValues["area"]
                    : string.Empty;

                var controllerName = descriptor.ControllerName;
                var actionName = descriptor.ActionName;

                var platformKey = PlatformPermissionKeys.For(controllerName, actionName);
                var defaultPermission = platformKey
                    ?? WorkflowPermissionKeys.For(controllerName, actionName)
                    ?? PaymentPermissionKeys.For(controllerName, actionName)
                    ?? LicensingPermissionKeys.For(controllerName, actionName)
                    ?? MasterPermissionKeys.For(controllerName, actionName)
                    ?? $"{controllerName}.{actionName}";

                if (!string.IsNullOrEmpty(areaName))
                {
                    defaultPermission = $"{areaName}.{controllerName}.{actionName}";
                }

                var routePattern = (endpoint as RouteEndpoint)?
                    .RoutePattern.RawText ?? string.Empty;

                // Read PermissionDisplayAttribute from the action method
                var displayAttribute = descriptor.MethodInfo
                    .GetCustomAttribute<PermissionDisplayAttribute>();

                // Use attribute display name, or action name if attribute is missing
                var displayName = !string.IsNullOrWhiteSpace(displayAttribute?.DisplayName)
                    ? displayAttribute.DisplayName
                    : actionName;

                bool ignoredCheck = ignoredControllers.Contains(
                    controllerName,
                    StringComparer.OrdinalIgnoreCase);

                // The ATOGRegistration's configuration screens are listed (their key in the matrix) even in an ignored controller
                if (!ignoredCheck || platformKey != null)
                {
                    endpoints.Add(new DiscoveredEndpoint
                    {
                        Area = areaName,
                        Controller = controllerName,
                        Action = actionName,
                        DefaultPermissionKey = defaultPermission,
                        RoutePattern = routePattern,
                        HttpMethod = endpoint.Metadata
                            .GetMetadata<IHttpMethodMetadata>()?
                            .HttpMethods.FirstOrDefault() ?? "ALL",

                        // Newly added property
                        DisplayName = displayName
                    });
                }
            }

            return endpoints;
        }
    }
    public class DiscoveredEndpoint
    {
        public string? Area { get; set; }
        public string Controller { get; set; } = string.Empty;
        public string Action { get; set; } = string.Empty;
        public string DefaultPermissionKey { get; set; } = string.Empty;
        public string RoutePattern { get; set; } = string.Empty;
        public string HttpMethod { get; set; } = string.Empty;
        // Newly added
        public string DisplayName { get; set; } = string.Empty;
    }
}
