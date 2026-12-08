namespace ATOGRegistration.Infrastructure.Permissions
{
    public interface IEndpointPolicyRegistry
    {
        void SetMappings(IDictionary<string, string> mappings);
        string? GetPolicyForEndpoint(string routePath);
    }

    public class EndpointPolicyRegistry : IEndpointPolicyRegistry
    {
        // Key: "ControllerName.ActionName" -> Value: "DatabasePolicyName"
        private IDictionary<string, string> _mappings = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        public void SetMappings(IDictionary<string, string> mappings)
        {
            _mappings = new Dictionary<string, string>(mappings, StringComparer.OrdinalIgnoreCase);
        }

        public string? GetPolicyForEndpoint(string routePath)
        {
            return _mappings.TryGetValue(routePath, out var policy) ? policy : null;
        }
    }
}
