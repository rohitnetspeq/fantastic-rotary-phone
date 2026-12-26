using ATOGRegistration.Application.Helpers;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Caching.Memory;
using ATOGRegistration.Application.DTOs;
using ATOGRegistration.Shared.Models;
using ATOGRegistration.Web.Services.Permission;
using System.Text.Json;

namespace ATOGRegistration.Web.Areas.Admin.Controllers
{
    /// <summary>
    /// Master lists: the tab of the Masters page and its AJAX relays to /api/masterlists, and the choices forms read
    /// (GetListItemsJson, the same { success, data: [{ id, name }] } shape as the other masters).
    /// </summary>
    public partial class MastersController
    {
        public IActionResult GetMasterLists() => PartialView("MasterLists");

        /// <summary>Developer guide (who may change lists): the endpoints for a list's items, cascading and paging.</summary>
        [RequirePermission(PlatformPermissions.ManageMasterLists)]
        public IActionResult GetMastersGuide() => PartialView("MastersGuide");

        [HttpGet]
        public Task<IActionResult> MasterListsJson() => RelayGet("api/masterlists");

        /// <summary>The fixed masters a list may sit under (District, Block, GPU, …).</summary>
        [HttpGet]
        public Task<IActionResult> FixedMastersJson() => RelayGet("api/masterlists/fixed-masters");

        [HttpGet]
        public Task<IActionResult> FixedMasterItemsJson(string code) => RelayGet($"api/masterlists/fixed-masters/{Uri.EscapeDataString(code ?? string.Empty)}/items");

        [HttpPost]
        [ValidateAntiForgeryToken]
        public Task<IActionResult> SaveMasterList([FromBody] JsonElement request) => RelayPost("api/masterlists/save", request);

        [HttpPost]
        [ValidateAntiForgeryToken]
        public Task<IActionResult> DeleteMasterList(int id) => RelayPost($"api/masterlists/{id}/delete", new { });

        [HttpPost]
        [ValidateAntiForgeryToken]
        public Task<IActionResult> MasterListItems([FromBody] JsonElement query) => RelayPost("api/masterlists/items", query);

        [HttpPost]
        [ValidateAntiForgeryToken]
        public Task<IActionResult> SaveMasterListItem([FromBody] JsonElement request) => RelayPost("api/masterlists/items/save", request);

        [HttpPost]
        [ValidateAntiForgeryToken]
        public Task<IActionResult> DeleteMasterListItem(long id, int? listId) =>
            RelayPost($"api/masterlists/items/{id}/delete" + (listId == null ? string.Empty : $"?listId={listId}"), new { });

        [HttpPost]
        [ValidateAntiForgeryToken]
        public Task<IActionResult> ImportMasterListItems([FromBody] JsonElement request) => RelayPost("api/masterlists/items/import", request);

        /// <summary>The items as CSV text ({ success, data }), with the grid's filters and sort.</summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        public Task<IActionResult> ExportMasterListItems([FromBody] JsonElement query) => RelayPost("api/masterlists/items/export", query);

        /// <summary>The items of a level above a list, for the Under pickers.</summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        public Task<IActionResult> MasterLevelItems([FromBody] JsonElement query) => RelayPost("api/masterlists/levels/items", query);

        /// <summary>Who keeps a list besides administrators (Masters → My lists).</summary>
        [HttpGet]
        public Task<IActionResult> MasterListManagersJson(int id) => RelayGet($"api/masterlists/{id}/managers");

        [HttpPost]
        [ValidateAntiForgeryToken]
        public Task<IActionResult> SaveMasterListManagers([FromBody] JsonElement request) => RelayPost("api/masterlists/managers/save", request);

        /// <summary>
        /// A form question's choices from a master list: /Admin/Masters/GetListItemsJson?list=forest-range&amp;parent={division}.
        /// The parent may be several items (a multi-select: parent={items} gives the items under any of them), and
        /// attr.&lt;field&gt;={question} keeps the items whose extra field matches another answer (several allowed). An
        /// empty parent (the question above not answered yet) gives no choices.
        /// </summary>
        [HttpGet]
        public async Task<IActionResult> GetListItemsJson(string list, string? parent)
        {
            var parents = MasterChoiceQuery.Values(parent);
            if (parent != null && (parents.Count == 0 || parents.Any(p => !long.TryParse(p, out _))))
                return Json(new { success = true, data = Array.Empty<object>() });
            var filters = Request.Query
                .Where(q => q.Key.StartsWith("attr.", StringComparison.OrdinalIgnoreCase) && q.Key.Length > 5 && q.Key.Length <= 60)
                .OrderBy(q => q.Key, StringComparer.OrdinalIgnoreCase)
                .Select(q => (Key: q.Key, Values: string.Join(",", MasterChoiceQuery.Values(q.Value.ToString()))))
                .ToList();
            var query = new List<string>();
            if (parents.Count > 0)
                query.Add("parent=" + Uri.EscapeDataString(string.Join(",", parents)));
            query.AddRange(filters.Select(f => Uri.EscapeDataString(f.Key) + "=" + Uri.EscapeDataString(f.Values)));
            var cacheKey = $"Masters:GetListItemsJson:{list}:{string.Join("&", query)}";
            if (_memoryCache.TryGetValue(cacheKey, out object? cached) && cached != null)
                return Json(cached);

            var url = $"api/masterlists/choices/{Uri.EscapeDataString(list ?? string.Empty)}" + (query.Count == 0 ? string.Empty : "?" + string.Join("&", query));
            var result = await _httpService.GetAsync<ApiResponseDto<List<MasterChoiceDto>>>(url);
            object json = result is { Success: true }
                ? new { success = true, data = result.Data!.Select(i => new { id = i.Id, name = i.Name }) }
                : new { success = false, message = result?.Message ?? "Error fetching the list." };
            if (result is { Success: true })
                _memoryCache.Set(cacheKey, json, new MemoryCacheEntryOptions().SetAbsoluteExpiration(CacheDuration));
            return Json(json);
        }

        /// <summary>
        /// A page of a long list's choices for a searchable dropdown (master-lazy-choices.js): the query of
        /// <see cref="GetListItemsJson"/> plus search, skip and take; { success, data: { items: [{ id, name }], total } }.
        /// </summary>
        [HttpGet]
        public async Task<IActionResult> GetListItemsPageJson(string list, string? parent, string? search, int skip, int take)
        {
            var parents = MasterChoiceQuery.Values(parent);
            if (parent != null && (parents.Count == 0 || parents.Any(p => !long.TryParse(p, out _))))
                return Json(new { success = true, data = new { items = Array.Empty<object>(), total = 0 } });
            var query = new List<string>
            {
                "search=" + Uri.EscapeDataString(search ?? string.Empty),
                "skip=" + Math.Max(0, skip),
                "take=" + Math.Clamp(take <= 0 ? 50 : take, 1, 200)
            };
            if (parents.Count > 0)
                query.Add("parent=" + Uri.EscapeDataString(string.Join(",", parents)));
            query.AddRange(Request.Query
                .Where(q => q.Key.StartsWith("attr.", StringComparison.OrdinalIgnoreCase) && q.Key.Length > 5 && q.Key.Length <= 60)
                .Select(q => Uri.EscapeDataString(q.Key) + "=" + Uri.EscapeDataString(string.Join(",", MasterChoiceQuery.Values(q.Value.ToString())))));

            var result = await _httpService.GetAsync<ApiResponseDto<MasterChoicePage>>(
                $"api/masterlists/choices/{Uri.EscapeDataString(list ?? string.Empty)}/page?" + string.Join("&", query));
            return result is { Success: true }
                ? Json(new { success = true, data = new { items = result.Data!.Items.Select(i => new { id = i.Id, name = i.Name }), total = result.Data.Total } })
                : Json(new { success = false, message = result?.Message ?? "Error fetching the list." });
        }

        /// <summary>The names of items already chosen (ids=1,2), for a searchable dropdown's saved answer.</summary>
        [HttpGet]
        public async Task<IActionResult> GetListItemNamesJson(string list, string? ids)
        {
            var values = MasterChoiceQuery.Values(ids).Where(v => long.TryParse(v, out _)).Take(200).ToList();
            if (values.Count == 0)
                return Json(new { success = true, data = Array.Empty<object>() });
            var result = await _httpService.GetAsync<ApiResponseDto<List<MasterChoiceDto>>>(
                $"api/masterlists/choices/{Uri.EscapeDataString(list ?? string.Empty)}/names?ids=" + Uri.EscapeDataString(string.Join(",", values)));
            return result is { Success: true }
                ? Json(new { success = true, data = result.Data!.Select(i => new { id = i.Id, name = i.Name }) })
                : Json(new { success = false, message = result?.Message ?? "Error fetching the names." });
        }

        private async Task<IActionResult> RelayGet(string url)
        {
            var response = await _httpService.GetAsync<JsonElement>(url);
            return response.ValueKind == JsonValueKind.Object ? Json(response) : Json(new { success = false, message = "No response from the server." });
        }

        /// <summary>Every POST relay checks ModelState (binding of the body and route values) before calling the API.</summary>
        private async Task<IActionResult> RelayPost(string url, object payload)
        {
            if (!ModelState.IsValid)
                return Json(new
                {
                    success = false,
                    message = ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage).FirstOrDefault(m => !string.IsNullOrWhiteSpace(m)) ?? "The request is not valid."
                });
            var response = await _httpService.PostAsync<JsonElement>(url, payload);
            return response.ValueKind == JsonValueKind.Object ? Json(response) : Json(new { success = false, message = "No response from the server." });
        }
    }
}
