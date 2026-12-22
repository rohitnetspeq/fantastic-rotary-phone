using Microsoft.Extensions.Caching.Memory;
using ATOGRegistration.Application.DTOs.PermissionMatrix;
using ATOGRegistration.Http.Abstractions;
using ATOGRegistration.Shared.Models;
using System.Security.Claims;

namespace ATOGRegistration.Web.Services.Menu
{
    public interface IMenuProvider
    {
        /// <summary>The sidebar menu for one context, already filtered for the signed-in user by the API.</summary>
        Task<List<MenuItemDto>> GetMenuAsync(string context);

        /// <summary>Drops every cached menu so a menu edit shows immediately (call after saving or deleting an item).</summary>
        void Invalidate();
    }

    public class MenuProvider : IMenuProvider
    {
        // Short on purpose: permission changes are made through the API, so this cache cannot
        // be cleared by them. Menu edits made in this web app call Invalidate() instead.
        private static readonly TimeSpan CacheDuration = TimeSpan.FromSeconds(30);

        private static int _version;

        private readonly IHttpService _httpService;
        private readonly IHttpContextAccessor _httpContextAccessor;
        private readonly IMemoryCache _memoryCache;

        public MenuProvider(
            IHttpService httpService,
            IHttpContextAccessor httpContextAccessor,
            IMemoryCache memoryCache)
        {
            _httpService = httpService;
            _httpContextAccessor = httpContextAccessor;
            _memoryCache = memoryCache;
        }

        public async Task<List<MenuItemDto>> GetMenuAsync(string context)
        {
            var user = _httpContextAccessor.HttpContext?.User;

            var userId = user?.FindFirst(ClaimTypes.NameIdentifier)?.Value
                         ?? user?.FindFirst("sub")?.Value;

            if (string.IsNullOrEmpty(userId))
            {
                return new List<MenuItemDto>();
            }

            var cacheKey = $"web-menu:{Volatile.Read(ref _version)}:{userId}:{context}";

            if (_memoryCache.TryGetValue(cacheKey, out List<MenuItemDto>? cached) && cached != null)
            {
                return cached;
            }

            var response = await _httpService.GetAsync<ApiResponseDto<List<MenuItemDto>>>(
                $"api/myaccess/menu?context={Uri.EscapeDataString(context)}");

            var menu = response?.Data ?? new List<MenuItemDto>();

            // Cache only successful answers: a failed call shows an empty menu once and is retried
            if (response?.Success == true)
            {
                _memoryCache.Set(cacheKey, menu, CacheDuration);
            }

            return menu;
        }

        public void Invalidate() => Interlocked.Increment(ref _version);
    }
}