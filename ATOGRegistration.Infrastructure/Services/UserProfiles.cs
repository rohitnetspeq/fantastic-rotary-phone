using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using ATOGRegistration.Application.Helpers;
using ATOGRegistration.Infrastructure.Data;
using ATOGRegistration.Workflow.Data;

namespace ATOGRegistration.Infrastructure.Services
{
    /// <summary>A person's name and contacts as Sikkim GO gave them.</summary>
    public sealed record UserProfile(string UserId, string Name, string? Email, string? Phone);

    /// <summary>
    /// Name, e-mail and mobile of people by their id (Sikkim GO's sub): the signed-in person's from their Sikkim GO claims,
    /// anyone else's from what Sikkim GO said at their last sign-in (utblUserProfiles), else the workflow directory synced
    /// from Sikkim GO (officers who never signed in). There are no local accounts to read them from.
    /// </summary>
    public class UserProfiles
    {
        private readonly IHttpContextAccessor _http;
        private readonly ApplicationDbContext _db;
        private readonly WorkflowDbContext _directory;

        public UserProfiles(IHttpContextAccessor http, ApplicationDbContext db, WorkflowDbContext directory)
        {
            _http = http;
            _db = db;
            _directory = directory;
        }

        public async Task<UserProfile?> GetAsync(string? userId, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(userId))
                return null;
            return (await GetManyAsync(new[] { userId }, cancellationToken)).GetValueOrDefault(userId);
        }

        public async Task<Dictionary<string, UserProfile>> GetManyAsync(IEnumerable<string> userIds, CancellationToken cancellationToken = default)
        {
            var ids = userIds.Where(id => !string.IsNullOrWhiteSpace(id)).Distinct(StringComparer.Ordinal).ToList();
            var profiles = new Dictionary<string, UserProfile>(StringComparer.Ordinal);

            var user = _http.HttpContext?.User;
            var me = SsoClaims.UserId(user);
            if (me != null && ids.Contains(me))
                profiles[me] = new UserProfile(me,
                    SsoClaims.Value(user, SsoClaims.Name) ?? SsoClaims.Value(user, SsoClaims.PreferredUsername) ?? me,
                    SsoClaims.Value(user, SsoClaims.Email),
                    SsoClaims.Value(user, SsoClaims.PhoneNumber));

            var others = ids.Where(id => !profiles.ContainsKey(id)).ToList();
            if (others.Count > 0)
            {
                var saved = await _db.utblUserProfiles.AsNoTracking()
                    .Where(p => others.Contains(p.UserId))
                    .ToListAsync(cancellationToken);
                foreach (var row in saved)
                    profiles[row.UserId] = new UserProfile(row.UserId, row.Name, row.Email, row.PhoneNumber);
                others = others.Where(id => !profiles.ContainsKey(id)).ToList();
            }
            if (others.Count > 0)
            {
                var rows = await _directory.utblWfUsers.AsNoTracking()
                    .Where(u => others.Contains(u.Id))
                    .Select(u => new { u.Id, u.DisplayName, u.Email, u.Mobile })
                    .ToListAsync(cancellationToken);
                foreach (var row in rows)
                    profiles[row.Id] = new UserProfile(row.Id, string.IsNullOrWhiteSpace(row.DisplayName) ? row.Id : row.DisplayName, row.Email, row.Mobile);
            }
            return profiles;
        }
    }
}
