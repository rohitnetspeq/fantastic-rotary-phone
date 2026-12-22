using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace ATOGRegistration.Domain.Entities
{
    public class utblFormBuilderFormVersion
    {
        public string Id { get; set; } = Guid.NewGuid().ToString();
        public string FormDefinitionId { get; set; } = string.Empty;
        public int VersionNumber { get; set; }
        public string SchemaJson { get; set; } = string.Empty;
        public string ChangeLog { get; set; } = string.Empty;
        public string CreatedById { get; set; } = string.Empty;
        public DateTime CreatedOn { get; set; } = DateTime.UtcNow;
        public virtual utblFormBuilderFormDefinition FormDefinition { get; set; } = null!;
    }
}
