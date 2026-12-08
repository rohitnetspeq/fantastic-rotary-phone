using Microsoft.AspNetCore.Identity;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using static System.Net.Mime.MediaTypeNames;

namespace ATOGRegistration.Domain.Entities
{
    public class utblFormBuilderFileAttachment
    {
        public string Id { get; set; } = Guid.NewGuid().ToString();
        public string FormSubmissionId { get; set; } = string.Empty;
        public string ApplicationId { get; set; } = string.Empty;
        public string FieldName { get; set; } = string.Empty; // SurveyJS field name
        public string OriginalFileName { get; set; } = string.Empty;
        public string StoredFileName { get; set; } = string.Empty;
        public string FilePath { get; set; } = string.Empty; // Relative path from uploads root
        public string FileUrl { get; set; } = string.Empty; // Public URL
        public string ContentType { get; set; } = string.Empty;
        public long FileSizeBytes { get; set; }
        public string UploadedById { get; set; } = string.Empty;
        public DateTime UploadedOn { get; set; } = DateTime.UtcNow;
        public bool IsDeleted { get; set; } = false;
        public DateTime? DeletedOn { get; set; }

        // Navigation properties
        public virtual utblFormBuilderFormSubmission FormSubmission { get; set; } = null!;
        public virtual utblFormBuilderApplication Application { get; set; } = null!;
        public virtual IdentityUser UploadedBy { get; set; } = null!;
    }
}
