using Microsoft.AspNetCore.Identity;
using ATOGRegistration.Domain.Enums;

namespace ATOGRegistration.Domain.Entities
{
    public class utblFormBuilderApplication
    {
        public string Id { get; set; } = Guid.NewGuid().ToString();
        public string ApplicationNumber { get; set; } = string.Empty;
        public string ApplicationType { get; set; } = string.Empty;
        //public int Status { get; set; } = 0;
        public ApplicationStatus Status { get; set; } = ApplicationStatus.Draft;

        /// <summary>
        /// Status shown for a workflow-managed application (utblWfStatuses id, set by the workflow), used while its
        /// workflow status still maps to <see cref="Status"/>.
        /// </summary>
        public int? StatusDetailID { get; set; }
        public long? SurveyID { get; set; }
        public string Name { get; set; } = string.Empty;
        //[ForeignKey(nameof(District))]
        public long? DistrictID { get; set; }
        public long? BlockID { get; set; }
        public long? GPUID { get; set; }
        public int? Age { get; set; }
        public string? Gender { get; set; } = string.Empty;
        public long? DisabilityTypeID { get; set; }
        public bool IsConverted { get; set; } = false;
        public string CreatedById { get; set; } = string.Empty;
        public DateTime CreatedOn { get; set; } = DateTime.UtcNow;
        public string? LastModifiedById { get; set; }
        public DateTime? LastModifiedOn { get; set; }
        public string? Metadata { get; set; } // JSON field for additional data
        public string? MetadataJson { get; set; } // Alias for Metadata for backward compatibility
        public bool IsDead { get; set; }
        /// <summary>
        /// When the application was first submitted (left draft). Set once by udspFormSubmissionSave / Update and never
        /// changed afterwards, unlike <see cref="CreatedOn"/> (when it was started, possibly as a draft). Null for drafts.
        /// </summary>
        public DateTime? SubmittedOn { get; set; }
        //public DateTime? CompletedOn { get; set; }
        //public string? AssignedToId { get; set; }
        ////public string? DepartmentId { get; set; }


        // Navigation properties
        public virtual IdentityUser? CreatedBy { get; set; }
        public virtual IdentityUser? LastModifiedBy { get; set; }
        //public virtual IdentityUser? AssignedTo { get; set; }
        //public virtual Department? Department { get; set; }
        //public virtual ICollection<utblFormBuilderApplicationForm> Forms { get; set; } = new List<utblFormBuilderApplicationForm>();
        public virtual ICollection<utblFormBuilderFormSubmission> Forms { get; set; } = new List<utblFormBuilderFormSubmission>();
        public virtual utblMstDistrict? District { get; set; }
        public virtual utblMstBlock? Block { get; set; }
        public virtual utblMstGPU? GPU { get; set; }
        public virtual utblMstDisabilityType? DisabilityType { get; set; }
        public virtual utblMstSurvey? Survey { get; set; }
    }
}
