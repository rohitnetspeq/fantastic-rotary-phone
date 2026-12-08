namespace ATOGRegistration.Web.Services.Permission
{
    /// <summary>
    /// The current web user's permissions, for menus, buttons and page checks.
    /// A null or empty key means "no restriction", so it always returns true.
    /// </summary>
    public interface IUserPermissions
    {
        /// <summary>True when the user is in the "ATOGRegistration SuperAdmin" role (passes every check).</summary>
        bool IsSuperAdmin { get; }

        Task<bool> HasAsync(string? permissionKey);

        /// <summary>True if the user has at least one of the keys (or no keys were given).</summary>
        Task<bool> HasAnyAsync(IEnumerable<string>? permissionKeys);

        /// <summary>All keys the user holds. Empty for ATOGRegistration SuperAdmin; check IsSuperAdmin first.</summary>
        Task<IReadOnlyCollection<string>> GetAllAsync();

        /// <summary>Drops this web instance's short cache for one user so changes apply at once.</summary>
        void Invalidate(string userId);
    }
}