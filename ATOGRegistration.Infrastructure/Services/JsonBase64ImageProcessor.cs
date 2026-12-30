using Microsoft.Extensions.Logging;
using ATOGRegistration.Application.Interfaces;
using ATOGRegistration.Shared.Exceptions;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace ATOGRegistration.Infrastructure.Services
{
    /// <summary>
    /// Saves the base64 files (data: URIs) in form JSON to server storage (the API's wwwroot/uploads, through
    /// FileStorageService and its security scan), replacing each with a /Files/Serve link. Any file type the uploads
    /// accept is handled (pictures, signatures, PDFs, Word/Excel files), not only images.
    /// The JSON is read as JSON, not searched as text: System.Text.Json writes '+' as +, which a text search would
    /// cut short (the base64 then stayed in the database). A file that cannot be saved stops the save — refused by the
    /// upload checks with <see cref="UploadRejectedException"/> — so it is never kept as base64 in the database.
    /// </summary>
    public class JsonBase64ImageProcessor : IJsonBase64ImageProcessor
    {
        private readonly IFileStorageService _fileStorageService;
        private readonly ILogger<JsonBase64ImageProcessor> _logger;

        /// <summary>A whole JSON string value that is a base64 data URI.</summary>
        private static readonly Regex DataUriRegex = new(
            @"^data:(?<type>[\w.+-]+/[\w.+-]+)(;[\w.+-]+=[^;,]*)*;base64,(?<data>.*)$",
            RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.Singleline);

        /// <summary>A data URI in JSON text ('/' may be written as \/), for the quick checks.</summary>
        private static readonly Regex DataUriInTextRegex = new(
            @"data:[\w.+-]+(\\?/)[\w.+-]+(;[\w.+-]+=[^;,""]*)*;base64,",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private static readonly Dictionary<string, string> Extensions = new(StringComparer.OrdinalIgnoreCase)
        {
            ["image/jpeg"] = ".jpg",
            ["image/jpg"] = ".jpg",
            ["image/pjpeg"] = ".jpg",
            ["image/png"] = ".png",
            ["image/gif"] = ".gif",
            ["image/bmp"] = ".bmp",
            ["image/webp"] = ".webp",
            ["application/pdf"] = ".pdf",
            ["application/msword"] = ".doc",
            ["application/vnd.openxmlformats-officedocument.wordprocessingml.document"] = ".docx",
            ["application/vnd.ms-excel"] = ".xls",
            ["application/vnd.openxmlformats-officedocument.spreadsheetml.sheet"] = ".xlsx",
        };

        public JsonBase64ImageProcessor(IFileStorageService fileStorageService, ILogger<JsonBase64ImageProcessor> logger)
        {
            _fileStorageService = fileStorageService;
            _logger = logger;
        }

        public async Task<string> ProcessJsonAsync(string jsonContent, string folder = "forms")
        {
            if (!ContainsBase64Images(jsonContent))
                return jsonContent;

            JsonNode? root;
            try
            {
                root = JsonNode.Parse(jsonContent);
            }
            catch (JsonException ex)
            {
                _logger.LogError(ex, "Form JSON with base64 files is not valid JSON (folder {Folder})", folder);
                throw new UploadRejectedException("The form could not be read to store its files.");
            }

            var saved = await ProcessNodeAsync(root, folder);
            if (saved == 0)
                return jsonContent;

            _logger.LogInformation("Saved {Count} base64 files from form JSON to {Folder}", saved, folder);
            return root!.ToJsonString();
        }

        /// <summary>Replaces the data URIs under <paramref name="node"/>; returns how many were saved.</summary>
        private async Task<int> ProcessNodeAsync(JsonNode? node, string folder)
        {
            var saved = 0;
            switch (node)
            {
                case JsonObject obj:
                    foreach (var (key, child) in obj.ToList())
                    {
                        if (child is JsonValue value && await SaveAsync(value, obj, folder) is { } url)
                        {
                            obj[key] = url;
                            saved++;
                        }
                        else
                            saved += await ProcessNodeAsync(child, folder);
                    }
                    break;
                case JsonArray array:
                    for (var i = 0; i < array.Count; i++)
                    {
                        if (array[i] is JsonValue value && await SaveAsync(value, null, folder) is { } url)
                        {
                            array[i] = url;
                            saved++;
                        }
                        else
                            saved += await ProcessNodeAsync(array[i], folder);
                    }
                    break;
            }
            return saved;
        }

        /// <summary>Saves the value when it is a data URI and returns its /Files/Serve link; null otherwise.</summary>
        private async Task<string?> SaveAsync(JsonValue value, JsonObject? owner, string folder)
        {
            if (!value.TryGetValue<string>(out var text) || !text.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
                return null;
            var match = DataUriRegex.Match(text);
            if (!match.Success)
                return null;

            // A file question's answer is { name, type, content }: its name gives the type when the MIME type does not
            var extension = Extensions.GetValueOrDefault(match.Groups["type"].Value)
                ?? Path.GetExtension(owner?["name"] is JsonValue name && name.TryGetValue<string>(out var n) ? n : string.Empty);
            if (string.IsNullOrEmpty(extension))
                throw new UploadRejectedException($"A file in the form could not be accepted: {match.Groups["type"].Value} files are not allowed.");

            try
            {
                var fileUrl = await _fileStorageService.SaveBase64FileAsync(match.Groups["data"].Value, $"file{extension}", folder);
                return $"/Files/Serve?path={Uri.EscapeDataString(fileUrl)}";
            }
            catch (FormatException ex)
            {
                _logger.LogWarning(ex, "Damaged base64 file in folder {Folder}", folder);
                throw new UploadRejectedException("A file in the form could not be accepted: it is damaged. Please attach it again.");
            }
            catch (ArgumentException ex)
            {
                // Refused by the upload checks (type, size, folder, security scan): do not store it at all
                _logger.LogWarning(ex, "Base64 file refused in folder {Folder}", folder);
                throw new UploadRejectedException($"A file in the form could not be accepted: {ex.Message}");
            }
        }

        public async Task<T> ProcessJsonObjectAsync<T>(T jsonObject, string folder = "forms") where T : class
        {
            if (jsonObject == null)
                return jsonObject;

            var jsonString = JsonSerializer.Serialize(jsonObject);
            var processedJsonString = await ProcessJsonAsync(jsonString, folder);
            if (ReferenceEquals(processedJsonString, jsonString))
                return jsonObject;

            return JsonSerializer.Deserialize<T>(processedJsonString, new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
                ?? jsonObject;
        }

        public bool ContainsBase64Images(string jsonContent) =>
            !string.IsNullOrWhiteSpace(jsonContent) && DataUriInTextRegex.IsMatch(jsonContent);

        public int CountBase64Images(string jsonContent) =>
            string.IsNullOrWhiteSpace(jsonContent) ? 0 : DataUriInTextRegex.Matches(jsonContent).Count;
    }
}
