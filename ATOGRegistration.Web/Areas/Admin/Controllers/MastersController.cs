using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Caching.Memory;
using ATOGRegistration.Application.DTOs;
using ATOGRegistration.Http.Abstractions;
using ATOGRegistration.Shared.Models;

namespace ATOGRegistration.Web.Areas.Admin.Controllers
{
    public partial class MastersController : AdminBaseController
    {
        private readonly IHttpService _httpService;
        private readonly IMemoryCache _memoryCache;
        private static readonly TimeSpan CacheDuration = TimeSpan.FromMinutes(1);

        public MastersController(IHttpService httpService, IMemoryCache memoryCache)
        {
            _httpService = httpService;
            _memoryCache = memoryCache;
        }

        public IActionResult Index()
        {
            return View();
        }

        #region Choices of forms saved before every master was a list
        // The built-in masters are lists now (Master lists → Built-in): these URLs, kept in forms saved earlier, answer
        // like GetListItemsJson (active items, { success, data: [{ id, name }] }). New forms use GetListItemsJson?list=….

        [HttpGet]
        public Task<IActionResult> GetDistrictsJson() => GetListItemsJson("district", null);

        /// <summary>A district's blocks (id 0: every block).</summary>
        [HttpGet]
        public Task<IActionResult> GetBlocksByDistrictIdJson(long id) => GetListItemsJson("block", id == 0 ? null : id.ToString());

        /// <summary>A block's GPUs (id 0: every GPU).</summary>
        [HttpGet]
        public Task<IActionResult> GetGPUsByBlockIdJson(long id) => GetListItemsJson("gpu", id == 0 ? null : id.ToString());

        [HttpGet]
        public Task<IActionResult> GetDisabilityTypesJson() => GetListItemsJson("disability-type", null);

        [HttpGet]
        public Task<IActionResult> GetPensionSchemesJson() => GetListItemsJson("pension-scheme", null);

        [HttpGet]
        public Task<IActionResult> GetServicesReceivingJson() => GetListItemsJson("service-receiving", null);

        [HttpGet]
        public Task<IActionResult> GetCareGiverTypesJson() => GetListItemsJson("caregiver-type", null);
        #endregion

        #region Application Statuses
        public async Task<IActionResult> GetApplicationStatuses()
        {
            var result = await _httpService.GetAsync<ApiResponseDto<List<ApplicationStatusDto>>>("api/applicationstatuses/getAll");
            if (result is not { Success: true })
                return StatusCode(500, new { message = result?.Message ?? "Some error occurred" });
            return PartialView("_pvApplicationStatuses", result.Data ?? new List<ApplicationStatusDto>());
        }

        [HttpGet]
        public async Task<IActionResult> ManageApplicationStatus(int? id)
        {
            var all = await _httpService.GetAsync<ApiResponseDto<List<ApplicationStatusDto>>>("api/applicationstatuses/getAll");
            ViewData["Categories"] = (all?.Data ?? new List<ApplicationStatusDto>()).Where(s => s.IsSystem).ToList();

            if (!id.HasValue)
                return PartialView("_pvApplicationStatusFormPartial", new ApplicationStatusDto { Category = 4, SortOrder = 100 });

            var result = await _httpService.GetAsync<ApiResponseDto<ApplicationStatusDto>>($"api/applicationstatuses/getById/{id.Value}");
            if (result is not { Success: true })
                return StatusCode(500, new { success = false, message = result?.Message ?? "Error fetching record" });
            return PartialView("_pvApplicationStatusFormPartial", result.Data);
        }

        [HttpPost]
        public async Task<IActionResult> SaveApplicationStatus(ApplicationStatusDto model)
        {
            if (ModelState.IsValid)
            {
                var result = await _httpService.PostAsync<ApiResponseDto<string>>("api/applicationstatuses/save", model);
                if (result is { Success: true })
                    return Json(new { success = true, message = result.Message ?? "Status saved." });
                ModelState.AddModelError(string.Empty, result?.Message ?? "Some error occurred");
            }

            var all = await _httpService.GetAsync<ApiResponseDto<List<ApplicationStatusDto>>>("api/applicationstatuses/getAll");
            ViewData["Categories"] = (all?.Data ?? new List<ApplicationStatusDto>()).Where(s => s.IsSystem).ToList();
            return PartialView("_pvApplicationStatusFormPartial", model);
        }

        [HttpPost]
        public async Task<IActionResult> DeleteApplicationStatus([FromBody] DeleteRequest model)
        {
            var result = await _httpService.PostAsync<ApiResponseDto<string>>("api/applicationstatuses/delete", model);
            return Json(result is { Success: true }
                ? new { success = true, message = result.Message ?? "Status deleted." }
                : new { success = false, message = result?.Message ?? "Error deleting status." });
        }
        #endregion

        // Get active forms
        [HttpGet]
        public async Task<IActionResult> GetActiveForms()
        {
            var response = await _httpService.GetAsync<ApiResponseDto<List<FormDefinitionDto>>>($"api/formbuilder/active");
            return Json(response);
        }

        //Extras
        public bool IsAjaxRequest(HttpRequest request)
        {
            if (request == null)
                throw new ArgumentNullException(nameof(request));

            if (request.Headers != null)
                return request.Headers["X-Requested-With"] == "XMLHttpRequest";
            return false;
        }
    }
}
