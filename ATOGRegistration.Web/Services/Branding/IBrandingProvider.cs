using Microsoft.Extensions.Caching.Memory;
using ATOGRegistration.Application.DTOs;
using ATOGRegistration.Http.Abstractions;
using ATOGRegistration.Shared.Models;

namespace ATOGRegistration.Web.Services.Branding
{
    /// <summary>The site's branding (Admin → Branding) for the layouts and sign-in pages, cached.</summary>
    public interface IBrandingProvider
    {
        Task<SiteBrandingDto> GetAsync();

        Task<SiteLogoDto?> GetLogoAsync();

        /// <summary>Drops the cached branding so a change shows at once (call after saving it).</summary>
        void Invalidate();
    }

    public class BrandingProvider : IBrandingProvider
    {
        // Saving through this web app clears it at once; other web servers pick a change up within this time
        private static readonly TimeSpan CacheDuration = TimeSpan.FromMinutes(5);
        private const string BrandingKey = "site-branding";
        private const string LogoKey = "site-branding-logo";

        private readonly IHttpService _httpService;
        private readonly IMemoryCache _cache;
        private readonly ILogger<BrandingProvider> _logger;

        public BrandingProvider(IHttpService httpService, IMemoryCache cache, ILogger<BrandingProvider> logger)
        {
            _httpService = httpService;
            _cache = cache;
            _logger = logger;
        }

        public async Task<SiteBrandingDto> GetAsync()
        {
            if (_cache.TryGetValue(BrandingKey, out SiteBrandingDto? cached) && cached != null)
                return cached;
            try
            {
                var response = await _httpService.GetAsync<ApiResponseDto<SiteBrandingDto>>("api/sitebranding");
                if (response is { Success: true, Data: { } branding })
                {
                    _cache.Set(BrandingKey, branding, CacheDuration);
                    return branding;
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "The site branding could not be loaded");
            }
            // The page still renders (neutral defaults); retried on the next request
            return new SiteBrandingDto();
        }

        public async Task<SiteLogoDto?> GetLogoAsync()
        {
            if (_cache.TryGetValue(LogoKey, out SiteLogoDto? cached))
                return cached;
            try
            {
                var response = await _httpService.GetAsync<ApiResponseDto<SiteLogoDto>>("api/sitebranding/logo");
                var logo = response is { Success: true, Data: { Content.Length: > 0 } data } ? data : null;
                _cache.Set(LogoKey, logo, CacheDuration);
                return logo;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "The site logo could not be loaded");
                return null;
            }
        }

        public void Invalidate()
        {
            _cache.Remove(BrandingKey);
            _cache.Remove(LogoKey);
        }
    }
}
