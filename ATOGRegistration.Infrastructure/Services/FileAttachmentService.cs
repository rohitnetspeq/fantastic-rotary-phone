using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using ATOGRegistration.Application.DTOs;
using ATOGRegistration.Application.Interfaces;
using ATOGRegistration.Domain.Entities;
using ATOGRegistration.Infrastructure.Data;
using ATOGRegistration.Shared.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace ATOGRegistration.Infrastructure.Services
{
    public class FileAttachmentService : IFileAttachmentService
    {
        private readonly ApplicationDbContext _context;
        private readonly ILogger<FileAttachmentService> _logger;

        public FileAttachmentService(ApplicationDbContext context, ILogger<FileAttachmentService> logger)
        {
            _context = context;
            _logger = logger;
        }

        public async Task<Result<FileAttachmentDto>> CreateAttachmentAsync(CreateFileAttachmentDto dto, string userId)
        {
            try
            {
                var attachment = new utblFormBuilderFileAttachment
                {
                    FormSubmissionId = dto.FormSubmissionId,
                    ApplicationId = dto.ApplicationId,
                    FieldName = dto.FieldName,
                    OriginalFileName = dto.OriginalFileName,
                    StoredFileName = dto.StoredFileName,
                    FilePath = dto.FilePath,
                    FileUrl = dto.FileUrl,
                    ContentType = dto.ContentType,
                    FileSizeBytes = dto.FileSizeBytes,
                    UploadedById = userId,
                    UploadedOn = DateTime.UtcNow
                };

                _context.utblFormBuilderFileAttachments.Add(attachment);
                await _context.SaveChangesAsync();

                _logger.LogInformation("File attachment created: {AttachmentId} for submission {SubmissionId}",
                    attachment.Id, dto.FormSubmissionId);

                return Result<FileAttachmentDto>.Succeed(MapToDto(attachment, await UploaderNamesAsync(new[] { attachment })));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error creating file attachment for submission {SubmissionId}", dto.FormSubmissionId);
                return Result<FileAttachmentDto>.Fail($"Failed to create file attachment: {ex.Message}");
            }
        }

        public async Task<Result<IEnumerable<FileAttachmentDto>>> GetAttachmentsBySubmissionAsync(string submissionId)
        {
            try
            {
                var attachments = await _context.utblFormBuilderFileAttachments.Where(fa => fa.FormSubmissionId == submissionId && !fa.IsDeleted).OrderBy(fa => fa.UploadedOn).ToListAsync();

                var names = await UploaderNamesAsync(attachments);
                var dtos = attachments.Select(a => MapToDto(a, names)).ToList();
                return Result<IEnumerable<FileAttachmentDto>>.Succeed(dtos);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error retrieving attachments for submission {SubmissionId}", submissionId);
                return Result<IEnumerable<FileAttachmentDto>>.Fail($"Failed to retrieve attachments: {ex.Message}");
            }
        }

        public async Task<Result<IEnumerable<FileAttachmentDto>>> GetAttachmentsByApplicationAsync(string applicationId)
        {
            try
            {
                var attachments = await _context.utblFormBuilderFileAttachments
                    .Where(fa => fa.ApplicationId == applicationId && !fa.IsDeleted)
                    .OrderBy(fa => fa.UploadedOn)
                    .ToListAsync();

                var names = await UploaderNamesAsync(attachments);
                var dtos = attachments.Select(a => MapToDto(a, names)).ToList();
                return Result<IEnumerable<FileAttachmentDto>>.Succeed(dtos);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error retrieving attachments for application {ApplicationId}", applicationId);
                return Result<IEnumerable<FileAttachmentDto>>.Fail($"Failed to retrieve attachments: {ex.Message}");
            }
        }

        public async Task<Result<bool>> DeleteAttachmentAsync(string attachmentId, string userId)
        {
            try
            {
                var attachment = await _context.utblFormBuilderFileAttachments.FindAsync(attachmentId);
                if (attachment == null)
                    return Result<bool>.Fail("File attachment not found");

                attachment.IsDeleted = true;
                attachment.DeletedOn = DateTime.UtcNow;

                await _context.SaveChangesAsync();

                _logger.LogInformation("File attachment {AttachmentId} marked as deleted by user {UserId}",
                    attachmentId, userId);

                return Result<bool>.Succeed(true);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error deleting attachment {AttachmentId}", attachmentId);
                return Result<bool>.Fail($"Failed to delete attachment: {ex.Message}");
            }
        }

        public async Task<Result<bool>> DeleteAttachmentsBySubmissionAsync(string submissionId)
        {
            try
            {
                var attachments = await _context.utblFormBuilderFileAttachments
                    .Where(fa => fa.FormSubmissionId == submissionId && !fa.IsDeleted)
                    .ToListAsync();

                foreach (var attachment in attachments)
                {
                    attachment.IsDeleted = true;
                    attachment.DeletedOn = DateTime.UtcNow;
                }

                await _context.SaveChangesAsync();

                _logger.LogInformation("All attachments for submission {SubmissionId} marked as deleted", submissionId);

                return Result<bool>.Succeed(true);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error deleting attachments for submission {SubmissionId}", submissionId);
                return Result<bool>.Fail($"Failed to delete attachments: {ex.Message}");
            }
        }

        public async Task<Result<FileAttachmentDto>> GetAttachmentByIdAsync(string attachmentId)
        {
            try
            {
                var attachment = await _context.utblFormBuilderFileAttachments
                    .FirstOrDefaultAsync(fa => fa.Id == attachmentId && !fa.IsDeleted);

                if (attachment == null)
                    return Result<FileAttachmentDto>.Fail("File attachment not found");

                return Result<FileAttachmentDto>.Succeed(MapToDto(attachment, await UploaderNamesAsync(new[] { attachment })));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error retrieving attachment {AttachmentId}", attachmentId);
                return Result<FileAttachmentDto>.Fail($"Failed to retrieve attachment: {ex.Message}");
            }
        }

        /// <summary>The user names Sikkim GO gave the uploaders (utblUserProfiles), by sub.</summary>
        private async Task<Dictionary<string, string>> UploaderNamesAsync(IEnumerable<utblFormBuilderFileAttachment> attachments)
        {
            var ids = attachments.Select(a => a.UploadedById).Where(id => !string.IsNullOrEmpty(id)).Distinct().ToList();
            return await _context.utblUserProfiles.AsNoTracking().Where(p => ids.Contains(p.UserId))
                .ToDictionaryAsync(p => p.UserId, p => p.UserName ?? p.Name);
        }

        private FileAttachmentDto MapToDto(utblFormBuilderFileAttachment attachment, IReadOnlyDictionary<string, string> names)
        {
            return new FileAttachmentDto
            {
                Id = attachment.Id,
                FormSubmissionId = attachment.FormSubmissionId,
                ApplicationId = attachment.ApplicationId,
                FieldName = attachment.FieldName,
                OriginalFileName = attachment.OriginalFileName,
                FileUrl = attachment.FileUrl,
                ContentType = attachment.ContentType,
                FileSizeBytes = attachment.FileSizeBytes,
                FileSizeFormatted = FormatFileSize(attachment.FileSizeBytes),
                UploadedOn = attachment.UploadedOn,
                UploadedByName = names.GetValueOrDefault(attachment.UploadedById) ?? "Unknown"
            };
        }

        private string FormatFileSize(long bytes)
        {
            string[] sizes = { "B", "KB", "MB", "GB", "TB" };
            double len = bytes;
            int order = 0;
            while (len >= 1024 && order < sizes.Length - 1)
            {
                order++;
                len = len / 1024;
            }
            return $"{len:0.##} {sizes[order]}";
        }
    }
}
