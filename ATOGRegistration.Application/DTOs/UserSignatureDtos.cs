using ATOGRegistration.Domain.Entities;

namespace ATOGRegistration.Application.DTOs
{
    /// <summary>An officer's signature and stamp in use (null: none uploaded).</summary>
    public class ApproverSignatureDto
    {
        public string UserId { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string? Email { get; set; }
        public SignatureImageDto? Signature { get; set; }
        public SignatureImageDto? Stamp { get; set; }
    }

    public class SignatureImageDto
    {
        /// <summary>The image as a data URI, for an &lt;img&gt;.</summary>
        public string DataUri { get; set; } = string.Empty;
        public DateTime UploadedOn { get; set; }
    }

    /// <summary>A page of officers with which images each has (Admin → Approver Signatures).</summary>
    public class ApproverSignaturePageDto
    {
        public List<ApproverSignatureRowDto> Items { get; set; } = new();

        /// <summary>The roles to filter by.</summary>
        public List<string> Roles { get; set; } = new();
        public int TotalCount { get; set; }
        public int PageNumber { get; set; } = 1;
        public int PageSize { get; set; } = 20;
    }

    public class ApproverSignatureRowDto
    {
        public string UserId { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string? Email { get; set; }
        public List<string> Roles { get; set; } = new();
        public bool HasSignature { get; set; }
        public bool HasStamp { get; set; }
    }

    public class SaveSignatureDto
    {
        /// <summary>The officer whose image it is.</summary>
        public string UserId { get; set; } = string.Empty;
        public UserSignatureKind Kind { get; set; }
        public string ImageBase64 { get; set; } = string.Empty;
    }

    public class RemoveSignatureDto
    {
        public string UserId { get; set; } = string.Empty;
        public UserSignatureKind Kind { get; set; }
    }
}
