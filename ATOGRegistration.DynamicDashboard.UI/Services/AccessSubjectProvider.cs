using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ATOGRegistration.DynamicDashboard.Contracts.Response;
using ATOGRegistration.DynamicDashboard.Contracts.ViewModels;
using ATOGRegistration.DynamicDashboard.UI.Configurations;
using ATOGRegistration.DynamicDashboard.UI.Services.Abstractions;
using ATOGRegistration.Http.Abstractions;

namespace ATOGRegistration.DynamicDashboard.UI.Services
{
    internal class AccessSubjectProvider : IAccessSubjectProvider
    {
        private readonly IHttpService _httpService;
        private readonly DynamicDashboardUIOptions _options;
        private readonly ILogger<AccessSubjectProvider> _logger;

        public AccessSubjectProvider(IHttpService httpService, IOptions<DynamicDashboardUIOptions> options, ILogger<AccessSubjectProvider> logger)
        {
            _httpService = httpService;
            _options = options.Value;
            _logger = logger;
        }

        public async Task<List<string>> GetRolesAsync(CancellationToken cancellationToken = default)
        {
            var roleOptions = _options.Roles;

            // No API configured: use static roles.
            if (string.IsNullOrWhiteSpace(roleOptions.ApiPath))
                return roleOptions.Static;

            try
            {
                ValidateApiPath(roleOptions.ApiPath, "Roles");

                var response = await _httpService.GetAsync<ApiResponseDto<IEnumerable<RoleViewModel>>>(roleOptions.ApiPath, cancellationToken);

                if (response?.Success == true)
                {
                    return response.Data?
                        .Where(role => !string.IsNullOrWhiteSpace(role.Name))
                        .Select(role => role.Name.Trim())
                        .Distinct(StringComparer.OrdinalIgnoreCase)
                        .ToList()
                        ?? roleOptions.Static;
                }

                _logger.LogWarning(
                    "Unable to retrieve roles from {ApiPath}. " +
                    "Falling back to static roles. Message: {Message}",
                    roleOptions.ApiPath,
                    response?.Message);
            }
            catch (OperationCanceledException)
                when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "Error retrieving roles from {ApiPath}. " +
                    "Falling back to static roles.",
                    roleOptions.ApiPath);
            }

            return roleOptions.Static;
        }

        public async Task<List<UserLookupViewModel>> GetUsersAsync(CancellationToken cancellationToken = default)
        {
            var apiPath = _options.Users.ApiPath;

            if (string.IsNullOrWhiteSpace(apiPath))
                return [];

            try
            {
                ValidateApiPath(apiPath, "Users");

                var response = await _httpService.GetAsync<
                    ApiResponseDto<IEnumerable<UserLookupViewModel>>>(
                        apiPath,
                        cancellationToken);

                if (response?.Success == true)
                {
                    return response.Data?
                        .Where(user => !string.IsNullOrWhiteSpace(user.UserId))
                        .GroupBy(
                            user => user.UserId.Trim(),
                            StringComparer.OrdinalIgnoreCase)
                        .Select(group => group.First())
                        .ToList()
                        ?? [];
                }

                _logger.LogWarning(
                    "Unable to retrieve users from {ApiPath}. " +
                    "Returning an empty user list. Message: {Message}",
                    apiPath,
                    response?.Message);
            }
            catch (OperationCanceledException)
                when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "Error retrieving users from {ApiPath}. " +
                    "Returning an empty user list.",
                    apiPath);
            }

            return [];
        }

        private static void ValidateApiPath(string apiPath, string subjectType)
        {
            if (!apiPath.StartsWith("/api/", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException(
                    $"DynamicDashboard {subjectType}:ApiPath must start with '/api/'.");
            }
        }

    }
}
