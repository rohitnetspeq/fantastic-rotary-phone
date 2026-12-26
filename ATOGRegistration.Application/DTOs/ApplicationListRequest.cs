using ATOGRegistration.Shared.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace ATOGRegistration.Application.DTOs
{
    /// <summary>Filters for the current user's applications. All filters only narrow the user's existing visibility.</summary>
    public class ApplicationListRequest : PagedRequest
    {
        public string? ApplicationNumber { get; set; }
        public string? FormDefinitionId { get; set; }
        public string? FormName { get; set; }
        public string? ApplicantName { get; set; }
        public string? Gender { get; set; }
        public long? DistrictID { get; set; }
        public string? DistrictName { get; set; }
        public DateTime? DateOfBirthFrom { get; set; }
        public DateTime? DateOfBirthTo { get; set; }
        public string? ContactNumber { get; set; }

        /// <summary>Optional workflow/custom status ID (distinct from the built-in Status filter).</summary>
        public int? StatusDetailID { get; set; }

        /// <summary>Optional authorized officer dashboard category; never an authorization grant.</summary>
        public string? DashboardCategory { get; set; }
    }

    /// <summary>GET parameters for the MVC grid; page navigation can carry the dashboard's comma-separated IDs.</summary>
    public class ApplicationListQuery : FilterQuery
    {
        public string? ApplicationNumber { get; set; }
        public string? FormDefinitionId { get; set; }
        public string? FormName { get; set; }
        public string? ApplicantName { get; set; }
        public string? Gender { get; set; }
        public long? DistrictID { get; set; }
        public string? DistrictName { get; set; }
        public DateTime? DateOfBirthFrom { get; set; }
        public DateTime? DateOfBirthTo { get; set; }
        public string? ContactNumber { get; set; }
        public string? Status { get; set; }
        public int? StatusDetailID { get; set; }
        public string? SortBy { get; set; }
        public bool SortDescending { get; set; }
        public string? DashboardCategory { get; set; }
    }
}
