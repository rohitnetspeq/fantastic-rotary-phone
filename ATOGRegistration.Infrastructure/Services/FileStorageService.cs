using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ATOGRegistration.Application.Interfaces;
using ATOGRegistration.Shared.Exceptions;
using ATOGRegistration.Shared.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace ATOGRegistration.Infrastructure.Services
{
    public class FileStorageService : IFileStorageService
    {
        private readonly IHostEnvironment _environment;
        private readonly ILogger<FileStorageService> _logger;
        private readonly IFileSecurityScanner _scanner;
        private const string UploadsFolderName = "uploads";
        private readonly long MaxFileSize = 10 * 1024 * 1024; // 10MB
        private readonly string[] AllowedExtensions = { ".jpg", ".jpeg", ".png", ".gif", ".bmp", ".webp", ".pdf", ".doc", ".docx", ".xls", ".xlsx" };
        private readonly string[] AllowedFolders = { "forms", "profile-images", "documents", "applications" };

        public FileStorageService(IHostEnvironment environment, ILogger<FileStorageService> logger, IFileSecurityScanner scanner)
        {
            _scanner = scanner;
            _environment = environment;
            _logger = logger;
        }
        //public async Task<string> SaveFileAsync(IFormFile file, string? folder = null)
        //{
        //    try
        //    {
        //        if (file == null || file.Length == 0)
        //            throw new ArgumentException("File is empty");

        //        if (file.Length > MaxFileSize)
        //            throw new ArgumentException($"File size exceeds maximum allowed size of {MaxFileSize / 1024 / 1024}MB");

        //        var extension = Path.GetExtension(file.FileName).ToLowerInvariant();
        //        if (!AllowedExtensions.Contains(extension))
        //            throw new ArgumentException($"File type {extension} is not allowed");

        //        var uniqueFileName = $"{Guid.NewGuid()}{extension}";

        //        // Get wwwroot path from ContentRootPath
        //        var wwwrootPath = Path.Combine(_environment.ContentRootPath, "wwwroot");
        //        var uploadsPath = Path.Combine(wwwrootPath, UploadsFolderName);

        //        if (!string.IsNullOrEmpty(folder))
        //            uploadsPath = Path.Combine(uploadsPath, folder);

        //        if (!Directory.Exists(uploadsPath))
        //            Directory.CreateDirectory(uploadsPath);

        //        var filePath = Path.Combine(uploadsPath, uniqueFileName);

        //        using (var stream = new FileStream(filePath, FileMode.Create))
        //        {
        //            await file.CopyToAsync(stream);
        //        }

        //        var urlPath = string.IsNullOrEmpty(folder)
        //            ? $"/{UploadsFolderName}/{uniqueFileName}"
        //            : $"/{UploadsFolderName}/{folder}/{uniqueFileName}";

        //        _logger.LogInformation("File saved successfully: {FilePath}", urlPath);
        //        return urlPath;
        //    }
        //    catch (Exception ex)
        //    {
        //        _logger.LogError(ex, "Error saving file {FileName}", file?.FileName);
        //        throw;
        //    }
        //}
        public async Task<string> SaveFileAsync(IFormFile file, string? folder = null)
        {
            try
            {
                if (file == null || file.Length == 0)
                    throw new ArgumentException("File is empty");

                if (file.Length > MaxFileSize)
                {
                    throw new ArgumentException($"File size exceeds maximum allowed size of " + $"{MaxFileSize / 1024 / 1024}MB");
                }
                var extension = Path.GetExtension(file.FileName).ToLowerInvariant();
                if (string.IsNullOrWhiteSpace(extension) || !AllowedExtensions.Contains(extension))
                {
                    throw new ArgumentException($"File type {extension} is not allowed");
                }
                // Security check before anything is written (type, content, macros, scripts, antivirus)
                byte[] fileBytes;
                await using (var upload = file.OpenReadStream())
                using (var buffer = new MemoryStream((int)file.Length))
                {
                    await upload.CopyToAsync(buffer);
                    fileBytes = buffer.ToArray();
                }
                await EnsureSafeAsync(fileBytes, file.FileName);

                // Get safe logical folder
                var safeFolder = GetSafeFolder(folder);

                // Generate unique file name
                var uniqueFileName = $"{Guid.NewGuid()}{extension}";

                // API wwwroot
                var wwwrootPath = Path.Combine(_environment.ContentRootPath, "wwwroot");

                // Physical folder
                var uploadsPath = Path.Combine(wwwrootPath, UploadsFolderName, safeFolder.Replace('/', Path.DirectorySeparatorChar));

                // Create directory
                if (!Directory.Exists(uploadsPath))
                {
                    Directory.CreateDirectory(uploadsPath);
                }
                // Physical file path
                var physicalFilePath = Path.Combine(uploadsPath, uniqueFileName);
                // Save file
                await File.WriteAllBytesAsync(physicalFilePath, fileBytes);
                // Relative path to store in DB
                var urlPath = $"/{UploadsFolderName}/{safeFolder}/{uniqueFileName}";
                //var urlPath = $"/{UploadsFolderName}/" + $"{safeFolder}/" + $"{uniqueFileName}";
                _logger.LogInformation("File saved successfully: {FilePath}", urlPath);
                return urlPath;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error saving file {FileName}", file?.FileName);
                throw;
            }
        }

        //public async Task<string> SaveBase64FileAsync(string base64Content, string fileName, string? folder = null)
        //{
        //    try
        //    {
        //        if (base64Content.Contains(","))
        //            base64Content = base64Content.Split(',')[1];

        //        var fileBytes = Convert.FromBase64String(base64Content);

        //        if (fileBytes.Length > MaxFileSize)
        //            throw new ArgumentException($"File size exceeds maximum allowed size of {MaxFileSize / 1024 / 1024}MB");

        //        var extension = Path.GetExtension(fileName).ToLowerInvariant();
        //        if (string.IsNullOrEmpty(extension)) extension = ".bin";

        //        if (!AllowedExtensions.Contains(extension))
        //            throw new ArgumentException($"File type {extension} is not allowed");

        //        var uniqueFileName = $"{Guid.NewGuid()}{extension}";

        //        // Get wwwroot path from ContentRootPath
        //        var wwwrootPath = Path.Combine(_environment.ContentRootPath, "wwwroot");
        //        var uploadsPath = Path.Combine(wwwrootPath, UploadsFolderName);

        //        if (!string.IsNullOrEmpty(folder))
        //            uploadsPath = Path.Combine(uploadsPath, folder);

        //        if (!Directory.Exists(uploadsPath))
        //            Directory.CreateDirectory(uploadsPath);

        //        var filePath = Path.Combine(uploadsPath, uniqueFileName);
        //        await File.WriteAllBytesAsync(filePath, fileBytes);

        //        var urlPath = string.IsNullOrEmpty(folder)
        //            ? $"/{UploadsFolderName}/{uniqueFileName}"
        //            : $"/{UploadsFolderName}/{folder}/{uniqueFileName}";

        //        _logger.LogInformation("Base64 file saved successfully: {FilePath}", urlPath);
        //        return urlPath;
        //    }
        //    catch (Exception ex)
        //    {
        //        _logger.LogError(ex, "Error saving base64 file {FileName}", fileName);
        //        throw;
        //    }
        //}
        public async Task<string> SaveBase64FileAsync(string base64Content, string fileName, string? folder = null)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(base64Content))
                {
                    throw new ArgumentException("File content is empty.");
                }

                if (string.IsNullOrWhiteSpace(fileName))
                {
                    throw new ArgumentException("File name is required.");
                }
                /*
                 * Remove Base64 prefix
                 * Example:
                 * data:image/jpeg;base64,...
                 */
                if (base64Content.Contains(","))
                {
                    base64Content = base64Content.Split(',', 2)[1];
                }
                var fileBytes = Convert.FromBase64String(base64Content);
                if (fileBytes.Length > MaxFileSize)
                {
                    throw new ArgumentException($"File size exceeds maximum allowed size of " + $"{MaxFileSize / 1024 / 1024}MB");
                }

                /* Validate extension */
                var extension = Path.GetExtension(fileName).ToLowerInvariant();
                if (string.IsNullOrWhiteSpace(extension))
                {
                    throw new ArgumentException("File extension is required.");
                }
                if (!AllowedExtensions.Contains(extension))
                {
                    throw new ArgumentException($"File type {extension} is not allowed.");
                }

                /* Security check before anything is written */
                await EnsureSafeAsync(fileBytes, fileName);

                /* Validate folder */
                var safeFolder = GetSafeFolder(folder);

                /*Generate unique physical filename*/
                var uniqueFileName = $"{Guid.NewGuid()}{extension}";

                /*API wwwroot*/
                var wwwrootPath = Path.Combine(_environment.ContentRootPath, "wwwroot");
                /* Physical folder */
                var uploadsPath = Path.Combine(wwwrootPath, UploadsFolderName, safeFolder.Replace('/', Path.DirectorySeparatorChar));

                if (!Directory.Exists(uploadsPath))
                {
                    Directory.CreateDirectory(uploadsPath);
                }

                /* Physical file location */
                var physicalFilePath = Path.Combine(uploadsPath, uniqueFileName);

                /* Save physical file */
                await File.WriteAllBytesAsync(physicalFilePath, fileBytes);

                /*
                 * Return relative path
                 * IMPORTANT:
                 * This is what should be saved
                 * in database.
                 */
                var urlPath = $"/{UploadsFolderName}/{safeFolder}/{uniqueFileName}";

                _logger.LogInformation("Base64 file saved successfully: {FilePath}", urlPath);
                return urlPath;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error saving base64 file {FileName}", fileName);
                throw;
            }
        }
        public async Task<bool> DeleteFileAsync(string filePath)
        {
            try
            {
                var physicalPath = GetPhysicalPath(filePath);

                if (File.Exists(physicalPath))
                {
                    await Task.Run(() => File.Delete(physicalPath));
                    _logger.LogInformation("File deleted successfully: {FilePath}", filePath);
                    return true;
                }

                _logger.LogWarning("File not found for deletion: {FilePath}", filePath);
                return false;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error deleting file {FilePath}", filePath);
                return false;
            }
        }
        public async Task<Result<FileResponseDto>> GetFileAsync(string urlPath)
        {
            try
            {
                var physicalPath = GetPhysicalPath(urlPath);

                if (!File.Exists(physicalPath))
                {
                    _logger.LogWarning("File not found: {FilePath}", urlPath);
                    return Result<FileResponseDto>.Fail("File not found");
                }

                var fileStream = new FileStream(physicalPath, FileMode.Open, FileAccess.Read, FileShare.Read);
                var contentType = GetContentType(physicalPath);
                var fileName = Path.GetFileName(physicalPath);

                var result = new FileResponseDto
                {
                    FileStream = fileStream,
                    ContentType = contentType,
                    FileName = fileName
                };

                await Task.CompletedTask;
                return Result<FileResponseDto>.Succeed(result);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting file {FilePath}", urlPath);
                return Result<FileResponseDto>.Fail($"Error retrieving file: {ex.Message}");
            }
        }

        private string GetContentType(string filePath)
        {
            var extension = Path.GetExtension(filePath).ToLowerInvariant();
            return extension switch
            {
                ".jpg" or ".jpeg" => "image/jpeg",
                ".png" => "image/png",
                ".gif" => "image/gif",
                ".pdf" => "application/pdf",
                ".doc" => "application/msword",
                ".docx" => "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
                ".xls" => "application/vnd.ms-excel",
                ".xlsx" => "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                _ => "application/octet-stream"
            };
        }

        //public string GetPhysicalPath(string urlPath)
        //{
        //    urlPath = urlPath.TrimStart('/');
        //    var wwwrootPath = Path.Combine(_environment.ContentRootPath, "wwwroot");
        //    return Path.Combine(wwwrootPath, urlPath.Replace('/', Path.DirectorySeparatorChar));
        //}

        public string GetPhysicalPath(string urlPath)
        {
            if (string.IsNullOrWhiteSpace(urlPath))
            {
                throw new ArgumentException("File path is required.");
            }
            // Remove starting slash
            //urlPath = urlPath.TrimStart('/', '\\');
            urlPath = urlPath.Replace('\\', '/').Trim();
            urlPath = urlPath.TrimStart('/');
            if (!urlPath.StartsWith(UploadsFolderName + "/", StringComparison.OrdinalIgnoreCase))
            {
                throw new UnauthorizedAccessException("Invalid file path.");
            }
            var wwwrootPath = Path.Combine(_environment.ContentRootPath, "wwwroot");
            var uploadsRoot = Path.GetFullPath(Path.Combine(wwwrootPath, UploadsFolderName));
            var requestedPath = Path.GetFullPath(Path.Combine(wwwrootPath, urlPath.Replace('/', Path.DirectorySeparatorChar)));

            // Security validation
            if (!requestedPath.StartsWith(uploadsRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            {
                throw new UnauthorizedAccessException("Invalid file path.");
            }
            return requestedPath;
        }
        /// <summary>Refuses the upload (ArgumentException with the reason, as for the other upload checks) unless the scanner passes it.</summary>
        private async Task EnsureSafeAsync(byte[] content, string fileName)
        {
            var scan = await _scanner.ScanAsync(content, fileName);
            if (!scan.IsSafe)
                throw new UploadRejectedException(scan.Reason ?? "The file is not allowed.");
        }

        public bool FileExists(string urlPath)
        {
            var physicalPath = GetPhysicalPath(urlPath);
            return File.Exists(physicalPath);
        }
        private static readonly Regex SafeFolderPart = new("^[A-Za-z0-9_-]{1,64}$", RegexOptions.Compiled);

        /// <summary>
        /// An allowed root folder, optionally with up to three sub-folders (e.g. "forms/schema-images",
        /// "forms/submissions/{applicationId}"). Each part may only contain letters, digits, '-' and '_', so a folder
        /// can never leave the uploads root.
        /// </summary>
        private string GetSafeFolder(string? folder)
        {
            // Default folder
            if (string.IsNullOrWhiteSpace(folder))
                return "forms";

            var parts = folder.Replace('\\', '/').Trim('/').Split('/');
            if (!AllowedFolders.Contains(parts[0], StringComparer.OrdinalIgnoreCase)
                || parts.Length > 4
                || parts.Any(p => !SafeFolderPart.IsMatch(p)))
            {
                throw new UploadRejectedException("Invalid upload folder.");
            }
            return string.Join('/', parts);
        }
    }
}
