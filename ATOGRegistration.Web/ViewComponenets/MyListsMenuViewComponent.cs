using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Caching.Memory;
using ATOGRegistration.Application.DTOs;
using ATOGRegistration.Http.Abstractions;
using ATOGRegistration.Shared.Models;
using System.Security.Claims;

namespace ATOGRegistration.Web.ViewComponenets
{
    /// <summary>
    /// The sidebar's "My Lists" link (menu component "MyListsMenu"): shown only to users who keep at least one master
    /// list (Admin → Masters → Master lists → managers). Checked per user every few minutes.
    /// </summary>
    public class MyListsMenuViewComponent : ViewComponent
    {
        private static readonly TimeSpan CacheDuration = TimeSpan.FromMinutes(5);

        private readonly IHttpService _httpService;
        private readonly IMemoryCache _memoryCache;

        public MyListsMenuViewComponent(IHttpService httpService, IMemoryCache memoryCache)
        {
            _httpService = httpService;
            _memoryCache = memoryCache;
        }

        public async Task<IViewComponentResult> InvokeAsync()
        {
            var userId = (User as ClaimsPrincipal)?.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrEmpty(userId))
                return Content(string.Empty);

            var cacheKey = "MyListsMenu:" + userId;
            if (!_memoryCache.TryGetValue(cacheKey, out int count))
            {
                try
                {
                    var response = await _httpService.GetAsync<ApiResponseDto<List<MasterListDto>>>("api/my-masterlists");
                    count = response?.Success == true ? response.Data?.Count ?? 0 : 0;
                }
                catch (Exception)
                {
                    count = 0;
                }
                _memoryCache.Set(cacheKey, count, CacheDuration);
            }

            return count == 0 ? Content(string.Empty) : View(count);
        }
    }
}
