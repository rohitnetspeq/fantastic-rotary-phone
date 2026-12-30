using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ATOGRegistration.Workflow.Data;
using ATOGRegistration.Workflow.Interfaces;
using ATOGRegistration.Workflow.Models.Dtos;
using ATOGRegistration.Workflow.Models.Dtos.Directory;
using ATOGRegistration.Workflow.Models.Entities;
using ATOGRegistration.Workflow.Models.Enums;

namespace ATOGRegistration.Workflow.Services.Directory
{
    /// <summary>
    /// Copies the sign-on server's roles and users into utblWfRoles/Users/UserRoles (Source = Sso). Entries an
    /// administrator added (Source = Local) are never changed. The sign-on server is the source of truth for its
    /// entries: role assignments it no longer returns are removed here.
    /// </summary>
    public class WorkflowDirectorySync : IWorkflowDirectorySync
    {
        private const int MaxPages = 1000;
        private static readonly TimeSpan RunningSyncTimeout = TimeSpan.FromMinutes(15);

        private readonly WorkflowDbContext _db;
        private readonly SsoDirectoryClient _client;
        private readonly SsoDirectoryOptions _options;
        private readonly ILogger<WorkflowDirectorySync> _logger;

        public WorkflowDirectorySync(WorkflowDbContext db, SsoDirectoryClient client, IOptions<SsoDirectoryOptions> options, ILogger<WorkflowDirectorySync> logger)
        {
            _db = db;
            _client = client;
            _options = options.Value;
            _logger = logger;
        }

        public bool IsConfigured => _options.IsConfigured;

        public async Task<WorkflowResult<DirectorySyncDto>> SyncAllAsync(string? startedById, CancellationToken cancellationToken = default)
        {
            if (!IsConfigured)
                return WorkflowResult<DirectorySyncDto>.Fail(WorkflowErrorCode.InvalidState, "No sign-on server is configured (Workflow:Directory:Sso).");

            var runningSince = DateTime.UtcNow - RunningSyncTimeout;
            if (await _db.utblWfDirectorySyncs.AnyAsync(s => s.CompletedOn == null && s.StartedOn > runningSince, cancellationToken))
                return WorkflowResult<DirectorySyncDto>.Fail(WorkflowErrorCode.Conflict, "A sync is already running. Try again in a few minutes.");

            var log = new utblWfDirectorySync { StartedOn = DateTime.UtcNow, StartedById = startedById };
            _db.utblWfDirectorySyncs.Add(log);
            await _db.SaveChangesAsync(cancellationToken);

            try
            {
                var roles = await _client.GetRolesAsync(cancellationToken);
                var users = await GetAllUsersAsync(cancellationToken);

                // An empty answer while users hold sign-on roles is more likely a misconfigured client than reality
                if (users.Count == 0 && await _db.utblWfUserRoles.AnyAsync(ur => ur.Source == WfDirectorySource.Sso, cancellationToken))
                    throw new SsoDirectoryException("The sign-on server returned no users for this application, so nothing was changed. Check the client's roles on the sign-on server.");

                await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken);
                var roleMap = await ApplyRolesAsync(roles, cancellationToken);
                var removed = await ApplyUsersAsync(users, roleMap, fullSync: true, cancellationToken);
                await _db.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);

                log.Success = true;
                log.Roles = roles.Count;
                log.Users = users.Count;
                log.RolesRemoved = removed;
                log.Message = $"{roles.Count} role(s) and {users.Count} user(s) copied from the sign-on server.";
            }
            catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
            {
                _logger.LogWarning(ex, "Directory sync with the sign-on server failed");
                _db.ChangeTracker.Clear();
                _db.Attach(log);
                log.Success = false;
                log.Message = Truncate(ex is TaskCanceledException ? "The sign-on server did not answer in time." : ex.Message);
            }

            log.CompletedOn = DateTime.UtcNow;
            await _db.SaveChangesAsync(CancellationToken.None);

            var dto = ToDto(log);
            return log.Success
                ? WorkflowResult<DirectorySyncDto>.Ok(dto, log.Message)
                : WorkflowResult<DirectorySyncDto>.Fail(WorkflowErrorCode.InvalidState, log.Message ?? "The sync failed.");
        }

        public async Task<WorkflowResult> SyncUserAsync(string userId, CancellationToken cancellationToken = default)
        {
            if (!IsConfigured)
                return WorkflowResult.Fail(WorkflowErrorCode.InvalidState, "No sign-on server is configured (Workflow:Directory:Sso).");

            try
            {
                var user = await _client.GetUserAsync(userId, cancellationToken);
                if (user == null)
                {
                    // Unknown to the server, or no role in this application: drop the sign-on roles only
                    var stale = await _db.utblWfUserRoles.Where(ur => ur.UserId == userId && ur.Source == WfDirectorySource.Sso).ToListAsync(cancellationToken);
                    _db.utblWfUserRoles.RemoveRange(stale);
                    await _db.SaveChangesAsync(cancellationToken);
                    return WorkflowResult.Ok("The user holds no role of this application on the sign-on server.");
                }

                var roleMap = await _db.utblWfRoles.ToDictionaryAsync(r => r.Name, StringComparer.OrdinalIgnoreCase, cancellationToken);
                await ApplyUsersAsync(new List<SsoUser> { user }, roleMap, fullSync: false, cancellationToken);
                await _db.SaveChangesAsync(cancellationToken);
                return WorkflowResult.Ok("User refreshed from the sign-on server.");
            }
            catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
            {
                _logger.LogWarning(ex, "Refreshing user {UserId} from the sign-on server failed", userId);
                _db.ChangeTracker.Clear();
                return WorkflowResult.Fail(WorkflowErrorCode.InvalidState, ex is TaskCanceledException ? "The sign-on server did not answer in time." : ex.Message);
            }
        }

        public async Task SignInAsync(DirectorySignIn signIn, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(signIn.UserId))
                return;

            try
            {
                var user = await _db.utblWfUsers.FirstOrDefaultAsync(u => u.Id == signIn.UserId, cancellationToken);
                if (user == null)
                {
                    user = new utblWfUser
                    {
                        Id = signIn.UserId,
                        Source = IsConfigured ? WfDirectorySource.Sso : WfDirectorySource.Local,
                        CreatedOn = DateTime.UtcNow
                    };
                    _db.utblWfUsers.Add(user);
                }

                user.DisplayName = FirstNonEmpty(signIn.DisplayName, user.DisplayName, signIn.Email, signIn.UserId)!;
                user.Email = FirstNonEmpty(signIn.Email, user.Email);
                user.Mobile = FirstNonEmpty(signIn.Mobile, user.Mobile);
                user.LastSignInOn = DateTime.UtcNow;
                await _db.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateException ex)
            {
                // e.g. two sign-ins of the same new user at once: the other one created the row
                _logger.LogInformation(ex, "Recording the sign-in of {UserId} in the workflow directory failed", signIn.UserId);
                _db.ChangeTracker.Clear();
            }

            if (IsConfigured)
                await SyncUserAsync(signIn.UserId, cancellationToken);
        }

        // ------------------------------------------------------------------ apply

        private async Task<List<SsoUser>> GetAllUsersAsync(CancellationToken cancellationToken)
        {
            var pageSize = Math.Clamp(_options.PageSize, 10, 1000);
            var users = new List<SsoUser>();
            for (var page = 1; page <= MaxPages; page++)
            {
                var result = await _client.GetUsersAsync(page, pageSize, cancellationToken);
                users.AddRange(result.Items.Where(u => !string.IsNullOrWhiteSpace(u.UserId)));
                if (result.Items.Count < pageSize || users.Count >= result.TotalCount)
                    break;
            }

            // A user moved between pages while paging appears twice; keep the last copy
            return users.GroupBy(u => u.UserId).Select(g => g.Last()).ToList();
        }

        /// <summary>Upserts the server's roles by name; sign-on roles it no longer has are deactivated.</summary>
        private async Task<Dictionary<string, utblWfRole>> ApplyRolesAsync(List<SsoRole> roles, CancellationToken cancellationToken)
        {
            var now = DateTime.UtcNow;
            var existing = await _db.utblWfRoles.ToDictionaryAsync(r => r.Name, StringComparer.OrdinalIgnoreCase, cancellationToken);
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var role in roles.Where(r => !string.IsNullOrWhiteSpace(r.Name)))
            {
                var name = role.Name.Trim();
                seen.Add(name);
                if (!existing.TryGetValue(name, out var entity))
                {
                    entity = new utblWfRole { Name = name, CreatedOn = now };
                    _db.utblWfRoles.Add(entity);
                    existing[name] = entity;
                }

                // The server owns a role of the same name from now on
                entity.Source = WfDirectorySource.Sso;
                entity.ExternalId = role.RoleId;
                entity.Description = role.Description;
                entity.IsActive = role.IsActive;
                entity.LastSyncedOn = now;
            }

            foreach (var entity in existing.Values.Where(r => r.Source == WfDirectorySource.Sso && !seen.Contains(r.Name)))
                entity.IsActive = false;

            return existing;
        }

        /// <summary>
        /// Upserts users and replaces their sign-on role assignments. On a full sync, users the server no longer lists
        /// lose their sign-on assignments. Returns how many users that happened to.
        /// </summary>
        private async Task<int> ApplyUsersAsync(List<SsoUser> users, Dictionary<string, utblWfRole> roleMap, bool fullSync, CancellationToken cancellationToken)
        {
            var now = DateTime.UtcNow;
            var ids = users.Select(u => u.UserId).ToList();
            var existingUsers = fullSync
                ? await _db.utblWfUsers.Include(u => u.Roles).ToListAsync(cancellationToken)
                : await _db.utblWfUsers.Include(u => u.Roles).Where(u => ids.Contains(u.Id)).ToListAsync(cancellationToken);
            var byId = existingUsers.ToDictionary(u => u.Id);

            foreach (var sso in users)
            {
                if (!byId.TryGetValue(sso.UserId, out var user))
                {
                    user = new utblWfUser { Id = sso.UserId, CreatedOn = now };
                    _db.utblWfUsers.Add(user);
                    byId[user.Id] = user;
                }

                user.Source = WfDirectorySource.Sso;
                user.DisplayName = FirstNonEmpty(sso.FullName, user.DisplayName, sso.Email, sso.UserId)!;
                user.Email = sso.Email;
                user.Mobile = sso.PhoneNumber;
                user.IsActive = sso.IsActive;
                user.LastSyncedOn = now;

                var wanted = new List<utblWfRole>();
                foreach (var name in sso.Roles.Where(n => !string.IsNullOrWhiteSpace(n)).Select(n => n.Trim()).Distinct(StringComparer.OrdinalIgnoreCase))
                {
                    if (!roleMap.TryGetValue(name, out var role))
                    {
                        // A role the full sync has not seen yet (single-user refresh): create it
                        role = new utblWfRole { Name = name, Source = WfDirectorySource.Sso, IsActive = true, CreatedOn = now, LastSyncedOn = now };
                        _db.utblWfRoles.Add(role);
                        roleMap[name] = role;
                    }
                    wanted.Add(role);
                }

                SetSsoRoles(user, wanted, now);
            }

            if (!fullSync)
                return 0;

            var listed = new HashSet<string>(ids);
            var removed = 0;
            foreach (var user in existingUsers.Where(u => !listed.Contains(u.Id) && u.Roles.Any(r => r.Source == WfDirectorySource.Sso)))
            {
                SetSsoRoles(user, new List<utblWfRole>(), now);
                removed++;
            }
            return removed;
        }

        private void SetSsoRoles(utblWfUser user, List<utblWfRole> wanted, DateTime now)
        {
            foreach (var assignment in user.Roles.Where(ur => ur.Source == WfDirectorySource.Sso && !wanted.Any(r => SameRole(r, ur))).ToList())
            {
                user.Roles.Remove(assignment);
                _db.utblWfUserRoles.Remove(assignment);
            }

            foreach (var role in wanted.Where(r => !user.Roles.Any(ur => SameRole(r, ur))))
            {
                // An administrator's own assignment of the same role stays as it is
                user.Roles.Add(new utblWfUserRole { UserId = user.Id, Role = role, RoleId = role.Id, Source = WfDirectorySource.Sso, CreatedOn = now });
            }
        }

        private static bool SameRole(utblWfRole role, utblWfUserRole assignment) =>
            role.Id != 0 ? assignment.RoleId == role.Id : ReferenceEquals(assignment.Role, role);

        private static string? FirstNonEmpty(params string?[] values) => values.FirstOrDefault(v => !string.IsNullOrWhiteSpace(v))?.Trim();

        private static string Truncate(string message) => message.Length > 2000 ? message[..2000] : message;

        internal static DirectorySyncDto ToDto(utblWfDirectorySync log) => new()
        {
            StartedOn = log.StartedOn,
            CompletedOn = log.CompletedOn,
            Success = log.Success,
            Roles = log.Roles,
            Users = log.Users,
            RolesRemoved = log.RolesRemoved,
            Message = log.Message
        };
    }
}
