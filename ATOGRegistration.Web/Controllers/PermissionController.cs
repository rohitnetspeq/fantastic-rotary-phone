using ATOGRegistration.Application.Helpers;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ATOGRegistration.Application.DTOs;
using ATOGRegistration.Application.DTOs.PermissionMatrix;
using ATOGRegistration.Http.Abstractions;
using ATOGRegistration.Shared.Models;
using ATOGRegistration.Web.Services;
using ATOGRegistration.Web.Services.Menu;
using ATOGRegistration.Web.Services.Permission;

namespace ATOGRegistration.Web.Controllers
{
    [Authorize]
    [RequirePermission(PlatformPermissions.Manage)]
    public class PermissionController : Controller
    {
        private readonly IHttpService _httpService;
        private readonly IUserPermissions _userPermissions;
        private readonly IMenuProvider _menuProvider;

        public PermissionController(IHttpService httpService, IUserPermissions userPermissions, IMenuProvider menuProvider)
        {
            _httpService = httpService;
            _userPermissions = userPermissions;
            _menuProvider = menuProvider;
        }

        // Permission catalog page
        public async Task<IActionResult> Index()
        {
            var permissionResponse = await _httpService.GetAsync<ApiResponseDto<IEnumerable<AppPermissionListItemDto>>>(
                "api/permission/list"
            );

            var catalogResponse = await _httpService.GetAsync<ApiResponseDto<IEnumerable<PermissionCatalogDto>>>("api/permission/catalog");

            var endpoints = permissionResponse?.Data?.ToList() ?? new List<AppPermissionListItemDto>();

            var catalog = catalogResponse?.Data?.ToList() ?? new List<PermissionCatalogDto>();

            var model = catalog
                .Select(c => new PermissionCatalogListItemWebDto
                {
                    Catalog = c,

                    Endpoints = endpoints.Where(e => e.PermissionKey == c.PermissionKey).ToList(),
                })
                .OrderBy(x => x.Catalog.ModuleName)
                .ThenBy(x => x.Catalog.SortOrder)
                .ThenBy(x => x.Catalog.DisplayName)
                .ToList();

            return View(model);
        }

        // Save catalog changes
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SaveCatalog([FromBody] PermissionCatalogDto model)
        {
            if (string.IsNullOrWhiteSpace(model.DisplayName))
            {
                return Json(new { success = false, message = "Display name is required." });
            }

            var response = await _httpService.PostAsync<ApiResponseDto<string>>("api/permission/catalog/save", model);

            if (response == null || !response.Success)
            {
                return Json(new { success = false, message = response?.Message ?? "Unable to save permission catalog." });
            }

            return Json(new { success = true, message = response.Message ?? "Permission catalog updated successfully." });
        }

        public async Task<IActionResult> Users()
        {
            var response = await _httpService.GetAsync<ApiResponseDto<IEnumerable<UserViewDto>>>("api/account/users");

            var payload = response?.Data ?? new List<UserViewDto>();

            return View(payload);
        }

        [HttpGet]
        public async Task<IActionResult> ManageUserPermission(string id)
        {
            var userResponse = await _httpService.GetAsync<ApiResponseDto<UserViewDto>>($"api/account/userbyid/{id}");

            if (userResponse?.Data == null)
            {
                TempData["Type"] = "error";
                TempData["Message"] = "User not found.";
                return RedirectToAction(nameof(Users));
            }

            var keyGroupsResponse = await _httpService.GetAsync<ApiResponseDto<List<AppPermissionKeyGroupDto>>>(
                "api/permission/groupbykey"
            );

            var catalogResponse = await _httpService.GetAsync<ApiResponseDto<IEnumerable<PermissionCatalogDto>>>("api/permission/catalog");

            var summaryResponse = await _httpService.GetAsync<ApiResponseDto<UserPermissionSummaryDto>>(
                $"api/permission/getuserpermissionsummary/{id}"
            );

            var groupsResponse = await _httpService.GetAsync<ApiResponseDto<IEnumerable<UserPermissionGroupDto>>>(
                $"api/permission/usergroups/{id}"
            );

            var catalog = catalogResponse?.Data?.ToList() ?? new List<PermissionCatalogDto>();
            var summary = summaryResponse?.Data ?? new UserPermissionSummaryDto();

            var directKeys = new HashSet<string>(summary.DirectKeys, StringComparer.OrdinalIgnoreCase);

            var viaGroups = summary
                .GroupKeys.GroupBy(x => x.PermissionKey, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(
                    g => g.Key,
                    g => g.Select(x => x.GroupName).Distinct().OrderBy(n => n).ToList(),
                    StringComparer.OrdinalIgnoreCase
                );

            var permissions = keyGroupsResponse?.Data ?? new List<AppPermissionKeyGroupDto>();

            foreach (var item in permissions)
            {
                // Direct permissions only. Group-granted keys are shown as a badge instead.
                item.UserHasPermission = directKeys.Contains(item.PermissionKey);

                var catalogItem = catalog.FirstOrDefault(x =>
                    string.Equals(x.PermissionKey, item.PermissionKey, StringComparison.OrdinalIgnoreCase)
                );

                item.DisplayName = catalogItem?.DisplayName ?? item.PermissionKey;
                item.BusinessDescription = catalogItem?.BusinessDescription;
                item.ViaGroups = viaGroups.TryGetValue(item.PermissionKey, out var names) ? names : new List<string>();
            }

            var model = new UserAppPermissionManageWebDto
            {
                UserDetails = userResponse.Data,
                Groups = groupsResponse?.Data?.ToList() ?? new List<UserPermissionGroupDto>(),
                Permissions = permissions.OrderBy(x => x.PermissionKey).ToList(),
            };

            return View(model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ManageUserPermission(UserAppPermissionManageWebDto model)
        {
            var userId = model.UserDetails!.UserId;

            var sendModel = new UserAccessAssignDto
            {
                UserId = userId,
                GroupIDs = model.Groups.Where(x => x.UserHasGroup).Select(x => x.GroupID).Distinct().ToList(),
                PermissionKeys = model
                    .Permissions.Where(x => x.UserHasPermission)
                    .Select(x => x.PermissionKey)
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList(),
                GrantedBy = User.FindFirstValue(ClaimTypes.NameIdentifier),
            };

            var response = await _httpService.PostAsync<ApiResponseDto<string>>("api/permission/assignuseraccess", sendModel);

            if (response?.Success == true)
            {
                _userPermissions.Invalidate(userId);
            }

            TempData["Type"] = response?.Success == true ? "success" : "error";
            TempData["Message"] =
                response?.Success == true ? "User access updated successfully." : response?.Message ?? "Unable to update user access.";

            // success -> back to the list, failure -> reload this page
            return response?.Success == true
                ? RedirectToAction(nameof(Users))
                : RedirectToAction(nameof(ManageUserPermission), new { id = userId });
        }

        #region Permission Group Management
        [HttpGet]
        public async Task<IActionResult> Groups()
        {
            var response = await _httpService.GetAsync<ApiResponseDto<IEnumerable<PermissionGroupDto>>>("api/Permission/groups");

            var model = response?.Data ?? new List<PermissionGroupDto>();

            return View(model);
        }

        [HttpGet]
        public async Task<IActionResult> ManageGroup(int? id)
        {
            var model = new PermissionGroupManageWebDto();

            if (id.HasValue)
            {
                var groupResponse = await _httpService.GetAsync<ApiResponseDto<PermissionGroupManageDto>>(
                    $"api/permission/groups/getbyid/{id.Value}"
                );

                if (groupResponse?.Data == null)
                    return NotFound();

                model.Group = groupResponse.Data;

                var assignedResponse = await _httpService.GetAsync<ApiResponseDto<IEnumerable<PermissionCatalogDto>>>(
                    $"api/permission/groups/permissions/{id.Value}"
                );

                var assignedKeys = new HashSet<string>(
                    assignedResponse?.Data?.Select(x => x.PermissionKey) ?? Enumerable.Empty<string>(),
                    StringComparer.OrdinalIgnoreCase
                );

                var catalogResponse = await _httpService.GetAsync<ApiResponseDto<IEnumerable<PermissionCatalogDto>>>(
                    "api/permission/catalog"
                );

                model.Permissions =
                    catalogResponse
                        ?.Data?.Where(x => x.IsActive)
                        .Select(x =>
                        {
                            x.UserHasPermission = assignedKeys.Contains(x.PermissionKey, StringComparer.OrdinalIgnoreCase);

                            return x;
                        })
                        .ToList() ?? new List<PermissionCatalogDto>();
            }
            else
            {
                model.Group = new PermissionGroupManageDto { IsActive = true };

                var catalogResponse = await _httpService.GetAsync<ApiResponseDto<IEnumerable<PermissionCatalogDto>>>(
                    "api/permission/catalog"
                );

                model.Permissions =
                    catalogResponse
                        ?.Data?.Where(x => x.IsActive)
                        .Select(x =>
                        {
                            x.UserHasPermission = false;
                            return x;
                        })
                        .ToList() ?? new List<PermissionCatalogDto>();
            }

            return View(model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ManageGroup(PermissionGroupManageWebDto model)
        {
            if (!ModelState.IsValid)
            {
                return View(model);
            }

            model.Group.ModifiedBy = User.Identity?.Name;

            // STEP 1: Save Permission Group
            var groupResponse = await _httpService.PostAsync<ApiResponseDto<PermissionGroupDto>>("api/permission/groups/save", model.Group);

            if (groupResponse?.Success != true || groupResponse.Data == null)
            {
                TempData["Type"] = "error";
                TempData["Message"] = groupResponse?.Message ?? "Unable to save permission group.";

                return View(model);
            }

            var groupId = groupResponse.Data.GroupID;

            // STEP 2: Assign Selected Permissions
            var selectedPermissionKeys =
                model
                    .Permissions?.Where(x => x.UserHasPermission)
                    .Select(x => x.PermissionKey)
                    .Where(x => !string.IsNullOrWhiteSpace(x))
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList() ?? new List<string>();

            var assignModel = new PermissionGroupAssignDto
            {
                GroupID = groupId,
                PermissionKeys = selectedPermissionKeys,
                ModifiedBy = User.Identity?.Name,
            };

            var assignResponse = await _httpService.PostAsync<ApiResponseDto<string>>(
                "api/permission/groups/assignpermissions",
                assignModel
            );

            if (assignResponse?.Success != true)
            {
                TempData["Type"] = "error";
                TempData["Message"] =
                    $"Group created successfully, but permission assignment failed. " + $"{assignResponse?.Message ?? "Please try again."}";

                model.Group.GroupID = groupId;
                ModelState.Remove("Group.GroupID"); // otherwise the hidden field re-renders the old value (0)
                return View(model);
            }

            // STEP 3: Successful Completion
            TempData["Type"] = "success";
            TempData["Message"] = "Permission group and features saved successfully.";

            return RedirectToAction(nameof(Groups));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeactivateGroup(int id)
        {
            var response = await _httpService.PostAsync<ApiResponseDto<string>>($"api/Permission/groups/deactivate/{id}", new { });

            TempData["Type"] = response?.Success == true ? "success" : "error";

            TempData["Message"] =
                response?.Message
                ?? (response?.Success == true ? "Permission group deactivated." : "Unable to deactivate permission group.");

            return RedirectToAction(nameof(Groups));
        }

        public async Task<IActionResult> ManageGroupPermissions(int id)
        {
            var groupResponse = await _httpService.GetAsync<ApiResponseDto<PermissionGroupManageDto>>(
                $"api/Permission/groups/getbyid/{id}"
            );

            if (groupResponse?.Data == null)
            {
                TempData["Type"] = "error";
                TempData["Message"] = "Permission group not found.";

                return RedirectToAction(nameof(Groups));
            }

            var permissionsResponse = await _httpService.GetAsync<ApiResponseDto<IEnumerable<PermissionCatalogDto>>>(
                $"api/Permission/groups/permissions/{id}"
            );

            PermissionGroupManageWebDto model = new()
            {
                Group = groupResponse.Data,
                Permissions = permissionsResponse?.Data?.ToList() ?? new List<PermissionCatalogDto>(),
            };

            return View(model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ManageGroupPermissions(PermissionGroupManageWebDto model)
        {
            var selectedPermissionKeys = model.Permissions.Where(x => x.UserHasPermission).Select(x => x.PermissionKey).Distinct().ToList();

            PermissionGroupAssignDto sendModel = new()
            {
                GroupID = model.Group.GroupID,
                PermissionKeys = selectedPermissionKeys,
                ModifiedBy = User.FindFirstValue(ClaimTypes.NameIdentifier),
            };

            var response = await _httpService.PostAsync<ApiResponseDto<string>>("api/Permission/groups/assignpermissions", sendModel);

            TempData["Type"] = response?.Success == true ? "success" : "error";

            TempData["Message"] =
                response?.Message
                ?? (response?.Success == true ? "Group permissions updated successfully." : "Unable to update group permissions.");

            return RedirectToAction(nameof(Groups));
        }

        //public async Task<IActionResult> ManageUserGroups(string id)
        //{
        //    var userResponse =
        //        await _httpService.GetAsync<ApiResponseDto<UserViewDto>>(
        //            $"api/account/userbyid/{id}");

        //    if (userResponse?.Data == null)
        //    {
        //        TempData["Type"] = "error";
        //        TempData["Message"] = "User not found.";

        //        return RedirectToAction(nameof(Users));
        //    }

        //    var groupsResponse =
        //        await _httpService.GetAsync<ApiResponseDto<IEnumerable<UserPermissionGroupDto>>>(
        //            $"api/Permission/usergroups/{id}");

        //    UserPermissionGroupManageWebDto model = new()
        //    {
        //        UserDetails = userResponse.Data,
        //        Groups = groupsResponse?.Data?.ToList()
        //            ?? new List<UserPermissionGroupDto>()
        //    };

        //    return View(model);
        //}

        //[HttpPost]
        //[ValidateAntiForgeryToken]
        //public async Task<IActionResult> ManageUserGroups(UserPermissionGroupManageWebDto model)
        //{
        //    var selectedGroupIDs = model.Groups
        //        .Where(x => x.UserHasGroup)
        //        .Select(x => x.GroupID)
        //        .Distinct()
        //        .ToList();

        //    UserPermissionGroupAssignDto sendModel = new()
        //    {
        //        UserId = model.UserDetails!.UserId,
        //        GroupIDs = selectedGroupIDs,
        //        GrantedBy = User.FindFirstValue(ClaimTypes.NameIdentifier)
        //    };

        //    var response =
        //        await _httpService.PostAsync<ApiResponseDto<string>>(
        //            "api/Permission/assignusergroups",
        //            sendModel);

        //    TempData["Type"] = response?.Success == true ? "success" : "error";

        //    TempData["Message"] = response?.Message
        //        ?? (response?.Success == true
        //            ? "User groups updated successfully."
        //            : "Unable to update user groups.");

        //    return RedirectToAction(nameof(Users));
        //}
        #endregion

        #region Menu Management

        [HttpGet]
        public async Task<IActionResult> Menu(string? context)
        {
            context = MenuContexts.All.FirstOrDefault(c => c.Equals(context, StringComparison.OrdinalIgnoreCase)) ?? MenuContexts.All[0];

            var itemsResponse = await _httpService.GetAsync<ApiResponseDto<List<MenuItemAdminDto>>>(
                $"api/permission/menu/items?context={context}"
            );

            var catalogResponse = await _httpService.GetAsync<ApiResponseDto<IEnumerable<PermissionCatalogDto>>>("api/permission/catalog");

            var model = new MenuAdminWebDto
            {
                Context = context,
                Contexts = MenuContexts.All.ToList(),
                Items = itemsResponse?.Data ?? new List<MenuItemAdminDto>(),
                Keys = (catalogResponse?.Data ?? Enumerable.Empty<PermissionCatalogDto>())
                    .OrderBy(k => k.ModuleName)
                    .ThenBy(k => k.PermissionKey)
                    .ToList(),
            };

            return View(model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SaveMenuItem([FromBody] MenuItemAdminDto model)
        {
            var response = await _httpService.PostAsync<ApiResponseDto<string>>("api/permission/menu/save", model);

            if (response?.Success != true)
            {
                return Json(new { success = false, message = response?.Message ?? "Unable to save menu item." });
            }

            _menuProvider.Invalidate();
            return Json(new { success = true, message = response.Message ?? "Menu item saved." });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteMenuItem(int id)
        {
            var response = await _httpService.PostAsync<ApiResponseDto<string>>($"api/permission/menu/delete/{id}", new { });

            if (response?.Success != true)
            {
                return Json(new { success = false, message = response?.Message ?? "Unable to delete menu item." });
            }

            _menuProvider.Invalidate();
            return Json(new { success = true, message = response.Message ?? "Menu item deleted." });
        }

        #endregion

        #region Default Permissions
        [HttpGet]
        public async Task<IActionResult> RoleDefaults()
        {
            var rolesResponse = await _httpService.GetAsync<ApiResponseDto<List<RoleDefaultDto>>>(
                "api/permission/roledefaults");
            var groupsResponse = await _httpService.GetAsync<ApiResponseDto<IEnumerable<PermissionGroupDto>>>(
                "api/permission/groups");

            var model = new RoleDefaultsWebDto
            {
                Roles = rolesResponse?.Data ?? new List<RoleDefaultDto>(),
                Groups = (groupsResponse?.Data ?? Enumerable.Empty<PermissionGroupDto>())
                    .Where(g => g.IsActive)
                    .OrderBy(g => g.GroupName)
                    .ToList()
            };

            return View(model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SaveRoleDefaults([FromBody] RoleDefaultSaveDto model)
        {
            model.ModifiedBy = User.Identity?.Name;

            var response = await _httpService.PostAsync<ApiResponseDto<string>>(
                "api/permission/roledefaults/save", model);

            return response?.Success == true
                ? Json(new { success = true, message = response.Message ?? "Role defaults saved." })
                : Json(new { success = false, message = response?.Message ?? "Unable to save role defaults." });
        }
        #endregion
    }
}
