using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Caching.Memory;
using ATOGRegistration.Application.DTOs;
using ATOGRegistration.Http.Abstractions;
using ATOGRegistration.Shared.Models;

namespace ATOGRegistration.Web.Areas.Admin.Controllers
{
    public class SurveysController : AdminBaseController
    {
        private readonly IHttpService _httpService;
        private readonly IMemoryCache _memoryCache;
        private static readonly TimeSpan CacheDuration = TimeSpan.FromMinutes(1);

        public SurveysController(IHttpService httpService, IMemoryCache memoryCache)
        {
            _httpService = httpService;
            _memoryCache = memoryCache;
        }

        public async Task<IActionResult> Index([FromQuery] FilterQuery query)
        {
            var response = await _httpService.GetAsync<ApiResponseDto<PaginatedResult<SurveyListItemDto>>>($"api/survey/getPaged?pageNo={query.PageNo}&pageSize={query.PageSize}&searchTerm={query.SearchTerm}");
            var payload = response?.Data ?? PaginatedResult<SurveyListItemDto>.Create(Array.Empty<SurveyListItemDto>(), 0, query.PageNo, query.PageSize);

            return PartialView("_pvSurveyListPartial", payload);
            //return IsAjaxRequest(Request) ? PartialView("_pvSurveyListPartial", payload) : View(payload);
        }

        // Get Active Surveys JSON
        public async Task<IActionResult> GetSurveyJson()
        {
            const string cacheKey = "Surveys:GetSurveyJson";

            if (_memoryCache.TryGetValue(cacheKey, out dynamic? cachedResult) && cachedResult != null)
            {
                return Json(cachedResult);
            }

            var response = await _httpService.GetAsync<ApiResponseDto<List<SurveyListItemDto>>>($"api/survey/getAll");

            object jsonResult;
            if (response!.Success)
            {
                jsonResult = new { success = true, data = response.Data };
            }
            else
            {
                jsonResult = new { success = false, data = Array.Empty<object>(), message = response.Message ?? "Failed to get surveys" };
            }

            // Cache only successful responses
            if (response.Success)
            {
                var cacheOptions = new MemoryCacheEntryOptions()
                    .SetAbsoluteExpiration(CacheDuration);
                _memoryCache.Set(cacheKey, jsonResult, cacheOptions);
            }

            return Json(jsonResult);
        }

        public async Task<IActionResult> Manage(long? id)
        {
            if (!id.HasValue)
            {
                return PartialView("_pvSurveyFormPartial", new SurveyDto());
            }

            var response = await _httpService.GetAsync<ApiResponseDto<SurveyListItemDto>>($"api/survey/getbyid/{id}");
            if (response is null || !response.Success)
            {
                TempData["Error"] = response?.Message ?? "Error occurred";
                return RedirectToAction(nameof(Index));
            }

            var model = new SurveyDto()
            {
                Id = response.Data!.Id,
                Period = response.Data.Period,
                Name = response.Data.Name,
                Status = response.Data.Status
            };
            return PartialView("_pvSurveyFormPartial", model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Save(SurveyDto model)
        {
            if (ModelState.IsValid)
            {
                var response = await _httpService.PostAsync<ApiResponseDto<string>>("api/survey/save", model);
                if (!response!.Success)
                {
                    ModelState.AddModelError(string.Empty, response.Message ?? "Failed to save survey");
                }
                else
                {
                    // Invalidate survey caches when survey is saved
                    InvalidateSurveyCaches();
                }

                return Json(new { success = true, message = "Survey saved successfully" });
            }
            return PartialView("_pvSurveyFormPartial", model);
        }

        // Get All Surveys JSON
        public async Task<IActionResult> GetSurveyList()
        {
            const string cacheKey = "Surveys:GetSurveyList";

            if (_memoryCache.TryGetValue(cacheKey, out dynamic? cachedResult) && cachedResult != null)
            {
                return Json(cachedResult);
            }

            var response = await _httpService.GetAsync<ApiResponseDto<List<SurveyListItemDto>>>($"api/survey/list");

            object jsonResult;
            if (response!.Success)
            {
                jsonResult = new { success = true, data = response.Data };
            }
            else
            {
                jsonResult = new { success = false, data = Array.Empty<object>(), message = response.Message ?? "Failed to get surveys" };
            }

            // Cache only successful responses
            if (response.Success)
            {
                var cacheOptions = new MemoryCacheEntryOptions()
                    .SetAbsoluteExpiration(CacheDuration);
                _memoryCache.Set(cacheKey, jsonResult, cacheOptions);
            }

            return Json(jsonResult);
        }

        /// <summary>
        /// Invalidates all survey-related caches
        /// </summary>
        private void InvalidateSurveyCaches()
        {
            _memoryCache.Remove("Surveys:GetSurveyJson");
            _memoryCache.Remove("Surveys:GetSurveyList");
        }

        private bool IsAjaxRequest(HttpRequest request)
        {
            if (request == null)
                throw new ArgumentNullException(nameof(request));

            if (request.Headers != null)
                return request.Headers["X-Requested-With"] == "XMLHttpRequest";
            return false;
        }
    }
}
