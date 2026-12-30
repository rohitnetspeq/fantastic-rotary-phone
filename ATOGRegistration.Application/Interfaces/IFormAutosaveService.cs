using ATOGRegistration.Application.DTOs;
using ATOGRegistration.Shared.Models;

namespace ATOGRegistration.Application.Interfaces
{
    /// <summary>Autosaved answers of forms being filled in, per user (applicants and officers alike).</summary>
    public interface IFormAutosaveService
    {
        /// <summary>The user's draft for the scope, or null.</summary>
        Task<FormAutosaveDto?> GetAsync(string userId, string scope);

        /// <summary>Creates or replaces the user's draft for the scope.</summary>
        Task<Result> SaveAsync(string userId, string scope, string dataJson);

        /// <summary>Removes the user's draft (after the form was submitted or the action taken).</summary>
        Task<Result> DiscardAsync(string userId, string scope);
    }
}
