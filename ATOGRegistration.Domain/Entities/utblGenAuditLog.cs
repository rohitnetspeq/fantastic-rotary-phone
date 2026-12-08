using Microsoft.AspNetCore.Identity;
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace ATOGRegistration.Domain.Entities
{
    public  class utblGenAuditLog
    {
        [Key]
        public string AuditLogID { get; set; } = Guid.NewGuid().ToString();
        public DateTime TimeStamp { get; set; } = DateTime.UtcNow;
        public string SourceName { get; set; } = string.Empty;
        public string IDCode { get; set; } = string.Empty;
        public string Action { get; set; } = string.Empty;
        public string Status { get; set; } = string.Empty;
        public string IPAddress { get; set; } = string.Empty;
        public string ActionTakenBy { get; set; } = string.Empty;
        public string ActionTakenByName { get; set; } = string.Empty;
    }
}
