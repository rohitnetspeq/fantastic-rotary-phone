using Microsoft.Extensions.Options;
using Microsoft.EntityFrameworkCore;
using ATOGRegistration.Workflow.Data;
using ATOGRegistration.Workflow.Interfaces;
using ATOGRegistration.Workflow.Interfaces.Adapters;
using ATOGRegistration.Workflow.Models.Dtos;
using ATOGRegistration.Workflow.Models.Dtos.Adapters;
using ATOGRegistration.Workflow.Models.Dtos.Directory;
using ATOGRegistration.Workflow.Models.Entities;
using ATOGRegistration.Workflow.Models.Enums;
using System.Text.RegularExpressions;

namespace ATOGRegistration.Workflow.Services.Directory
{
    /// <summary>Which directory the host chose (set by AddWorkflowLocalDirectory / AddWorkflowIdentityDirectory).</summary>
    public sealed class WorkflowDirectorySettings
    {
        public WfDirectoryMode Mode { get; init; } = WfDirectoryMode.Custom;
    }

    public class WorkflowDirectoryAdmin : IWorkflowDirectoryAdmin
    {
        private const int MaxPageSize = 100;

        private readonly WorkflowDbContext _db;
        private readonly WorkflowDirectorySettings _settings;
        private readonly WorkflowDirectoryBase? _directory;
        private readonly IWorkflowDirectorySync? _sync;
        private readonly bool _allowLocalEdits;

        public WorkflowDirectoryAdmin(WorkflowDbContext db, WorkflowDirectorySettings settings, IServiceProvider services)
        {
            _db = db;
            _settings = settings;
            // Built-in directories only; a host's own IWorkflowDirectory cannot be browsed or changed here
            _directory = settings.Mode == WfDirectoryMode.Custom ? null : services.GetService(typeof(WorkflowDirectoryBase)) as WorkflowDirectoryBase;
            _sync = services.GetService(typeof(IWorkflowDirectorySync)) as IWorkflowDirectorySync;
            _allowLocalEdits = (services.GetService(typeof(IOptions<SsoDirectoryOptions>)) as IOptions<SsoDirectoryOptions>)?.Value.AllowLocalEdits == true;
        }

        /// <summary>
        /// Users, roles and assignments can be changed here only in the built-in directory, and, when it is copied from
        /// a sign-on server, only if Workflow:Directory:Sso:AllowLocalEdits is on (otherwise the server owns them all).
        /// </summary>
        private bool CanEdit => _directory?.Mode == WfDirectoryMode.Local && (_sync?.IsConfigured != true || _allowLocalEdits);

        public async Task<DirectoryInfoDto> GetInfoAsync(CancellationToken cancellationToken = default)
        {
            var last = await _db.utblWfDirectorySyncs.AsNoTracking()
                .OrderByDescending(s => s.StartedOn)
                .FirstOrDefaultAsync(cancellationToken);

            return new DirectoryInfoDto
            {
                Mode = _settings.Mode,
                Description = _settings.Mode switch
                {
                    WfDirectoryMode.Local => _sync?.IsConfigured == true
                        ? CanEdit
                            ? "Users and roles are copied from the sign-on server. You can add your own roles and assignments; where each user works is mapped on Jurisdictions."
                            : "Users and roles are copied from the sign-on server and are changed there. Where each user works is mapped on Jurisdictions."
                        : "Users are added when they first sign in or by an administrator. Roles and role assignments are managed here; where each user works is mapped on Jurisdictions.",
                    WfDirectoryMode.Identity => "Users and roles come from this application's own accounts. Where each user works is mapped on Jurisdictions.",
                    _ => "Users and roles are managed by this application's own screens."
                },
                CanBrowse = _directory != null,
                CanEditLocal = CanEdit,
                SyncConfigured = _directory?.Mode == WfDirectoryMode.Local && _sync?.IsConfigured == true,
                LastSync = last == null ? null : WorkflowDirectorySync.ToDto(last)
            };
        }

        public async Task<WorkflowResult<WorkflowPage<DirectoryUserDto>>> ListUsersAsync(DirectoryUserQuery query, CancellationToken cancellationToken = default)
        {
            if (_directory == null)
                return NotBrowsable<WorkflowPage<DirectoryUserDto>>();

            var pageSize = Math.Clamp(query.PageSize, 1, MaxPageSize);
            var pageNumber = Math.Max(query.PageNumber, 1);

            var users = WorkflowDirectoryBase.Search(_directory.Users(), query.Search);
            if (!query.IncludeInactive)
                users = users.Where(u => u.IsActive);
            if (!string.IsNullOrWhiteSpace(query.Role))
            {
                var inRole = _directory.UserIdsInRoles(new[] { query.Role });
                users = users.Where(u => inRole.Contains(u.Id));
            }

            var total = await users.CountAsync(cancellationToken);
            var rows = await users.OrderBy(u => u.DisplayName).ThenBy(u => u.Id)
                .Skip((pageNumber - 1) * pageSize)
                .Take(pageSize)
                .ToListAsync(cancellationToken);

            var items = await ToDtosAsync(rows, cancellationToken);
            return WorkflowResult<WorkflowPage<DirectoryUserDto>>.Ok(new WorkflowPage<DirectoryUserDto>
            {
                Items = items,
                TotalCount = total,
                PageNumber = pageNumber,
                PageSize = pageSize
            });
        }

        public async Task<WorkflowResult<DirectoryUserDetailDto>> GetUserAsync(string userId, CancellationToken cancellationToken = default)
        {
            if (_directory == null)
                return NotBrowsable<DirectoryUserDetailDto>();

            var row = await _directory.Users().FirstOrDefaultAsync(u => u.Id == userId, cancellationToken);
            if (row == null)
                return WorkflowResult<DirectoryUserDetailDto>.Fail(WorkflowErrorCode.NotFound, "User not found.");

            var summary = (await ToDtosAsync(new List<DirectoryUserRow> { row }, cancellationToken)).Single();
            var detail = new DirectoryUserDetailDto
            {
                UserId = summary.UserId,
                DisplayName = summary.DisplayName,
                Email = summary.Email,
                Mobile = summary.Mobile,
                IsActive = summary.IsActive,
                Source = summary.Source,
                LastSignInOn = summary.LastSignInOn,
                Roles = summary.Roles,
                JurisdictionCount = summary.JurisdictionCount
            };

            return WorkflowResult<DirectoryUserDetailDto>.Ok(detail);
        }

        public async Task<WorkflowResult<IReadOnlyList<DirectoryRoleDto>>> ListRolesAsync(CancellationToken cancellationToken = default)
        {
            if (_directory == null)
                return NotBrowsable<IReadOnlyList<DirectoryRoleDto>>();

            return WorkflowResult<IReadOnlyList<DirectoryRoleDto>>.Ok(await _directory.ListRolesAsync(cancellationToken));
        }

        // ------------------------------------------------------------------ built-in directory entries

        public async Task<WorkflowResult<DirectoryUserDto>> SaveUserAsync(SaveDirectoryUserRequest request, CancellationToken cancellationToken = default)
        {
            if (!CanEdit)
                return NotEditable<DirectoryUserDto>();

            var userId = (request.UserId ?? string.Empty).Trim();
            var name = (request.DisplayName ?? string.Empty).Trim();
            if (userId.Length == 0 || name.Length == 0)
                return WorkflowResult<DirectoryUserDto>.Fail(WorkflowErrorCode.Validation, "The user id and name are required.");

            var user = await _db.utblWfUsers.FirstOrDefaultAsync(u => u.Id == userId, cancellationToken);
            if (user == null)
            {
                user = new utblWfUser { Id = userId, Source = WfDirectorySource.Local, CreatedOn = DateTime.UtcNow };
                _db.utblWfUsers.Add(user);
            }
            else if (user.Source == WfDirectorySource.Sso)
            {
                return WorkflowResult<DirectoryUserDto>.Fail(WorkflowErrorCode.Validation,
                    "This user comes from the sign-on server; change their details there.");
            }

            user.DisplayName = name;
            user.Email = string.IsNullOrWhiteSpace(request.Email) ? null : request.Email.Trim();
            user.Mobile = string.IsNullOrWhiteSpace(request.Mobile) ? null : request.Mobile.Trim();
            user.IsActive = request.IsActive;
            await _db.SaveChangesAsync(cancellationToken);

            var row = await _directory.Users().FirstAsync(u => u.Id == userId, cancellationToken);
            return WorkflowResult<DirectoryUserDto>.Ok((await ToDtosAsync(new List<DirectoryUserRow> { row }, cancellationToken)).Single(), "User saved.");
        }

        public async Task<WorkflowResult<DirectoryRoleDto>> SaveRoleAsync(SaveDirectoryRoleRequest request, CancellationToken cancellationToken = default)
        {
            if (!CanEdit)
                return NotEditable<DirectoryRoleDto>();

            var name = (request.Name ?? string.Empty).Trim();
            if (name.Length == 0)
                return WorkflowResult<DirectoryRoleDto>.Fail(WorkflowErrorCode.Validation, "The role name is required.");
            if (name.Contains('|'))
                return WorkflowResult<DirectoryRoleDto>.Fail(WorkflowErrorCode.Validation, "Role names cannot contain '|'.");

            utblWfRole? role = null;
            if (request.Id.HasValue)
            {
                role = await _db.utblWfRoles.FirstOrDefaultAsync(r => r.Id == request.Id.Value, cancellationToken);
                if (role == null)
                    return WorkflowResult<DirectoryRoleDto>.Fail(WorkflowErrorCode.NotFound, "Role not found.");
                if (role.Source == WfDirectorySource.Sso)
                    return WorkflowResult<DirectoryRoleDto>.Fail(WorkflowErrorCode.Validation, "This role comes from the sign-on server; change it there.");
                if (role.Name != name && await IsRoleUsedAsync(role.Name, cancellationToken))
                    return WorkflowResult<DirectoryRoleDto>.Fail(WorkflowErrorCode.Validation,
                        "Workflow steps or open tasks use this role by name, so it cannot be renamed.");
            }

            if (await _db.utblWfRoles.AnyAsync(r => r.Name == name && r.Id != (request.Id ?? -1), cancellationToken))
                return WorkflowResult<DirectoryRoleDto>.Fail(WorkflowErrorCode.Validation, $"A role named '{name}' already exists.");

            if (role == null)
            {
                role = new utblWfRole { Source = WfDirectorySource.Local, CreatedOn = DateTime.UtcNow };
                _db.utblWfRoles.Add(role);
            }
            role.Name = name;
            role.Description = string.IsNullOrWhiteSpace(request.Description) ? null : request.Description.Trim();
            role.IsActive = request.IsActive;
            await _db.SaveChangesAsync(cancellationToken);

            var saved = (await _directory.ListRolesAsync(cancellationToken)).First(r => r.Id == role.Id);
            return WorkflowResult<DirectoryRoleDto>.Ok(saved, "Role saved.");
        }

        public async Task<WorkflowResult> DeleteRoleAsync(int id, CancellationToken cancellationToken = default)
        {
            if (!CanEdit)
                return NotEditable();

            var role = await _db.utblWfRoles.FirstOrDefaultAsync(r => r.Id == id, cancellationToken);
            if (role == null)
                return WorkflowResult.Fail(WorkflowErrorCode.NotFound, "Role not found.");
            if (role.Source == WfDirectorySource.Sso)
                return WorkflowResult.Fail(WorkflowErrorCode.Validation, "This role comes from the sign-on server; remove it there.");
            if (await IsRoleUsedAsync(role.Name, cancellationToken))
                return WorkflowResult.Fail(WorkflowErrorCode.Validation,
                    "Workflow steps or open tasks use this role. Remove it from the workflows first, or deactivate it.");

            _db.utblWfRoles.Remove(role);
            await _db.SaveChangesAsync(cancellationToken);
            return WorkflowResult.Ok("Role deleted.");
        }

        public async Task<WorkflowResult> SetUserRolesAsync(string userId, SetUserRolesRequest request, CancellationToken cancellationToken = default)
        {
            if (!CanEdit)
                return NotEditable();

            var user = await _db.utblWfUsers.Include(u => u.Roles).FirstOrDefaultAsync(u => u.Id == userId, cancellationToken);
            if (user == null)
                return WorkflowResult.Fail(WorkflowErrorCode.NotFound, "User not found.");

            var names = request.Roles.Where(n => !string.IsNullOrWhiteSpace(n)).Select(n => n.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            var roles = await _db.utblWfRoles.Where(r => names.Contains(r.Name)).ToListAsync(cancellationToken);
            var unknown = names.Where(n => !roles.Any(r => string.Equals(r.Name, n, StringComparison.OrdinalIgnoreCase))).ToList();
            if (unknown.Count > 0)
                return WorkflowResult.Fail(WorkflowErrorCode.Validation, $"Unknown role(s): {string.Join(", ", unknown)}.");

            foreach (var assignment in user.Roles.Where(ur => ur.Source == WfDirectorySource.Local && roles.All(r => r.Id != ur.RoleId)).ToList())
                _db.utblWfUserRoles.Remove(assignment);

            // Roles the sign-on server already assigns need no local copy
            foreach (var role in roles.Where(r => user.Roles.All(ur => ur.RoleId != r.Id)))
                _db.utblWfUserRoles.Add(new utblWfUserRole { UserId = userId, RoleId = role.Id, Source = WfDirectorySource.Local, CreatedOn = DateTime.UtcNow });

            await _db.SaveChangesAsync(cancellationToken);
            return WorkflowResult.Ok("Roles saved.");
        }

        // ------------------------------------------------------------------ helpers

        private async Task<List<DirectoryUserDto>> ToDtosAsync(List<DirectoryUserRow> rows, CancellationToken cancellationToken)
        {
            var ids = rows.Select(r => r.Id).ToList();
            var roles = await _directory!.GetUserRolesAsync(ids, cancellationToken);
            var jurisdictionCounts = await _db.utblWfUserJurisdictions.AsNoTracking()
                .Where(z => ids.Contains(z.UserId))
                .GroupBy(z => z.UserId)
                .Select(g => new { UserId = g.Key, Count = g.Count() })
                .ToDictionaryAsync(x => x.UserId, x => x.Count, cancellationToken);

            var local = _directory.Mode == WfDirectoryMode.Local
                ? await _db.utblWfUsers.AsNoTracking()
                    .Where(u => ids.Contains(u.Id))
                    .Select(u => new { u.Id, u.Source, u.LastSignInOn })
                    .ToDictionaryAsync(u => u.Id, cancellationToken)
                : null;

            return rows.Select(r => new DirectoryUserDto
            {
                UserId = r.Id,
                DisplayName = r.DisplayName,
                Email = r.Email,
                Mobile = r.Mobile,
                IsActive = r.IsActive,
                Source = local != null && local.TryGetValue(r.Id, out var l) ? l.Source : null,
                LastSignInOn = local != null && local.TryGetValue(r.Id, out var s) ? s.LastSignInOn : null,
                Roles = roles.GetValueOrDefault(r.Id) ?? new List<DirectoryUserRoleDto>(),
                JurisdictionCount = jurisdictionCounts.GetValueOrDefault(r.Id)
            }).ToList();
        }

        /// <summary>Named in any workflow version's step roles, or in an open task.</summary>
        private async Task<bool> IsRoleUsedAsync(string name, CancellationToken cancellationToken)
        {
            var marker = $"|{name}|";
            if (await _db.utblWfTasks.AnyAsync(t => (t.Status == WfTaskStatus.Pending || t.Status == WfTaskStatus.Claimed || t.Status == WfTaskStatus.Waiting)
                && t.AssignedRoles != null && t.AssignedRoles.Contains(marker), cancellationToken))
                return true;

            var pattern = new Regex($"\"(roles|allowedRoles)\"\\s*:\\s*\\[[^\\]]*\"{Regex.Escape(name)}\"", RegexOptions.IgnoreCase);
            var definitions = await _db.utblWfDefinitions.AsNoTracking()
                .Where(d => d.DefinitionJson.Contains(name))
                .Select(d => d.DefinitionJson)
                .ToListAsync(cancellationToken);
            return definitions.Any(json => pattern.IsMatch(json));
        }

        private static WorkflowResult<T> NotBrowsable<T>() =>
            WorkflowResult<T>.Fail(WorkflowErrorCode.InvalidState, "Users and roles are managed by this application's own screens.");

        private static WorkflowResult NotBrowsable() =>
            WorkflowResult.Fail(WorkflowErrorCode.InvalidState, "Users and roles are managed by this application's own screens.");

        private static WorkflowResult<T> NotEditable<T>() =>
            WorkflowResult<T>.Fail(WorkflowErrorCode.InvalidState, "Users and roles cannot be changed here: they come from the sign-on server, or from this application's own screens.");

        private static WorkflowResult NotEditable() =>
            WorkflowResult.Fail(WorkflowErrorCode.InvalidState, "Users and roles cannot be changed here: they come from the sign-on server, or from this application's own screens.");
    }
}
