using Microsoft.AspNetCore.Http;
using ATOGRegistration.Shared.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace ATOGRegistration.Application.Interfaces
{
    public interface IFileStorageService
    {
        /// <summary>
        /// Save uploaded file to server storage
        /// </summary>
        /// <param name="file">The uploaded file</param>
        /// <param name="folder">Optional subfolder (e.g., "forms", "avatars")</param>
        /// <returns>Relative URL path to the stored file</returns>
        Task<string> SaveFileAsync(IFormFile file, string? folder = null);

        /// <summary>
        /// Save base64 encoded file to server storage
        /// </summary>
        /// <param name="base64Content">Base64 encoded file content</param>
        /// <param name="fileName">Original filename</param>
        /// <param name="folder">Optional subfolder</param>
        /// <returns>Relative URL path to the stored file</returns>
        Task<string> SaveBase64FileAsync(string base64Content, string fileName, string? folder = null);

        /// <summary>
        /// Get file stream for serving
        /// </summary>
        /// <param name="urlPath">Relative URL path to the file</param>
        /// <returns>File stream result with content type and filename</returns>
        Task<Result<FileResponseDto>> GetFileAsync(string urlPath);

        /// <summary>
        /// Delete file from server storage
        /// </summary>
        /// <param name="filePath">Relative URL path to the file</param>
        Task<bool> DeleteFileAsync(string filePath);

        /// <summary>
        /// Get physical path from URL path
        /// </summary>
        /// <param name="urlPath">Relative URL path</param>
        /// <returns>Physical file path</returns>
        string GetPhysicalPath(string urlPath);

        /// <summary>
        /// Check if file exists
        /// </summary>
        /// <param name="urlPath">Relative URL path</param>
        bool FileExists(string urlPath);
    }

   
}
