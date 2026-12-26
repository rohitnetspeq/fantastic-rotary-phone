namespace Platform.Application.DTOs;

/// <summary>Stable, role-qualified URL keys. The category and role are resolved on the server.</summary>
public sealed record OfficerDashboardCategory(string OfficerRole, string Category)
{
    public static OfficerDashboardCategory? Resolve(string key) => key.Trim().ToUpperInvariant() switch
    {
        "TO_NEW_APPLICATION" => new("ATOGRegistration TO", "NEW_APPLICATION"),
        "TO_RETURNED_BY_DTO" => new("ATOGRegistration TO", "RETURNED_BY_DTO"),
        "TO_INSPECTION_REPORT" => new("ATOGRegistration TO", "INSPECTION_REPORT"),
        "TO_RESUBMITTED_BY_CITIZEN" => new("ATOGRegistration TO", "RESUBMITTED_BY_CITIZEN"),
        "IA_NEW_INSPECTION" => new("ATOGRegistration IA", "NEW_INSPECTION"),
        "IA_RE_INSPECTION" => new("ATOGRegistration IA", "RE_INSPECTION"),
        "DTO_RECEIVED_FROM_TO" => new("ATOGRegistration DTO", "RECEIVED_FROM_TO"),
        "DTO_PAYMENT_VERIFICATION" => new("ATOGRegistration DTO", "PAYMENT_VERIFICATION"),
        "DTO_RESUBMITTED_BY_APPLICANT" => new("ATOGRegistration DTO", "RESUBMITTED_BY_APPLICANT"),
        _ => null
    };
}

/// <summary>The signed-in user is not an active member of the category's required workflow role.</summary>
public sealed class DashboardCategoryAccessDeniedException : UnauthorizedAccessException
{
    public DashboardCategoryAccessDeniedException() : base("You do not have access to this dashboard category.") { }
}
