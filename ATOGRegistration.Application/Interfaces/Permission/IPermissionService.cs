using ATOGRegistration.Application.DTOs.PermissionMatrix;
using ATOGRegistration.Shared.Models;

namespace ATOGRegistration.Application.Interfaces.Permission
{
    public interface IPermissionService
    {
        Task<Result<IEnumerable<AppPermissionListItemDto>>> GetAppEndpointPermissionsAsync();
        Task<Result<AppPermissionListItemDto>> GetAppEndpointPermissionByIDAsync(int id);
        Task<Result> UpdateAppEndpointPermissionAsync(AppPermissionUpdateDto model);
        Task<Result<IEnumerable<AppPermissionListItemDto>>> GetAppEndpointPermissionsByKeyAsync(string permissionKey);
        Task<Result<List<string>>> GetDistinctAppPermissionKeyAsync();
        Task<Result<IEnumerable<AppPermissionKeyGroupDto>>> GetAppPermissionKeyGroupAsync();


        Task<Result<List<string>>> GetUserPermissionsAsync(string userId);
        //Task<Result> AssignPermissionsToUserAsync(UserPermissionManageDto dto);
        Task<Result> RevokePermissionsFromUserAsync(string userId, List<string> permissionKeys);
        Task<Result> HasPermissionAsync(string userId, string permissionKey);

        /// <summary>
        /// Whether the person holds the key (their own keys + their roles' default groups), as the API's permission check
        /// decides: the Super Admin role (given to the roles in Sso:SuperAdminRoles) holds every key.
        /// </summary>
        Task<bool> HoldsAsync(string? userId, IEnumerable<string>? roles, string permissionKey);


        #region Business-Friendly Permission Catalog

        Task<Result<IEnumerable<PermissionCatalogDto>>> GetPermissionCatalogAsync();

        Task<Result> SavePermissionCatalogAsync(PermissionCatalogUpdateDto dto);

        #endregion

        #region Permission Group Management

        Task<Result<IEnumerable<PermissionGroupDto>>> GetPermissionGroupsAsync();

        Task<Result<PermissionGroupDto>> GetPermissionGroupByIDAsync(int groupId);

        Task<Result<PermissionGroupDto>> SavePermissionGroupAsync(PermissionGroupManageDto dto);

        Task<Result> DeactivatePermissionGroupAsync(int groupId);

        Task<Result<IEnumerable<PermissionCatalogDto>>> GetGroupPermissionsAsync(int groupId);

        Task<Result> AssignPermissionsToGroupAsync(PermissionGroupAssignDto dto);

        #endregion

        #region User Permission Group Management

        Task<Result<IEnumerable<UserPermissionGroupDto>>> GetUserPermissionGroupsAsync(string userId);
        //Task<Result> AssignGroupsToUserAsync(UserPermissionGroupAssignDto dto);
        Task<Result<UserPermissionSummaryDto>> GetUserPermissionSummaryAsync(string userId);
        Task<Result> AssignUserAccessAsync(UserAccessAssignDto dto);

        #endregion

        #region Default Permissions
        Task<Result<List<string>>> GetUserPermissionsAsync(string userId, IEnumerable<string>? roles);
        Task<Result<List<RoleDefaultDto>>> GetRoleDefaultsAsync();
        Task<Result> SaveRoleDefaultsAsync(RoleDefaultSaveDto dto);
        #endregion

    }
}
