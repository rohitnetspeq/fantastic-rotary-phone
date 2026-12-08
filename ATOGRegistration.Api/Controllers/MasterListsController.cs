using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ATOGRegistration.Application.DTOs;
using ATOGRegistration.Application.Interfaces.Master;
using ATOGRegistration.Shared.Models;
using System.Security.Claims;

namespace ATOGRegistration.Api.Controllers
{
    /// <summary>
    /// Master lists (Admin → Masters → Master lists): lists, optionally under a parent list or a fixed master, and their items; the choices
    /// of form questions and the workflow's jurisdiction levels.
    /// </summary>
    [ApiController]
    [Route("api/masterlists")]
    [Authorize]
    public class MasterListsController : ControllerBase
    {
        private readonly IMasterListService _lists;

        public MasterListsController(IMasterListService lists)
        {
            _lists = lists;
        }

        private string UserId => User.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty;

        [HttpGet]
        public async Task<IActionResult> Lists(CancellationToken cancellationToken) =>
            Ok(ApiResponseDto<IReadOnlyList<MasterListDto>>.Ok(await _lists.GetListsAsync(cancellationToken)));

        [HttpPost("save")]
        public async Task<IActionResult> SaveList([FromBody] SaveMasterListDto request, CancellationToken cancellationToken) =>
            ToResponse(await _lists.SaveListAsync(request, UserId, cancellationToken));

        [HttpPost("{listId:int}/delete")]
        public async Task<IActionResult> DeleteList(int listId, CancellationToken cancellationToken) =>
            ToResponse(await _lists.DeleteListAsync(listId, cancellationToken));

        [HttpPost("items")]
        public async Task<IActionResult> Items([FromBody] MasterListItemQuery query, CancellationToken cancellationToken) =>
            Ok(ApiResponseDto<MasterListItemPage>.Ok(await _lists.GetItemsAsync(query, cancellationToken)));

        [HttpPost("items/save")]
        public async Task<IActionResult> SaveItem([FromBody] SaveMasterListItemDto request, CancellationToken cancellationToken) =>
            ToResponse(await _lists.SaveItemAsync(request, UserId, cancellationToken));

        /// <summary>An item of a list (listId: which list, so a built-in master's id is never taken for a list item's).</summary>
        [HttpPost("items/{itemId:long}/delete")]
        public async Task<IActionResult> DeleteItem(long itemId, [FromQuery] int? listId, CancellationToken cancellationToken) =>
            ToResponse(await _lists.DeleteItemAsync(itemId, cancellationToken, listId));

        /// <summary>Items pasted from a spreadsheet: Name, Code, Parent per line.</summary>
        [HttpPost("items/import")]
        public async Task<IActionResult> ImportItems([FromBody] ImportMasterListItemsDto request, CancellationToken cancellationToken) =>
            ToResponse(await _lists.ImportItemsAsync(request, UserId, cancellationToken));

        /// <summary>
        /// A form question's choices: active items of the list, under the parent item(s) (parent=12 or parent=12,15 for
        /// every item ticked in a multi-select), whose extra fields match attr.&lt;field&gt;=value[,value] (other answers).
        /// </summary>
        [HttpGet("choices/{listCode}")]
        public async Task<IActionResult> Choices(string listCode, [FromQuery] string? parent, CancellationToken cancellationToken)
        {
            var filters = Request.Query
                .Where(q => q.Key.StartsWith("attr.", StringComparison.OrdinalIgnoreCase) && q.Key.Length > 5)
                .ToDictionary(q => q.Key[5..], q => (IReadOnlyCollection<string>)MasterChoiceQuery.Values(q.Value.ToString()), StringComparer.OrdinalIgnoreCase);
            var parents = MasterChoiceQuery.Values(parent).Select(v => long.TryParse(v, out var id) ? id : 0).Where(id => id > 0).ToList();
            // A parent was asked for but none is valid (e.g. the question above is not answered): no choices
            if (!string.IsNullOrWhiteSpace(parent) && parents.Count == 0)
                return Ok(ApiResponseDto<IReadOnlyList<MasterChoiceDto>>.Ok(Array.Empty<MasterChoiceDto>()));
            return Ok(ApiResponseDto<IReadOnlyList<MasterChoiceDto>>.Ok(await _lists.GetChoicesAsync(listCode, parents, filters, cancellationToken)));
        }

        /// <summary>
        /// A page of a long list's choices for a searchable dropdown: like <see cref="Choices"/>, with the name or code
        /// containing search, skip and take (at most 200).
        /// </summary>
        [HttpGet("choices/{listCode}/page")]
        public async Task<IActionResult> ChoicePage(string listCode, [FromQuery] string? parent, [FromQuery] string? search,
            [FromQuery] int skip, [FromQuery] int take, CancellationToken cancellationToken)
        {
            var filters = Request.Query
                .Where(q => q.Key.StartsWith("attr.", StringComparison.OrdinalIgnoreCase) && q.Key.Length > 5)
                .ToDictionary(q => q.Key[5..], q => (IReadOnlyCollection<string>)MasterChoiceQuery.Values(q.Value.ToString()), StringComparer.OrdinalIgnoreCase);
            var parents = MasterChoiceQuery.Values(parent).Select(v => long.TryParse(v, out var id) ? id : 0).Where(id => id > 0).ToList();
            if (!string.IsNullOrWhiteSpace(parent) && parents.Count == 0)
                return Ok(ApiResponseDto<MasterChoicePage>.Ok(new MasterChoicePage()));
            return Ok(ApiResponseDto<MasterChoicePage>.Ok(await _lists.GetChoicePageAsync(listCode, parents, filters, search, skip, take <= 0 ? 50 : take, cancellationToken)));
        }

        /// <summary>The names of items already chosen (ids=1,2), also inactive ones.</summary>
        [HttpGet("choices/{listCode}/names")]
        public async Task<IActionResult> ChoiceNames(string listCode, [FromQuery] string? ids, CancellationToken cancellationToken)
        {
            var itemIds = MasterChoiceQuery.Values(ids).Select(v => long.TryParse(v, out var id) ? id : 0).Where(id => id > 0).ToList();
            return Ok(ApiResponseDto<IReadOnlyList<MasterChoiceDto>>.Ok(await _lists.GetChoiceNamesAsync(listCode, itemIds, cancellationToken)));
        }

        /// <summary>The items of a level above a list (the Under pickers).</summary>
        [HttpPost("levels/items")]
        public async Task<IActionResult> LevelItems([FromBody] MasterLevelItemQuery query, CancellationToken cancellationToken) =>
            Ok(ApiResponseDto<IReadOnlyList<MasterListItemDto>>.Ok(await _lists.GetLevelItemsAsync(query, cancellationToken)));

        /// <summary>The items as CSV, with the grid's filters and sort.</summary>
        [HttpPost("items/export")]
        public async Task<IActionResult> ExportItems([FromBody] MasterListItemQuery query, CancellationToken cancellationToken) =>
            Ok(ApiResponseDto<string>.Ok(await _lists.ExportItemsAsync(query, cancellationToken)));

        /// <summary>Who keeps a list's items besides administrators.</summary>
        [HttpGet("{listId:int}/managers")]
        public async Task<IActionResult> Managers(int listId, CancellationToken cancellationToken) =>
            await _lists.GetManagersAsync(listId, cancellationToken) is { } managers
                ? Ok(ApiResponseDto<MasterListManagersDto>.Ok(managers))
                : NotFound(ApiResponseDto<MasterListManagersDto>.Error("The list was not found."));

        [HttpPost("managers/save")]
        public async Task<IActionResult> SaveManagers([FromBody] SaveMasterListManagersDto request, CancellationToken cancellationToken) =>
            ToResponse(await _lists.SaveManagersAsync(request, UserId, cancellationToken));

        /// <summary>The fixed masters a list may sit under (District, Block, GPU, …).</summary>
        [HttpGet("fixed-masters")]
        public IActionResult FixedMasters() =>
            Ok(ApiResponseDto<IReadOnlyList<MasterParentDto>>.Ok(_lists.GetFixedMasters()));

        /// <summary>A fixed master's active items, for the items above a list's items.</summary>
        [HttpGet("fixed-masters/{code}/items")]
        public async Task<IActionResult> FixedMasterItems(string code, CancellationToken cancellationToken) =>
            Ok(ApiResponseDto<IReadOnlyList<MasterListItemDto>>.Ok(await _lists.GetFixedMasterItemsAsync(code, cancellationToken)));

        private IActionResult ToResponse(Result result) =>
            result.IsSuccess ? Ok(ApiResponseDto<string>.Ok(result.Message ?? "Done.")) : BadRequest(ApiResponseDto<string>.Error(result.Message ?? "The request failed."));

        private IActionResult ToResponse<T>(Result<T> result) =>
            result.IsSuccess
                ? Ok(ApiResponseDto<T>.Ok(result.Data, result.Message))
                : BadRequest(ApiResponseDto<T>.Error(result.Message ?? "The request failed."));
    }
}
