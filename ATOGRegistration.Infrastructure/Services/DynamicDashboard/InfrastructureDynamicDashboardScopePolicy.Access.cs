using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ATOGRegistration.Application.Interfaces;
using ATOGRegistration.DynamicDashboard.Configurations;
using ATOGRegistration.DynamicDashboard.Services.Interfaces;
using ATOGRegistration.Workflow.Services.Directory;
using ATOGRegistration.Workflow.Data;

namespace ATOGRegistration.Infrastructure.Services.DynamicDashboard
{
	public sealed partial class InfrastructureDynamicDashboardScopePolicy : IDynamicDashboardScopePolicy
	{
		private const string DimDistrict = "District";
		private const string DimBlock = "Block";
		private const string DimGpu = "GPU";
		private const string DimJurisdictionValue = "JurisdictionValue";
		private const string DimOffice = "Office";
		private const string DimLocation = "Location";

		private readonly WorkflowDbContext _wfDb;
		private readonly PostingAwareDirectory _workflowDirectory;
		private readonly IHttpContextAccessor _httpContextAccessor;
		private readonly ICurrentUserService? _currentUserService;
		private readonly DynamicDashboardScopeOptions _options;

		public InfrastructureDynamicDashboardScopePolicy(
			WorkflowDbContext wfDb,
			PostingAwareDirectory workflowDirectory,
			IHttpContextAccessor httpContextAccessor,
			IOptions<DynamicDashboardScopeOptions> options,
			ICurrentUserService? currentUserService = null)
		{
			_wfDb = wfDb;
			_workflowDirectory = workflowDirectory;
			_httpContextAccessor = httpContextAccessor;
			_options = options.Value;
			_currentUserService = currentUserService;
		}

		public async Task<UserDataScope> GetCurrentUserScopeAsync(CancellationToken cancellationToken = default)
		{
			var userId = ResolveUserId();
			var roles = GetCurrentRoles();

			if (string.IsNullOrWhiteSpace(userId))
			{
				return UserDataScope.Denied(null, roles);
			}

			var workflowAccess = await _workflowDirectory.GetUserAccessAsync(userId, cancellationToken);
			roles = roles.Concat(workflowAccess.Roles).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();

			// 1. Role-based unrestricted bypass
			if (HasAnyRole(roles, _options.UnrestrictedRoles) || workflowAccess.AllJurisdictions)
			{
				return UserDataScope.UnrestrictedFor(userId, roles);
			}

			// Workflow owns the user's jurisdiction assignments. The directory access API
			// also handles state-wide assignments; this policy only expands values for query matching.
			var assignedValueIds = workflowAccess.JurisdictionValueIds.Select(v => (long?)v).ToList();

			var grants = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase)
			{
				[DimJurisdictionValue] = new(StringComparer.OrdinalIgnoreCase),
			};
		foreach (var level in await _wfDb.utblWfJurisdictionLevels.AsNoTracking()
			.Select(level => new { level.Code, level.MasterCode })
			.ToListAsync(cancellationToken))
			{
			var levelGrants = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
			if (!string.IsNullOrWhiteSpace(level.Code))
				grants[level.Code.Trim()] = levelGrants;
			if (!string.IsNullOrWhiteSpace(level.MasterCode))
				grants[level.MasterCode.Trim()] = levelGrants;
			}

			AddGrantValues(grants, DimDistrict, workflowAccess.DistrictIds);
			AddGrantValues(grants, DimBlock, workflowAccess.BlockIds);
			AddGrantValues(grants, DimGpu, workflowAccess.GpuIds);

			// 3. Expand jurisdiction tree (assigned value + all descendants via ParentId)
			var rootIds = assignedValueIds.Where(v => v.HasValue).Select(v => v!.Value).Distinct().ToList();
			if (rootIds.Count > 0)
			{
				var allValues = await _wfDb.utblWfJurisdictionValues
				.AsNoTracking()
				.Select(v => new { v.Id, v.LevelId, v.ParentId, v.ExternalId })
					.ToListAsync(cancellationToken);

				var levels = await _wfDb.utblWfJurisdictionLevels
					.AsNoTracking()
					.ToDictionaryAsync(l => l.Id, l => new { l.Code, l.MasterCode }, cancellationToken);

				var childrenByParent = allValues
					.Where(v => v.ParentId.HasValue)
					.GroupBy(v => v.ParentId!.Value)
					.ToDictionary(g => g.Key, g => g.Select(x => x.Id).ToList());

				var expandedIds = new HashSet<long>();
				var queue = new Queue<long>(rootIds);
				while (queue.Count > 0)
				{
					var currentId = queue.Dequeue();
					if (!expandedIds.Add(currentId))
						continue;

					if (childrenByParent.TryGetValue(currentId, out var kids))
					{
						foreach (var kidId in kids)
							queue.Enqueue(kidId);
					}
				}

				var valueById = allValues.ToDictionary(v => v.Id);
				foreach (var valId in expandedIds)
				{
					grants[DimJurisdictionValue].Add(valId.ToString());

					if (!valueById.TryGetValue(valId, out var val) || string.IsNullOrWhiteSpace(val.ExternalId))
						continue;

					if (levels.TryGetValue(val.LevelId, out var level))
					{
						if (grants.TryGetValue(level.Code, out var codeGrants))
							codeGrants.Add(val.ExternalId.Trim());
						if (grants.TryGetValue(level.MasterCode, out var masterGrants))
							masterGrants.Add(val.ExternalId.Trim());
					}
				}
			}

			var hasAnyGrant = grants.Values.Any(set => set.Count > 0);
			if (!hasAnyGrant)
				return UserDataScope.Denied(userId, roles);

			var readOnlyGrants = grants.ToDictionary(
				kvp => kvp.Key,
				kvp => (IReadOnlySet<string>)kvp.Value,
				StringComparer.OrdinalIgnoreCase);

			return new UserDataScope
			{
				UserId = userId,
				Roles = roles,
				AccessMode = DataScopeAccessMode.Scoped,
				Grants = readOnlyGrants
			};
		}

		private string? ResolveUserId()
		{
			if (!string.IsNullOrWhiteSpace(_currentUserService?.UserID))
				return _currentUserService!.UserID!.Trim();

			var principal = _httpContextAccessor.HttpContext?.User;
			return principal?.FindFirstValue(ClaimTypes.NameIdentifier)?.Trim();
		}

		private static void AddGrantValues(Dictionary<string, HashSet<string>> grants, string key, IEnumerable<long> values)
		{
			if (!grants.TryGetValue(key, out var target))
				grants[key] = target = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
			foreach (var value in values)
				target.Add(value.ToString(System.Globalization.CultureInfo.InvariantCulture));
		}

		private IReadOnlyCollection<string> GetCurrentRoles()
		{
			var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

			if (!string.IsNullOrWhiteSpace(_currentUserService?.Role))
				set.Add(_currentUserService!.Role!.Trim());

			if (_currentUserService?.Roles != null)
			{
				foreach (var r in _currentUserService.Roles)
				{
					if (!string.IsNullOrWhiteSpace(r))
						set.Add(r.Trim());
				}
			}

			var principal = _httpContextAccessor.HttpContext?.User;
			if (principal != null)
			{
				foreach (var claim in principal.FindAll(ClaimTypes.Role))
				{
					if (!string.IsNullOrWhiteSpace(claim.Value))
						set.Add(claim.Value.Trim());
				}
				foreach (var claim in principal.FindAll("role"))
				{
					if (!string.IsNullOrWhiteSpace(claim.Value))
						set.Add(claim.Value.Trim());
				}
			}

			return set.ToArray();
		}

		private static bool HasAnyRole(IEnumerable<string> userRoles, IEnumerable<string>? unrestrictedRoles)
		{
			if (unrestrictedRoles == null)
				return false;

			var allowed = new HashSet<string>(
				unrestrictedRoles.Where(r => !string.IsNullOrWhiteSpace(r)).Select(r => r.Trim()),
				StringComparer.OrdinalIgnoreCase);

			return allowed.Count > 0 && userRoles.Any(r => allowed.Contains(r));
		}
	}
}
