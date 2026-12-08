namespace ATOGRegistration.DynamicDashboard.Configurations // or Extensions
{
	public sealed class DynamicDashboardScopeOptions
	{
		/// <summary>Roles that bypass row-level data scoping (e.g., "Super Admin", "System Admin").</summary>
		public List<string> UnrestrictedRoles { get; set; } = new();
	}
}
