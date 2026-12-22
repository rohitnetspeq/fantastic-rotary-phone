using System.ComponentModel.DataAnnotations;

namespace ATOGRegistration.Application.DTOs
{
    /// <summary>A shared status (workflow status catalog), as edited on Masters → Application Statuses.</summary>
    public class ApplicationStatusDto
    {
        public int? Id { get; set; }

        [Required, StringLength(100)]
        public string Name { get; set; } = string.Empty;

        /// <summary>The workflow status (WfStatus value) this status is shown for.</summary>
        public int Category { get; set; }
        public string CategoryName { get; set; } = string.Empty;

        [Required, StringLength(20)]
        public string Color { get; set; } = "secondary";
        public int SortOrder { get; set; }
        public bool IsSystem { get; set; }
        public bool IsActive { get; set; } = true;
    }

    /// <summary>What to show for an application's status: the master entry's name and badge colour.</summary>
    public class ApplicationStatusDisplayDto
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public string Color { get; set; } = "secondary";
    }
}
