using ATOGRegistration.Application.Helpers;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ATOGRegistration.Application.DTOs.PermissionMatrix;
using ATOGRegistration.Application.Interfaces.Permission;
using ATOGRegistration.Shared.Models;

namespace ATOGRegistration.Api.Controllers.Permission
{
    [Route("api/[controller]")]
    [ApiController]
    // Every action needs Permission.Manage (PlatformPermissionKeys), even though the controller is in IgnoreControllers
    public class PermissionController : ControllerBase
    {
        private readonly IPermissionService _permissionService;
        private readonly IMenuService _menuService;

        public PermissionController(IPermissionService permissionService, IMenuService menuService)
        {
            _permissionService = permissionService;
            _menuService = menuService;
        }

        /// <summary>
        /// Endpoint permissions
        /// </summary>
        [HttpGet("list")]
        public async Task<IActionResult> List()
        {
            var result = await _permissionService.GetAppEndpointPermissionsAsync();
            return result.IsSuccess
            ? Ok(ApiResponseDto<IEnumerable<AppPermissionListItemDto>>.Ok(result.Data))
            : BadRequest(ApiResponseDto<IEnumerable<AppPermissionListItemDto>>.Error(result.Message ?? "Failed."));
        }
        [HttpGet("getbyid/{id}")]
        public async Task<IActionResult> GetByID(int id)
        {
            var result = await _permissionService.GetAppEndpointPermissionByIDAsync(id);
            return result.IsSuccess
            ? Ok(ApiResponseDto<AppPermissionListItemDto>.Ok(result.Data))
            : BadRequest(ApiResponseDto<AppPermissionListItemDto>.Error(result.Message ?? "Failed."));
        }
        [HttpGet("getbykey/{key}")]
        public async Task<IActionResult> GetByKey(string key)
        {
            var result = await _permissionService.GetAppEndpointPermissionsByKeyAsync(key);
            return result.IsSuccess
            ? Ok(ApiResponseDto<IEnumerable<AppPermissionListItemDto>>.Ok(result.Data))
            : BadRequest(ApiResponseDto<IEnumerable<AppPermissionListItemDto>>.Error(result.Message ?? "Failed."));
        }
        [HttpPost("update")]
        public async Task<IActionResult> Update([FromBody] AppPermissionUpdateDto model)
        {
            var result = await _permissionService.UpdateAppEndpointPermissionAsync(model);
            return result.IsSuccess
            ? Ok(ApiResponseDto<string>.Ok(null, result.Message))
            : BadRequest(ApiResponseDto<string>.Error(result.Message ?? "Failed."));
        }
        [HttpGet("groupbykey")]
        public async Task<IActionResult> GroupByKey()
        {
            var result = await _permissionService.GetAppPermissionKeyGroupAsync();
            return result.IsSuccess
            ? Ok(ApiResponseDto<IEnumerable<AppPermissionKeyGroupDto>>.Ok(result.Data))
            : BadRequest(ApiResponseDto<IEnumerable<AppPermissionKeyGroupDto>>.Error(result.Message ?? "Failed."));
        }
        [HttpGet("getkeys")]
        public async Task<IActionResult> GetKeys()
        {
            var result = await _permissionService.GetDistinctAppPermissionKeyAsync();
            return result.IsSuccess
            ? Ok(ApiResponseDto<List<string>>.Ok(result.Data))
            : BadRequest(ApiResponseDto<List<string>>.Error(result.Message ?? "Failed."));
        }

        /// <summary>
        /// User Permissions
        /// </summary>
        [HttpGet("getuserpermissions/{userid}")]
        public async Task<IActionResult> UserPermissions(string userid)
        {
            var result = await _permissionService.GetUserPermissionsAsync(userid);
            return result.IsSuccess
            ? Ok(ApiResponseDto<List<string>>.Ok(result.Data))
            : BadRequest(ApiResponseDto<List<string>>.Error(result.Message ?? "Failed."));
        }
        //[HttpPost("assignuserpermissions")]
        //public async Task<IActionResult> AssignUserPermissions([FromBody] UserPermissionManageDto model)
        //{
        //    var result = await _permissionService.AssignPermissionsToUserAsync(model);
        //    return result.IsSuccess
        //    ? Ok(ApiResponseDto<string>.Ok(result.Message))
        //    : BadRequest(ApiResponseDto<string>.Error(result.Message ?? "Failed."));
        //}

        #region Business-Friendly Permission Catalog

        [HttpGet("catalog")]
        public async Task<IActionResult> GetCatalog()
        {
            var result = await _permissionService.GetPermissionCatalogAsync();

            return result.IsSuccess
                ? Ok(ApiResponseDto<IEnumerable<PermissionCatalogDto>>.Ok(result.Data))
                : BadRequest(ApiResponseDto<IEnumerable<PermissionCatalogDto>>.Error(
                    result.Message ?? "Failed."));
        }

        [HttpPost("catalog/save")]
        public async Task<IActionResult> SaveCatalog(
            [FromBody] PermissionCatalogUpdateDto model)
        {
            var result = await _permissionService.SavePermissionCatalogAsync(model);

            return result.IsSuccess
                ? Ok(ApiResponseDto<string>.Ok(null, result.Message))
                : BadRequest(ApiResponseDto<string>.Error(result.Message ?? "Failed."));
        }

        #endregion

        #region Permission Group Management

        [HttpGet("groups")]
        public async Task<IActionResult> Groups()
        {
            var result = await _permissionService.GetPermissionGroupsAsync();

            return result.IsSuccess
                ? Ok(ApiResponseDto<IEnumerable<PermissionGroupDto>>.Ok(result.Data))
                : BadRequest(ApiResponseDto<IEnumerable<PermissionGroupDto>>.Error(
                    result.Message ?? "Failed."));
        }

        [HttpGet("groups/getbyid/{id}")]
        public async Task<IActionResult> GroupByID(int id)
        {
            var result = await _permissionService.GetPermissionGroupByIDAsync(id);

            return result.IsSuccess
                ? Ok(ApiResponseDto<PermissionGroupDto>.Ok(result.Data))
                : BadRequest(ApiResponseDto<PermissionGroupDto>.Error(
                    result.Message ?? "Failed."));
        }

        [HttpPost("groups/save")]
        public async Task<IActionResult> SaveGroup([FromBody] PermissionGroupManageDto model)
        {
            var result = await _permissionService.SavePermissionGroupAsync(model);

            return result.IsSuccess
                ? Ok(ApiResponseDto<PermissionGroupDto>.Ok(result.Data, "Permission group saved successfully."))
                : BadRequest(ApiResponseDto<PermissionGroupDto>.Error(result.Message ?? "Failed."));
        }

        [HttpPost("groups/deactivate/{id}")]
        public async Task<IActionResult> DeactivateGroup(int id)
        {
            var result = await _permissionService.DeactivatePermissionGroupAsync(id);

            return result.IsSuccess
                ? Ok(ApiResponseDto<string>.Ok(null, result.Message))
                : BadRequest(ApiResponseDto<string>.Error(result.Message ?? "Failed."));
        }

        [HttpGet("groups/permissions/{id}")]
        public async Task<IActionResult> GroupPermissions(int id)
        {
            var result = await _permissionService.GetGroupPermissionsAsync(id);

            return result.IsSuccess
                ? Ok(ApiResponseDto<IEnumerable<PermissionCatalogDto>>.Ok(result.Data))
                : BadRequest(ApiResponseDto<IEnumerable<PermissionCatalogDto>>.Error(
                    result.Message ?? "Failed."));
        }

        [HttpPost("groups/assignpermissions")]
        public async Task<IActionResult> AssignPermissionsToGroup(
            [FromBody] PermissionGroupAssignDto model)
        {
            var result = await _permissionService.AssignPermissionsToGroupAsync(model);

            return result.IsSuccess
                ? Ok(ApiResponseDto<string>.Ok(null, result.Message))
                : BadRequest(ApiResponseDto<string>.Error(result.Message ?? "Failed."));
        }

        #endregion

        #region User Permission Group Management

        [HttpGet("usergroups/{userId}")]
        public async Task<IActionResult> UserGroups(string userId)
        {
            var result = await _permissionService.GetUserPermissionGroupsAsync(userId);

            return result.IsSuccess
                ? Ok(ApiResponseDto<IEnumerable<UserPermissionGroupDto>>.Ok(result.Data))
                : BadRequest(ApiResponseDto<IEnumerable<UserPermissionGroupDto>>.Error(
                    result.Message ?? "Failed."));
        }

        //[HttpPost("assignusergroups")]
        //public async Task<IActionResult> AssignUserGroups(
        //    [FromBody] UserPermissionGroupAssignDto model)
        //{
        //    var result = await _permissionService.AssignGroupsToUserAsync(model);

        //    return result.IsSuccess
        //        ? Ok(ApiResponseDto<string>.Ok(null, result.Message))
        //        : BadRequest(ApiResponseDto<string>.Error(result.Message ?? "Failed."));
        //}

        [HttpGet("getuserpermissionsummary/{userId}")]
        public async Task<IActionResult> UserPermissionSummary(string userId)
        {
            var result = await _permissionService.GetUserPermissionSummaryAsync(userId);

            return result.IsSuccess
                ? Ok(ApiResponseDto<UserPermissionSummaryDto>.Ok(result.Data))
                : BadRequest(ApiResponseDto<UserPermissionSummaryDto>.Error(result.Message ?? "Failed."));
        }

        [HttpPost("assignuseraccess")]
        public async Task<IActionResult> AssignUserAccess([FromBody] UserAccessAssignDto model)
        {
            var result = await _permissionService.AssignUserAccessAsync(model);

            return result.IsSuccess
                ? Ok(ApiResponseDto<string>.Ok(null, result.Message))
                : BadRequest(ApiResponseDto<string>.Error(result.Message ?? "Failed."));
        }
        #endregion

        #region Menu Management

        [HttpGet("menu/items")]
        public async Task<IActionResult> MenuItems([FromQuery] string context = "Admin")
        {
            var result = await _menuService.GetMenuItemsAsync(context);

            return result.IsSuccess
                ? Ok(ApiResponseDto<List<MenuItemAdminDto>>.Ok(result.Data ?? new List<MenuItemAdminDto>()))
                : BadRequest(ApiResponseDto<List<MenuItemAdminDto>>.Error(result.Message ?? "Failed."));
        }

        [HttpPost("menu/save")]
        public async Task<IActionResult> SaveMenuItem([FromBody] MenuItemAdminDto model)
        {
            var result = await _menuService.SaveMenuItemAsync(model);

            return result.IsSuccess
                ? Ok(ApiResponseDto<string>.Ok(null, result.Message))
                : BadRequest(ApiResponseDto<string>.Error(result.Message ?? "Failed."));
        }

        [HttpPost("menu/delete/{id}")]
        public async Task<IActionResult> DeleteMenuItem(int id)
        {
            var result = await _menuService.DeleteMenuItemAsync(id);

            return result.IsSuccess
                ? Ok(ApiResponseDto<string>.Ok(null, result.Message))
                : BadRequest(ApiResponseDto<string>.Error(result.Message ?? "Failed."));
        }

        #endregion

        #region Default Permissions
        [HttpGet("roledefaults")]
        public async Task<IActionResult> RoleDefaults()
        {
            var result = await _permissionService.GetRoleDefaultsAsync();

            return result.IsSuccess
                ? Ok(ApiResponseDto<List<RoleDefaultDto>>.Ok(result.Data ?? new List<RoleDefaultDto>()))
                : BadRequest(ApiResponseDto<List<RoleDefaultDto>>.Error(result.Message ?? "Failed."));
        }

        [HttpPost("roledefaults/save")]
        public async Task<IActionResult> SaveRoleDefaults([FromBody] RoleDefaultSaveDto model)
        {
            var result = await _permissionService.SaveRoleDefaultsAsync(model);

            return result.IsSuccess
                ? Ok(ApiResponseDto<string>.Ok(null, result.Message))
                : BadRequest(ApiResponseDto<string>.Error(result.Message ?? "Failed."));
        }
        #endregion
    }
}
