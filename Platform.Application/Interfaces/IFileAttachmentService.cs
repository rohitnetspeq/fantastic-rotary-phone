using Platform.Application.DTOs;
using Platform.Shared.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Platform.Application.Interfaces
{
    public interface IFileAttachmentService
    {
        Task<Result<FileAttachmentDto>> CreateAttachmentAsync(CreateFileAttachmentDto dto, string userId);
        Task<Result<IEnumerable<FileAttachmentDto>>> GetAttachmentsBySubmissionAsync(string submissionId);
        Task<Result<IEnumerable<FileAttachmentDto>>> GetAttachmentsByApplicationAsync(string applicationId);
        Task<Result<bool>> DeleteAttachmentAsync(string attachmentId, string userId);
        Task<Result<bool>> DeleteAttachmentsBySubmissionAsync(string submissionId);
        Task<Result<FileAttachmentDto>> GetAttachmentByIdAsync(string attachmentId);
    }
}
