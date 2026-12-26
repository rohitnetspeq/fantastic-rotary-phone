using Microsoft.Extensions.Caching.Memory;
using ATOGRegistration.Http.Abstractions;
using ATOGRegistration.Shared.Models;
using System.Security.Claims;

namespace ATOGRegistration.Web.Services.Permission
{
    public class UserPermissions : IUserPermissions
    {
        private const string SuperAdminRole = ATOGRegistration.Application.Helpers.AppRoles.SuperAdmin;

        // Short on purpose: the web app and the API are separate processes, so the API's own
        // cache invalidation does not reach this cache. Changes show up within this time.
        private static readonly TimeSpan CacheDuration = TimeSpan.FromSeconds(30);

        private readonly IHttpService _httpService;
        private readonly IHttpContextAccessor _httpContextAccessor;
        private readonly IMemoryCache _memoryCache;

        // Scoped service = one instance per request, so this is a per-request cache
        private HashSet<string>? _requestKeys;

        public UserPermissions(IHttpService httpService, IHttpContextAccessor httpContextAccessor, IMemoryCache memoryCache)
        {
            _httpService = httpService;
            _httpContextAccessor = httpContextAccessor;
            _memoryCache = memoryCache;
        }

        private ClaimsPrincipal? CurrentUser => _httpContextAccessor.HttpContext?.User;

        public bool IsSuperAdmin => CurrentUser?.IsInRole(SuperAdminRole) == true;

        public async Task<bool> HasAsync(string? permissionKey)
        {
            if (string.IsNullOrWhiteSpace(permissionKey)) return true;
            if (IsSuperAdmin) return true;

            var keys = await LoadAsync();
            return keys.Contains(permissionKey.Trim());
        }

        public async Task<bool> HasAnyAsync(IEnumerable<string>? permissionKeys)
        {
            var list = permissionKeys?
                .Where(k => !string.IsNullOrWhiteSpace(k))
                .Select(k => k.Trim())
                .ToList();

            if (list == null || list.Count == 0) return true;
            if (IsSuperAdmin) return true;

            var keys = await LoadAsync();
            return list.Any(keys.Contains);
        }

        public async Task<IReadOnlyCollection<string>> GetAllAsync()
        {
            if (IsSuperAdmin) return Array.Empty<string>();

            var keys = await LoadAsync();
            return keys.OrderBy(k => k).ToList();
        }

        public void Invalidate(string userId)
        {
            if (!string.IsNullOrWhiteSpace(userId))
            {
                _memoryCache.Remove(CacheKey(userId));
            }
        }

        private static string CacheKey(string userId) => $"web-permissions:{userId}";

        private async Task<HashSet<string>> LoadAsync()
        {
            if (_requestKeys != null) return _requestKeys;

            var user = CurrentUser;

            var userId = user?.FindFirst(ClaimTypes.NameIdentifier)?.Value
                         ?? user?.FindFirst("sub")?.Value;

            if (string.IsNullOrEmpty(userId))
            {
                // not signed in: no permissions
                return _requestKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            }

            if (_memoryCache.TryGetValue(CacheKey(userId), out HashSet<string>? cached) && cached != null)
            {
                return _requestKeys = cached;
            }

            var response = await _httpService
                .GetAsync<ApiResponseDto<List<string>>>("api/myaccess/permissions");

            var keys = new HashSet<string>(
                response?.Data ?? new List<string>(),
                StringComparer.OrdinalIgnoreCase);

            // Cache only successful answers, so a failed call fails closed for this request
            // and is retried on the next one
            if (response?.Success == true)
            {
                _memoryCache.Set(CacheKey(userId), keys, CacheDuration);
            }

            return _requestKeys = keys;
        }
    }
}