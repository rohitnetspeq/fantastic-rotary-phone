using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ATOGRegistration.Application.DTOs;
using ATOGRegistration.Application.Helpers;
using ATOGRegistration.Application.Interfaces.Master;
using ATOGRegistration.Shared.Models;
using System.Security.Claims;

namespace ATOGRegistration.Api.Controllers
{
    /// <summary>
    /// Masters → My lists: the lists the signed-in user keeps (a manager by role or by name, set on Admin → Masters →
    /// Master lists) and their items, limited to the user's jurisdiction when the list says so. Managers add, edit,
    /// deactivate, import and export items; they do not delete items or change lists.
    /// </summary>
    [ApiController]
    [Route("api/my-masterlists")]
    [Authorize]
    public class MyMasterListsController : ControllerBase
    {
        private readonly IMasterListService _lists;

        public MyMasterListsController(IMasterListService lists)
        {
            _lists = lists;
        }

        private MasterListUser Manager => new()
        {
            UserId = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub") ?? string.Empty,
            Roles = UserRoleClaims.GetRoles(User)
        };

        [HttpGet]
        public async Task<IActionResult> Lists(CancellationToken cancellationToken) =>
            Ok(ApiResponseDto<IReadOnlyList<MasterListDto>>.Ok(await _lists.GetManagedListsAsync(Manager, cancellationToken)));

        [HttpPost("items")]
        public async Task<IActionResult> Items([FromBody] MasterListItemQuery query, CancellationToken cancellationToken) =>
            Ok(ApiResponseDto<MasterListItemPage>.Ok(await _lists.GetItemsAsync(query, cancellationToken, Manager)));

        [HttpPost("items/save")]
        public async Task<IActionResult> SaveItem([FromBody] SaveMasterListItemDto request, CancellationToken cancellationToken)
        {
            var manager = Manager;
            return ToResponse(await _lists.SaveItemAsync(request, manager.UserId, cancellationToken, manager));
        }

        [HttpPost("items/import")]
        public async Task<IActionResult> ImportItems([FromBody] ImportMasterListItemsDto request, CancellationToken cancellationToken)
        {
            var manager = Manager;
            return ToResponse(await _lists.ImportItemsAsync(request, manager.UserId, cancellationToken, manager));
        }

        [HttpPost("items/export")]
        public async Task<IActionResult> ExportItems([FromBody] MasterListItemQuery query, CancellationToken cancellationToken) =>
            Ok(ApiResponseDto<string>.Ok(await _lists.ExportItemsAsync(query, cancellationToken, Manager)));

        [HttpPost("levels/items")]
        public async Task<IActionResult> LevelItems([FromBody] MasterLevelItemQuery query, CancellationToken cancellationToken) =>
            Ok(ApiResponseDto<IReadOnlyList<MasterListItemDto>>.Ok(await _lists.GetLevelItemsAsync(query, cancellationToken, Manager)));

        private IActionResult ToResponse<T>(Result<T> result) =>
            result.IsSuccess
                ? Ok(ApiResponseDto<T>.Ok(result.Data, result.Message))
                : BadRequest(ApiResponseDto<T>.Error(result.Message ?? "The request failed."));
    }
}
