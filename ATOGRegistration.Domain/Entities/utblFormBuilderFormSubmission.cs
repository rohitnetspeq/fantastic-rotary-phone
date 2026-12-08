using Microsoft.AspNetCore.Identity;
using ATOGRegistration.Domain.Enums;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using static System.Net.Mime.MediaTypeNames;

namespace ATOGRegistration.Domain.Entities
{
    public class utblFormBuilderFormSubmission
    {
        public string Id { get; set; } = Guid.NewGuid().ToString();
        //public string ApplicationFormId { get; set; } = string.Empty;
        public string ApplicationId { get; set; } = string.Empty;
        public string FormDefinitionId { get; set; } = string.Empty;
        public string DataJson { get; set; } = string.Empty;
        //public int StepNumber { get; set; } = 1;
        //public int CurrentStep { get; set; } = 1;
        //public bool IsComplete { get; set; } = false;
        //public bool IsFinalSubmission { get; set; } = false;
        //public FormStatus Status { get; set; } = FormStatus.Draft;
        public string SubmittedById { get; set; } = string.Empty;
        public DateTime SubmittedOn { get; set; } = DateTime.UtcNow;
        public string? LastModifiedById { get; set; }
        public DateTime? LastModifiedOn { get; set; }

        // Navigation properties
        //public virtual utblFormBuilderApplicationForm ApplicationForm { get; set; } = null!;
        public virtual utblFormBuilderApplication Application { get; set; } = null!;
        public virtual utblFormBuilderFormDefinition FormDefinition { get; set; } = null!;
        public virtual IdentityUser SubmittedBy { get; set; } = null!;
        public virtual IdentityUser? LastModifiedBy { get; set; }
        //public virtual IdentityUser? SubmittedByUser { get; set; }
        public virtual ICollection<utblFormBuilderFileAttachment> FileAttachments { get; set; } = new List<utblFormBuilderFileAttachment>();
    }

    
}
