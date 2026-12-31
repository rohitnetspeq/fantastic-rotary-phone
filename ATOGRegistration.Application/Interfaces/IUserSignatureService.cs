using ATOGRegistration.Application.DTOs;
using ATOGRegistration.Domain.Entities;
using ATOGRegistration.Shared.Models;

namespace ATOGRegistration.Application.Interfaces
{
    /// <summary>
    /// Officers' signature and rubber stamp images: kept by an administrator; certificates print the final
    /// approver's (LicenceDocumentService).
    /// </summary>
    public interface IUserSignatureService
    {
        /// <summary>The officer's images in use.</summary>
        Task<ApproverSignatureDto> GetAsync(string userId, CancellationToken cancellationToken = default);

        /// <summary>Which of these officers have which image in use.</summary>
        Task<IReadOnlySet<(string UserId, UserSignatureKind Kind)>> UploadedAsync(IReadOnlyCollection<string> userIds, CancellationToken cancellationToken = default);

        /// <summary>Puts a new image in use; the earlier one stays for the certificates approved with it.</summary>
        Task<Result> SaveAsync(string userId, UserSignatureKind kind, string imageBase64, string adminId, CancellationToken cancellationToken = default);

        /// <summary>Takes the image out of use for later approvals.</summary>
        Task<Result> RemoveAsync(string userId, UserSignatureKind kind, string adminId, CancellationToken cancellationToken = default);

        /// <summary>
        /// The image (data URI) for something the officer approved at <paramref name="approvedOn"/> (UTC): the one in use
        /// then; none then: the latest uploaded since. Null when there is none.
        /// </summary>
        Task<string?> GetForApprovalAsync(string userId, UserSignatureKind kind, DateTime approvedOn, CancellationToken cancellationToken = default);
    }
}
