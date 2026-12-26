namespace Platform.Infrastructure.Data;

/// <summary>Read-only result of dbo.udfDashboardOfficerApplications. No backing table.</summary>
public sealed class DashboardOfficerApplicationRow
{
    public string ApplicationId { get; set; } = null!;
    public string OfficerRole { get; set; } = null!;
    public string DashboardCategory { get; set; } = null!;
}
