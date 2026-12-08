using ATOGRegistration.Application.DTOs.PermissionMatrix;
using ATOGRegistration.Shared.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Text;
using System.Threading.Tasks;

namespace ATOGRegistration.Application.Interfaces.Permission
{
    public interface IMenuService
    {
        /// <summary>The menu for one context, filtered for the signed-in user.</summary>
        Task<Result<List<MenuItemDto>>> GetUserMenuAsync(string context, ClaimsPrincipal user);

        // ---- ATOGRegistration SuperAdmin management ----
        Task<Result<List<MenuItemAdminDto>>> GetMenuItemsAsync(string context);
        Task<Result> SaveMenuItemAsync(MenuItemAdminDto dto);
        Task<Result> DeleteMenuItemAsync(int menuItemId);
    }
}
