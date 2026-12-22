using Microsoft.AspNetCore.Mvc;
using ATOGRegistration.Application.DTOs;
using ATOGRegistration.Http.Abstractions;
using ATOGRegistration.Shared.Models;

namespace ATOGRegistration.Web.Controllers
{
    public class FilesController : Controller
    {
        private readonly IHttpService _httpService;
        private readonly ILogger<FilesController> _logger;

        public FilesController(IHttpService httpService, ILogger<FilesController> logger)
        {
            _httpService = httpService;
            _logger = logger;
        }
        /// <summary>
        /// Proxy file serving requests to the API
        /// Path pattern: /Files/Serve?path=/uploads/forms/schema-images/filename.png
        /// &amp;inline=true shows it in the browser (e.g. a receipt previewed in a dialog) instead of downloading it.
        /// </summary>
        [HttpGet]
        [Route("Files/Serve")]
        public async Task<IActionResult> Serve([FromQuery] string path, [FromQuery] bool inline = false)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(path))
                    return BadRequest("File path is required");

                // Call API to get the file
                var response = await _httpService.GetFileAsync($"api/files/serve?path={Uri.EscapeDataString(path)}");

                if (response == null)
                    return NotFound();

                if (inline)
                {
                    var disposition = new Microsoft.Net.Http.Headers.ContentDispositionHeaderValue("inline");
                    if (!string.IsNullOrEmpty(response.FileName))
                        disposition.SetHttpFileName(response.FileName);
                    Response.Headers.ContentDisposition = disposition.ToString();
                    return File(response.FileStream, response.ContentType);
                }
                return File(response.FileStream, response.ContentType, response.FileName);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error serving file {Path}", path);
                return NotFound();
            }
        }
        [HttpPost]
        [ValidateAntiForgeryToken]
        [Route("Files/Upload")]
        public async Task<IActionResult> Upload(IFormFile file)
        {
            if (!ModelState.IsValid)
                return BadRequest(new { success = false, message = "The file could not be read. Please choose it again." });

            try
            {
                if (file == null || file.Length == 0)
                {
                    return BadRequest(new
                    {
                        success = false,
                        message = "No file selected."
                    });
                }
                /*
                 * Send file to API.
                 */
                var result = await _httpService.UploadFileAsync<ApiResponseDto<FileUploadResponseDto>>("api/files/upload?folder=forms", file);
                if (result == null || !result.Success || result.Data == null)
                {
                    return BadRequest(new
                    {
                        success = false,
                        message = result?.Message ?? "File upload failed."
                    });
                }
                /*
                 * Return data required by SurveyJS.
                 */
                //return Ok(new
                //{
                //    success = true,
                //    fileUrl = result.Data.FileUrl,
                //    filePath = result.Data.FilePath,
                //    fileName = result.Data.FileName,
                //    fileId = result.Data.FileId
                //});
                return Ok(new
                {
                    success = true,
                    fileUrl = Url.Action("Serve", "Files", new
                    {
                        path = result.Data.FilePath
                    }),
                    filePath = result.Data.FilePath,
                    fileName = result.Data.FileName,
                    fileId = result.Data.FileId
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error uploading file");
                return BadRequest(new
                {
                    success = false,

                    message = ex.Message
                });
            }
        }
        [HttpDelete]
        [ValidateAntiForgeryToken]
        [Route("Files/Delete")]
        public async Task<IActionResult> Delete([FromQuery] string filePath)
        {
            if (!ModelState.IsValid)
                return BadRequest(new { success = false, message = "Choose the file to remove." });

            try
            {
                if (string.IsNullOrWhiteSpace(filePath))
                {
                    return BadRequest(new
                    {
                        success = false,
                        message = "File path is required."
                    });
                }
                var result = await _httpService.DeleteAsync<ApiResponseDto<bool>>($"api/files/delete?filePath={Uri.EscapeDataString(filePath)}");
                if (result == null || !result.Success)
                {
                    return BadRequest(new
                    {
                        success = false,
                        message = result?.Message ?? "File deletion failed."
                    });
                }

                return Ok(new
                {
                    success = true,
                    message = "File deleted successfully."
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error deleting file");
                return BadRequest(new
                {
                    success = false,
                    message = ex.Message
                });
            }
        }
    }
}
