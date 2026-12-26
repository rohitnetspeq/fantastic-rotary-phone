using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Caching.Memory;
using ATOGRegistration.Application.DTOs;
using ATOGRegistration.Http.Abstractions;
using ATOGRegistration.Shared.Models;

namespace ATOGRegistration.Web.ViewComponenets
{
    public class LoginCardInfoViewComponent : ViewComponent
    {
        private readonly IHttpService _httpService;
        private readonly IMemoryCache _memoryCache;
        private const string CacheKey = "LoginCardInfo";
        private static readonly TimeSpan CacheDuration = TimeSpan.FromHours(1);

        public LoginCardInfoViewComponent(IHttpService httpService, IMemoryCache memoryCache)
        {
            _httpService = httpService;
            _memoryCache = memoryCache;
        }

        public async Task<IViewComponentResult> InvokeAsync()
        {
            try
            {
                // Try to get from memory cache
                if (_memoryCache.TryGetValue(CacheKey, out LoginCardInfo? cachedData) && cachedData != null)
                {
                    return View(cachedData);
                }

                // Cache miss: fetch from API
                var response = await _httpService.GetAsync<ApiResponseDto<LoginCardInfo>>("api/OpenInfo/logincardinfo");
                var loginCardInfo = response?.Success == true ? response.Data : new LoginCardInfo();

                // Store in memory cache
                var cacheOptions = new MemoryCacheEntryOptions()
                    .SetAbsoluteExpiration(CacheDuration);

                _memoryCache.Set(CacheKey, loginCardInfo, cacheOptions);

                return View(loginCardInfo);
            }
            catch (Exception)
            {
                // Fallback: return empty object on any error
                return View(new LoginCardInfo());
            }
        }
    }
}
