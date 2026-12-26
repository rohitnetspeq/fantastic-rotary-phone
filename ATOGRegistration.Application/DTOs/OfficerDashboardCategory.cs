using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace ATOGRegistration.Application.DTOs
{
    /// <summary>Stable, role-qualified URL keys. The category and role are resolved on the server.</summary>
    public sealed record OfficerDashboardCategory(string OfficerRole, string Category)
    {
        public static OfficerDashboardCategory? Resolve(string key) => key.Trim().ToLowerInvariant() switch
        {
            "tonewapplication" => new("ATOGRegistration TO", "NEW_APPLICATION"),
            "toreturnedbydto" => new("ATOGRegistration TO", "RETURNED_BY_DTO"),
            "toinspectionreport" => new("ATOGRegistration TO", "INSPECTION_REPORT"),
            "toresubmittedbycitizen" => new("ATOGRegistration TO", "RESUBMITTED_BY_CITIZEN"),
            "ianewinspection" => new("ATOGRegistration IA", "NEW_INSPECTION"),
            "iareinspection" => new("ATOGRegistration IA", "RE_INSPECTION"),
            "dtoreceivedfromto" => new("ATOGRegistration DTO", "RECEIVED_FROM_TO"),
            "dtopaymentverification" => new("ATOGRegistration DTO", "PAYMENT_VERIFICATION"),
            "dtoresubmittedbyapplicant" => new("ATOGRegistration DTO", "RESUBMITTED_BY_APPLICANT"),
            _ => null
        };
    }

    /// <summary>The signed-in user is not an active member of the category's required workflow role.</summary>
    public sealed class DashboardCategoryAccessDeniedException : UnauthorizedAccessException
    {
        public DashboardCategoryAccessDeniedException() : base("You do not have access to this dashboard category.") { }
    }

    /// <summary>Read-only result of dbo.udfDashboardOfficerApplications. No backing table.</summary>
    public sealed class DashboardOfficerApplicationRow
    {
        public string ApplicationId { get; set; } = null!;
        public string OfficerRole { get; set; } = null!;
        public string DashboardCategory { get; set; } = null!;
    }
}
