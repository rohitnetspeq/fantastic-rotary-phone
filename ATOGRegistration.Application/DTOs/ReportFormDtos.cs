using System.ComponentModel.DataAnnotations;

namespace ATOGRegistration.Application.DTOs
{
    public class ReportFormDto
    {
        public string Id { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public int Version { get; set; }

        /// <summary>Draft, Published, …</summary>
        public string Status { get; set; } = string.Empty;

        /// <summary>True: a report officers fill at a workflow step; false: an application form.</summary>
        public bool IsOfficerReport { get; set; }

        /// <summary>Roles that fill it (empty = any officer of the step using it).</summary>
        public List<string> Roles { get; set; } = new();

        /// <summary>For reports: the applicant sees the saved reports on their application.</summary>
        public bool ApplicantCanView { get; set; }

        /// <summary>Application types that use it as their application form (it cannot become a report while used).</summary>
        public List<string> UsedByApplicationTypes { get; set; } = new();
    }

    public class SaveReportFormDto
    {
        [Required, StringLength(450)]
        public string FormId { get; set; } = string.Empty;

        public bool IsOfficerReport { get; set; }

        public List<string> Roles { get; set; } = new();

        public bool ApplicantCanView { get; set; }
    }
}
