using Microsoft.EntityFrameworkCore;
using ATOGRegistration.Application.Interfaces.Permission;
using ATOGRegistration.Infrastructure.Data;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace ATOGRegistration.Infrastructure.Services.Permission
{
    /// <summary>
    /// Reads roles from the ASP.NET Identity tables of this project's own database.
    /// </summary>
    public class IdentityUserRoleProvider : IUserRoleProvider
    {
        private readonly ApplicationDbContext _context;

        public IdentityUserRoleProvider(ApplicationDbContext context)
        {
            _context = context;
        }

        public async Task<List<string>> GetRolesAsync(string userId)
        {
            return await (
                from ur in _context.UserRoles
                join r in _context.Roles on ur.RoleId equals r.Id
                where ur.UserId == userId && r.Name != null
                select r.Name!
            ).ToListAsync();
        }

        public async Task<List<string>> GetAllRolesAsync()
        {
            return await _context.Roles
                .Where(r => r.Name != null)
                .OrderBy(r => r.Name)
                .Select(r => r.Name!)
                .ToListAsync();
        }
    }
}
