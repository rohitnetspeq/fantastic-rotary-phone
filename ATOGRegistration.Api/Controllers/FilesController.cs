using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ATOGRegistration.Application.DTOs;
using ATOGRegistration.Application.Interfaces;
using ATOGRegistration.Shared.Models;
using System.Security.Claims;

namespace ATOGRegistration.Api.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    [Authorize]
    public class FilesController : ControllerBase
    {
        private readonly IFileStorageService _fileStorageService;
        private readonly IFileAttachmentService _fileattAchmentService;
        private readonly ILogger<FilesController> _logger;

        public FilesController(IFileStorageService fileStorageService, IFileAttachmentService fileAttachmentService, ILogger<FilesController> logger)
        {
            _fileStorageService = fileStorageService;
            _fileattAchmentService = fileAttachmentService;
            _logger = logger;
        }
        /// Upload a file and optionally attach it to a form submission
        [HttpPost("upload")]
        public async Task<ActionResult<ApiResponseDto<FileUploadResponseDto>>> UploadFile(IFormFile file, [FromQuery] string? folder = null, [FromQuery] string? submissionId = null, [FromQuery] string? applicationId = null, [FromQuery] string? fieldName = null)
        {
            try
            {
                if (file == null || file.Length == 0)
                    return BadRequest(ApiResponseDto<FileUploadResponseDto>.Error("No file provided"));

                var urlPath = await _fileStorageService.SaveFileAsync(file, folder ?? "forms");

                var response = new FileUploadResponseDto
                {
                    FileUrl = urlPath,
                    FilePath = urlPath,
                    FileName = Path.GetFileName(urlPath),
                    //FileName= file.FileName,
                    FileSizeBytes = file.Length
                };

                // If submissionId and fieldName are provided, create a file attachment record
                if (!string.IsNullOrEmpty(submissionId) && !string.IsNullOrEmpty(fieldName) && !string.IsNullOrEmpty(applicationId))
                {
                    var userId = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "system";
                    var attachmentDto = new CreateFileAttachmentDto
                    {
                        FormSubmissionId = submissionId,
                        ApplicationId = applicationId,
                        FieldName = fieldName,
                        OriginalFileName = file.FileName,
                        StoredFileName = Path.GetFileName(urlPath),
                        //StoredFileName = file.FileName,
                        FilePath = urlPath,
                        FileUrl = urlPath,
                        ContentType = file.ContentType,
                        FileSizeBytes = file.Length
                    };

                    var attachmentResult = await _fileattAchmentService.CreateAttachmentAsync(attachmentDto, userId);
                    if (attachmentResult.IsSuccess && attachmentResult.Data != null)
                    {
                        response.FileId = attachmentResult.Data.Id;
                    }
                }

                return Ok(ApiResponseDto<FileUploadResponseDto>.Ok(response, "File uploaded successfully"));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error uploading file");
                return BadRequest(ApiResponseDto<FileUploadResponseDto>.Error(ex.Message));
            }
        }

        /// Upload a base64 file and optionally attach it to a form submission
        [HttpPost("upload-base64")]
        public async Task<ActionResult<ApiResponseDto<FileUploadResponseDto>>> UploadBase64([FromBody] Base64FileUploadDto uploadDto)
        {
            try
            {
                if (string.IsNullOrEmpty(uploadDto.Base64Content))
                    return BadRequest(ApiResponseDto<FileUploadResponseDto>.Error("No file content provided"));

                var urlPath = await _fileStorageService.SaveBase64FileAsync(
                    uploadDto.Base64Content,
                    uploadDto.FileName,
                    uploadDto.Folder ?? "forms");

                var response = new FileUploadResponseDto
                {
                    FileUrl = urlPath,
                    FilePath = urlPath,
                    //FileName = uploadDto.FileName,
                    FileName = Path.GetFileName(urlPath),
                    FileSizeBytes = EstimateBase64Size(uploadDto.Base64Content)
                };

                // If submissionId and fieldName are provided, create a file attachment record
                if (!string.IsNullOrEmpty(uploadDto.SubmissionId) && !string.IsNullOrEmpty(uploadDto.FieldName) && !string.IsNullOrEmpty(uploadDto.ApplicationId))
                {
                    var userId = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "system";
                    var attachmentDto = new CreateFileAttachmentDto
                    {
                        FormSubmissionId = uploadDto.SubmissionId,
                        ApplicationId = uploadDto.ApplicationId,
                        FieldName = uploadDto.FieldName,
                        OriginalFileName = uploadDto.FileName,
                        //StoredFileName = uploadDto.FileName,
                        StoredFileName = Path.GetFileName(urlPath),
                        FilePath = urlPath,
                        FileUrl = urlPath,
                        ContentType = GetContentTypeFromBase64(uploadDto.Base64Content),
                        FileSizeBytes = response.FileSizeBytes
                    };

                    var attachmentResult = await _fileattAchmentService.CreateAttachmentAsync(attachmentDto, userId);
                    if (attachmentResult.IsSuccess && attachmentResult.Data != null)
                    {
                        response.FileId = attachmentResult.Data.Id;
                    }
                }

                return Ok(ApiResponseDto<FileUploadResponseDto>.Ok(response, "File uploaded successfully"));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error uploading base64 file");
                return BadRequest(ApiResponseDto<FileUploadResponseDto>.Error(ex.Message));
            }
        }

        /// Delete a file from storage and its attachment record
        //[HttpDelete]
        [HttpDelete("delete")]
        public async Task<ActionResult<ApiResponseDto<bool>>> DeleteFile([FromQuery] string? filePath = null, [FromQuery] string? fileId = null)
        {
            try
            {
                var userId = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "system";

                // If fileId is provided, delete the attachment record and get the file path
                if (!string.IsNullOrEmpty(fileId))
                {
                    var attachmentResult = await _fileattAchmentService.GetAttachmentByIdAsync(fileId);
                    if (attachmentResult.IsSuccess && attachmentResult.Data != null)
                    {
                        filePath = attachmentResult.Data.FileUrl;
                        await _fileattAchmentService.DeleteAttachmentAsync(fileId, userId);
                    }
                }

                if (string.IsNullOrEmpty(filePath))
                    return BadRequest(ApiResponseDto<bool>.Error("Either filePath or fileId must be provided"));

                var deleted = await _fileStorageService.DeleteFileAsync(filePath);

                if (deleted)
                    return Ok(ApiResponseDto<bool>.Ok(true, "File deleted successfully"));

                return NotFound(ApiResponseDto<bool>.Error("File not found"));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error deleting file");
                return BadRequest(ApiResponseDto<bool>.Error(ex.Message));
            }
        }

        /// Get all file attachments for a form submission
        [HttpGet("submission/{submissionId}")]
        public async Task<ActionResult<ApiResponseDto<IEnumerable<FileAttachmentDto>>>> GetSubmissionAttachments(string submissionId)
        {
            try
            {
                var result = await _fileattAchmentService.GetAttachmentsBySubmissionAsync(submissionId);

                if (result.IsSuccess && result.Data != null)
                    return Ok(ApiResponseDto<IEnumerable<FileAttachmentDto>>.Ok(result.Data, "Attachments retrieved successfully"));

                return BadRequest(ApiResponseDto<IEnumerable<FileAttachmentDto>>.Error(result.Message ?? "Failed to retrieve attachments"));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error retrieving attachments for submission {SubmissionId}", submissionId);
                return BadRequest(ApiResponseDto<IEnumerable<FileAttachmentDto>>.Error(ex.Message));
            }
        }

        /// Get all file attachments for an application
        [HttpGet("application/{applicationId}")]
        public async Task<ActionResult<ApiResponseDto<IEnumerable<FileAttachmentDto>>>> GetApplicationAttachments(string applicationId)
        {
            try
            {
                var result = await _fileattAchmentService.GetAttachmentsByApplicationAsync(applicationId);

                if (result.IsSuccess && result.Data != null)
                    return Ok(ApiResponseDto<IEnumerable<FileAttachmentDto>>.Ok(result.Data, "Attachments retrieved successfully"));

                return BadRequest(ApiResponseDto<IEnumerable<FileAttachmentDto>>.Error(result.Message ?? "Failed to retrieve attachments"));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error retrieving attachments for application {ApplicationId}", applicationId);
                return BadRequest(ApiResponseDto<IEnumerable<FileAttachmentDto>>.Error(ex.Message));
            }
        }

        /// Get a file by its path (serves the actual file content)
        [HttpGet("serve")]
        [AllowAnonymous]
        public async Task<IActionResult> ServeFile([FromQuery] string path)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(path))
                    return BadRequest("File path is required");

                var fileResult = await _fileStorageService.GetFileAsync(path);

                if (!fileResult.IsSuccess || fileResult.Data == null)
                    return NotFound();

                return File(fileResult.Data.FileStream, fileResult.Data.ContentType, fileResult.Data.FileName);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error serving file {Path}", path);
                return NotFound();
            }
        }

        private long EstimateBase64Size(string base64String)
        {
            // Remove data URL prefix if present
            if (base64String.Contains(","))
                base64String = base64String.Split(',')[1];

            // Calculate actual file size from base64
            var padding = base64String.EndsWith("==") ? 2 : base64String.EndsWith("=") ? 1 : 0;
            return (base64String.Length * 3 / 4) - padding;
        }

        private string GetContentTypeFromBase64(string base64String)
        {
            if (base64String.StartsWith("data:"))
            {
                var endIndex = base64String.IndexOf(";");
                if (endIndex > 5)
                    return base64String.Substring(5, endIndex - 5);
            }
            return "application/octet-stream";
        }
    }
}
