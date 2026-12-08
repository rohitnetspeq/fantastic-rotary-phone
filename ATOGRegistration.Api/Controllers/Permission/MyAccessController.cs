using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ATOGRegistration.Application.DTOs.PermissionMatrix;
using ATOGRegistration.Application.Helpers;
using ATOGRegistration.Application.Interfaces;
using ATOGRegistration.Application.Interfaces.Permission;
using ATOGRegistration.Shared.Models;
using System.Security.Claims;

namespace ATOGRegistration.Api.Controllers
{
    /// <summary>
    /// Endpoints that ANY signed-in user may call about themselves.
    /// "MyAccess" must be listed in PermissionSettings:IgnoreControllers.
    /// </summary>
    [Route("api/[controller]")]
    [ApiController]
    [Authorize]
    public class MyAccessController : ControllerBase
    {
        private readonly IPermissionService _permissionService;
        private readonly IMenuService _menuService;

        public MyAccessController(IPermissionService permissionService, IMenuService menuService)
        {
            _permissionService = permissionService;
            _menuService = menuService;
        }

        /// <summary>The signed-in user's effective permission keys (direct + group).</summary>
        [HttpGet("permissions")]
        public async Task<IActionResult> Permissions()
        {
            // ATOGRegistration SuperAdmin passes every check (same rule as PermissionHandler), so no list is needed
            if (User.IsInRole("ATOGRegistration SuperAdmin"))
            {
                return Ok(ApiResponseDto<List<string>>.Ok(new List<string>()));
            }

            var userId = User.FindFirst(ClaimTypes.NameIdentifier)?.Value
                         ?? User.FindFirst("sub")?.Value;

            if (string.IsNullOrEmpty(userId))
            {
                return Unauthorized();
            }

            var result = await _permissionService.GetUserPermissionsAsync(userId, UserRoleClaims.GetRoles(User));

            return result.IsSuccess
                ? Ok(ApiResponseDto<List<string>>.Ok(result.Data ?? new List<string>()))
                : BadRequest(ApiResponseDto<List<string>>.Error(result.Message ?? "Failed."));
        }

        /// <summary>The sidebar menu for one context, already filtered for the signed-in user.</summary>
        [HttpGet("menu")]
        public async Task<IActionResult> Menu([FromQuery] string context = "Admin")
        {
            var result = await _menuService.GetUserMenuAsync(context, User);

            return result.IsSuccess
                ? Ok(ApiResponseDto<List<MenuItemDto>>.Ok(result.Data ?? new List<MenuItemDto>()))
                : BadRequest(ApiResponseDto<List<MenuItemDto>>.Error(result.Message ?? "Failed."));
        }
    }
}