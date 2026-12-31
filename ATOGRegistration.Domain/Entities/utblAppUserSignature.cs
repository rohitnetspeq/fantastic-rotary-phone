namespace ATOGRegistration.Domain.Entities
{
    /// <summary>
    /// An officer's signature or rubber stamp image, printed on the certificates they finally approve (templates:
    /// final_approval.signature / .stamp). Uploaded once by an administrator (Admin → Approver Signatures). A replaced or removed image is kept (ReplacedOn),
    /// never changed or deleted: a certificate keeps printing the image that was in use when it was approved. In the
    /// database, not in uploads: files there are served without sign-in.
    /// </summary>
    public class utblAppUserSignature
    {
        public Guid Id { get; set; } = Guid.NewGuid();

        /// <summary>The officer (Sikkim GO sub).</summary>
        public string UserId { get; set; } = string.Empty;
        public UserSignatureKind Kind { get; set; }
        public byte[] Image { get; set; } = Array.Empty<byte>();
        public string ContentType { get; set; } = "image/png";
        public DateTime CreatedOn { get; set; } = DateTime.UtcNow;

        /// <summary>The administrator who uploaded it.</summary>
        public string UploadedById { get; set; } = string.Empty;

        /// <summary>When it was replaced or removed; null: in use.</summary>
        public DateTime? ReplacedOn { get; set; }

        /// <summary>The administrator who replaced or removed it.</summary>
        public string? ReplacedById { get; set; }
    }

    public enum UserSignatureKind : byte
    {
        Signature = 1,
        Stamp = 2
    }
}
