using ATOGRegistration.Domain.Enums;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace ATOGRegistration.Domain.Entities
{
    public class utblFormBuilderFormDefinition
    {
        public string Id { get; set; } = Guid.NewGuid().ToString();
        public string Name { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public string Category { get; set; } = string.Empty;
        public int Version { get; set; } = 1;
        public FormStatus Status { get; set; } = FormStatus.Draft;

        /// <summary>Applicant form, or a report officers fill at a workflow step.</summary>
        public FormAudience Audience { get; set; } = FormAudience.Applicant;

        /// <summary>For officer reports: "|Role A|Role B|", the roles that may fill it (null = any officer of the step).</summary>
        public string? OfficerRoles { get; set; }

        /// <summary>For officer reports: the applicant sees saved reports of this form (e.g. an objection to answer).</summary>
        public bool ApplicantCanView { get; set; }

        /// <summary>How its printable page / PDF looks (FormPrintSettingsDto as JSON); null = the defaults.</summary>
        public string? PrintSettingsJson { get; set; }
        public string SchemaJson { get; set; } = string.Empty;
        public string CreatedById { get; set; } = string.Empty;
        public DateTime CreatedOn { get; set; } = DateTime.UtcNow;
        public string? LastModifiedById { get; set; }
        public DateTime? LastModifiedOn { get; set; }
        public DateTime? PublishedOn { get; set; }
        public virtual ICollection<utblFormBuilderFormVersion> Versions { get; set; } = new List<utblFormBuilderFormVersion>();
    }
}
