using Microsoft.Extensions.Logging;
using ATOGRegistration.Application.Interfaces;
using ATOGRegistration.Shared.Exceptions;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace ATOGRegistration.Infrastructure.Services
{
    /// <summary>
    /// Service to extract base64 images from JSON and save them to server storage (the API's wwwroot/uploads, through
    /// FileStorageService and its security scan), replacing each with a /Files/Serve link. An image the upload checks
    /// refuse stops the save with <see cref="UploadRejectedException"/>, so it is never kept as base64 in the database.
    /// </summary>
    public class JsonBase64ImageProcessor : IJsonBase64ImageProcessor
    {
        private readonly IFileStorageService _fileStorageService;
        private readonly ILogger<JsonBase64ImageProcessor> _logger;

        // Regex to match base64 image data URIs
        private static readonly Regex Base64ImageRegex = new Regex(
            @"data:image\/(png|jpg|jpeg|gif|bmp|webp);base64,([A-Za-z0-9+/=]+)",
            RegexOptions.Compiled | RegexOptions.IgnoreCase
        );

        public JsonBase64ImageProcessor(IFileStorageService fileStorageService, ILogger<JsonBase64ImageProcessor> logger)
        {
            _fileStorageService = fileStorageService;
            _logger = logger;
        }

        public async Task<string> ProcessJsonAsync(string jsonContent, string folder = "forms")
        {
            try
            {
                if (string.IsNullOrWhiteSpace(jsonContent))
                    return jsonContent;

                var matches = Base64ImageRegex.Matches(jsonContent);

                if (matches.Count == 0)
                {
                    _logger.LogDebug("No base64 images found in JSON");
                    return jsonContent;
                }

                _logger.LogInformation("Found {Count} base64 images to process", matches.Count);

                var processedJson = jsonContent;
                var processedCount = 0;

                foreach (Match match in matches)
                {
                    try
                    {
                        var fullMatch = match.Value;
                        var imageType = match.Groups[1].Value;
                        var base64Data = match.Groups[2].Value;

                        // Generate filename based on image type
                        var fileName = $"image_{Guid.NewGuid()}.{imageType}";

                        // Save the base64 image to storage (returns: /uploads/forms/schema-images/file.png)
                        var fileUrl = await _fileStorageService.SaveBase64FileAsync(fullMatch, fileName, folder);

                        // Convert to Web proxy URL format: /Files/Serve?path=/uploads/...
                        var proxyUrl = $"/Files/Serve?path={Uri.EscapeDataString(fileUrl)}";

                        // Replace the base64 string with the proxy URL
                        processedJson = processedJson.Replace(fullMatch, proxyUrl);
                        processedCount++;

                        _logger.LogDebug("Processed base64 image {Index}/{Total}: {FileName} -> {ProxyUrl}",
                            processedCount, matches.Count, fileName, proxyUrl);
                    }
                    catch (ArgumentException ex)
                    {
                        // Refused by the upload checks (type, size, folder, security scan): do not store it at all
                        _logger.LogWarning(ex, "Base64 image refused in folder {Folder}", folder);
                        throw new UploadRejectedException($"An image in the form could not be accepted: {ex.Message}");
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex, "Error processing base64 image match");
                        // Continue processing other images even if one fails (e.g. disk error)
                    }
                }

                _logger.LogInformation("Successfully processed {Count} base64 images", processedCount);
                return processedJson;
            }
            catch (UploadRejectedException)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error processing JSON for base64 images");
                // Return original content if processing fails
                return jsonContent;
            }
        }

        public async Task<T> ProcessJsonObjectAsync<T>(T jsonObject, string folder = "forms") where T : class
        {
            try
            {
                if (jsonObject == null)
                    return jsonObject;

                // Serialize to JSON string
                var jsonString = JsonSerializer.Serialize(jsonObject, new JsonSerializerOptions
                {
                    WriteIndented = false
                });

                // Process base64 images
                var processedJsonString = await ProcessJsonAsync(jsonString, folder);

                // Deserialize back to object
                var processedObject = JsonSerializer.Deserialize<T>(processedJsonString, new JsonSerializerOptions
                {
                    PropertyNameCaseInsensitive = true
                });

                return processedObject ?? jsonObject;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error processing JSON object for base64 images");
                return jsonObject;
            }
        }

        public bool ContainsBase64Images(string jsonContent)
        {
            if (string.IsNullOrWhiteSpace(jsonContent))
                return false;

            return Base64ImageRegex.IsMatch(jsonContent);
        }

        public int CountBase64Images(string jsonContent)
        {
            if (string.IsNullOrWhiteSpace(jsonContent))
                return 0;

            return Base64ImageRegex.Matches(jsonContent).Count;
        }
    }

}
