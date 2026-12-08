using Microsoft.EntityFrameworkCore;
using ATOGRegistration.Application.DTOs;
using ATOGRegistration.Application.Interfaces;
using ATOGRegistration.Domain.Entities;
using ATOGRegistration.Infrastructure.Data;
using ATOGRegistration.Shared.Models;
using System.Text.Json;

namespace ATOGRegistration.Infrastructure.Services
{
    /// <summary>Autosaved answers of forms being filled in, one row per user and scope (utblFormAutosaves).</summary>
    public class FormAutosaveService : IFormAutosaveService
    {
        /// <summary>Drafts nobody came back to are removed after this long.</summary>
        private static readonly TimeSpan KeepFor = TimeSpan.FromDays(30);

        private readonly ApplicationDbContext _context;

        public FormAutosaveService(ApplicationDbContext context)
        {
            _context = context;
        }

        public async Task<FormAutosaveDto?> GetAsync(string userId, string scope)
        {
            var cutoff = DateTime.UtcNow - KeepFor;
            return await _context.utblFormAutosaves
                .AsNoTracking()
                .Where(a => a.UserId == userId && a.Scope == scope && a.SavedOn >= cutoff)
                .Select(a => new FormAutosaveDto { Scope = a.Scope, DataJson = a.DataJson, SavedOn = a.SavedOn })
                .FirstOrDefaultAsync();
        }

        public async Task<Result> SaveAsync(string userId, string scope, string dataJson)
        {
            if (dataJson.Length > FormAutosaveScope.MaxChars)
                return Result.Fail("The form is too large to autosave.");
            if (dataJson.Contains(";base64,", StringComparison.OrdinalIgnoreCase))
                return Result.Fail("Files still being uploaded are not autosaved.");
            try
            {
                using var parsed = JsonDocument.Parse(dataJson);
                if (parsed.RootElement.ValueKind != JsonValueKind.Object)
                    return Result.Fail("The answers are not valid.");
            }
            catch (JsonException)
            {
                return Result.Fail("The answers are not valid.");
            }

            var now = DateTime.UtcNow;
            var draft = await _context.utblFormAutosaves.FirstOrDefaultAsync(a => a.UserId == userId && a.Scope == scope);
            if (draft == null)
            {
                _context.utblFormAutosaves.Add(new utblFormAutosave { UserId = userId, Scope = scope, DataJson = dataJson, SavedOn = now });
                // A new draft is a good moment to forget this user's abandoned ones
                var cutoff = now - KeepFor;
                await _context.utblFormAutosaves.Where(a => a.UserId == userId && a.SavedOn < cutoff).ExecuteDeleteAsync();
            }
            else
            {
                draft.DataJson = dataJson;
                draft.SavedOn = now;
            }

            try
            {
                await _context.SaveChangesAsync();
            }
            catch (DbUpdateException)
            {
                // Two tabs created the same draft at once: the other one's save stands, the next autosave updates it
                return Result.Succeed();
            }
            return Result.Succeed();
        }

        public async Task<Result> DiscardAsync(string userId, string scope)
        {
            await _context.utblFormAutosaves.Where(a => a.UserId == userId && a.Scope == scope).ExecuteDeleteAsync();
            return Result.Succeed();
        }
    }
}
