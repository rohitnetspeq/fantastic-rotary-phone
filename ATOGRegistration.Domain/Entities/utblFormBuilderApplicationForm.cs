using ATOGRegistration.Domain.Enums;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using static System.Net.Mime.MediaTypeNames;

namespace ATOGRegistration.Domain.Entities
{
    public class utblFormBuilderApplicationForm
    {
        public string Id { get; set; } = Guid.NewGuid().ToString();
        public string ApplicationId { get; set; } = string.Empty;
        public string FormDefinitionId { get; set; } = string.Empty;
        public string Mode { get; set; } = "intermediate"; // initial, intermediate, final
        public FormStatus Status { get; set; } = FormStatus.Draft;
        public DateTime? SubmittedOn { get; set; }
        public bool CreatesApplication { get; set; } = false;
        //public int Order { get; set; }
        //public bool IsRequired { get; set; } = true;
        //public bool IsCompleted { get; set; } = false;
        //public DateTime? CompletedOn { get; set; }
        //public string? EnabledAfter { get; set; }
        //public bool FinalSubmit { get; set; } = false;

        // Navigation properties
        //public virtual utblFormBuilderApplication Application { get; set; } = null!;
        public virtual utblFormBuilderFormDefinition FormDefinition { get; set; } = null!;
        //public virtual ICollection<utblFormBuilderFormSubmission> Submissions { get; set; } = new List<utblFormBuilderFormSubmission>();
    }
}
