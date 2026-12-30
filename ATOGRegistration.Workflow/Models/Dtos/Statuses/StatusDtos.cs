using ATOGRegistration.Workflow.Models.Enums;
using System.ComponentModel.DataAnnotations;

namespace ATOGRegistration.Workflow.Models.Dtos.Statuses
{
    /// <summary>A status shown to users: built-in (one per workflow status) or custom (shared or for one service).</summary>
    public class WorkflowStatusDto
    {
        public int Id { get; set; }

        /// <summary>Null: available to every service.</summary>
        public Guid? ServiceId { get; set; }
        public string? ServiceName { get; set; }

        public string Name { get; set; } = string.Empty;

        /// <summary>The workflow status this status is shown for.</summary>
        public WfStatus Category { get; set; }

        /// <summary>The workflow status as its name (e.g. "UnderReview"), for clients that match on names.</summary>
        public string CategoryKey => Category.ToString();
        public string CategoryName { get; set; } = string.Empty;

        public string Color { get; set; } = "secondary";
        public int SortOrder { get; set; }
        public bool IsSystem { get; set; }
        public bool IsActive { get; set; }
    }

    public class SaveWorkflowStatusRequest
    {
        /// <summary>Null to create.</summary>
        public int? Id { get; set; }

        /// <summary>Null: available to every service.</summary>
        public Guid? ServiceId { get; set; }

        [Required, StringLength(100)]
        public string Name { get; set; } = string.Empty;

        public WfStatus Category { get; set; } = WfStatus.UnderReview;

        [Required, StringLength(20)]
        public string Color { get; set; } = "secondary";

        public int SortOrder { get; set; }
        public bool IsActive { get; set; } = true;
    }

    /// <summary>What to show for an application's status.</summary>
    public class WorkflowStatusDisplay
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public string Color { get; set; } = "secondary";
    }
}
