namespace ATOGRegistration.DynamicDashboard.Services.Interfaces;

public enum DataScopeAccessMode
{
	None = 0,
	Unrestricted = 1,
	Scoped = 2
}

public sealed class UserDataScope
{
	public string? UserId { get; init; }
	public IReadOnlyCollection<string> Roles { get; init; } = Array.Empty<string>();
	public DataScopeAccessMode AccessMode { get; init; } = DataScopeAccessMode.None;
	public IReadOnlyDictionary<string, IReadOnlySet<string>> Grants { get; init; }
		= new Dictionary<string, IReadOnlySet<string>>(StringComparer.OrdinalIgnoreCase);

	public static UserDataScope UnrestrictedFor(string? userId, IEnumerable<string>? roles = null) => new()
	{
		UserId = userId,
		Roles = roles?.ToArray() ?? Array.Empty<string>(),
		AccessMode = DataScopeAccessMode.Unrestricted
	};

	public static UserDataScope Denied(string? userId, IEnumerable<string>? roles = null) => new()
	{
		UserId = userId,
		Roles = roles?.ToArray() ?? Array.Empty<string>(),
		AccessMode = DataScopeAccessMode.None
	};
}
