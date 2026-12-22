using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace ATOGRegistration.Application.Interfaces.Permission
{
    /// <summary>
    /// Where roles come from when they are NOT in the current request's token,
    /// for example when an admin views another user's access.
    /// Each service supplies its own implementation (Identity tables, an SSO call, ...).
    /// </summary>
    public interface IUserRoleProvider
    {
        /// <summary>The role names held by one user.</summary>
        Task<List<string>> GetRolesAsync(string userId);

        /// <summary>Every role that exists, for the Role Defaults page.</summary>
        Task<List<string>> GetAllRolesAsync();
    }
}
