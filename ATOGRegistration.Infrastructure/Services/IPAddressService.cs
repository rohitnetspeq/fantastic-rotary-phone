using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using ATOGRegistration.Application.DTOs;
using ATOGRegistration.Application.Interfaces;
using ATOGRegistration.Infrastructure.Data;
using ATOGRegistration.Shared.Models;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace ATOGRegistration.Infrastructure.Services
{
    public class IPAddressService : IIPAddressService
    {
        private readonly ApplicationDbContext _context;
        private readonly ILogger<IPAddressService> _logger;
        private readonly IHttpContextAccessor _httpContextAccessor;

        public IPAddressService(ApplicationDbContext context, ILogger<IPAddressService> logger, IHttpContextAccessor httpContextAccessor)
        {
            _context = context;
            _logger = logger;
            _httpContextAccessor = httpContextAccessor;
        }

        public Task<Result<string>> GetIPAddress()
        {
            var context = _httpContextAccessor.HttpContext;
            if (context == null)
            {
                // Return a failure result if called outside of an active HTTP request context
                return Task.FromResult(Result<string>.Fail("HTTP Context is not available."));
            }
            // 1. Check for standard proxy headers (Cloudflare, AWS, Nginx, IIS)
            var forwardedHeader = context.Request.Headers["X-Forwarded-For"].FirstOrDefault();
            if (!string.IsNullOrEmpty(forwardedHeader))
            {
                var actualIp = forwardedHeader.Split(',').FirstOrDefault()?.Trim();
                if (!string.IsNullOrEmpty(actualIp))
                {
                    return Task.FromResult(Result<string>.Succeed(actualIp));
                }
            }
            // 2. Fallback to standard network connection information
            var remoteIp = context.Connection.RemoteIpAddress?.ToString();
            if (string.IsNullOrEmpty(remoteIp))
            {
                return Task.FromResult(Result<string>.Fail("Unable to resolve client IP address."));
            }
            // Normalize IPv6 local loopback to readable IPv4 format
            if (remoteIp == "::1")
            {
                remoteIp = "127.0.0.1";
            }
            return Task.FromResult(Result<string>.Succeed(remoteIp));
        }
        public async Task<Result<string>> GetProfileNameByUserIdAsync(string userId)
        {
            if (string.IsNullOrWhiteSpace(userId))
            {
                return Result<string>.Fail("User ID cannot be empty.");
            }
            // Fetch only the Name column from your User/Profile table to optimize performance
            var profileName = await _context.Users.Where(u => u.Id == userId).Select(u => u.UserName).FirstOrDefaultAsync();
            if (string.IsNullOrEmpty(profileName))
            {
                return Result<string>.Fail($"Profile not found for User ID: {userId}");
            }
            return Result<string>.Succeed(profileName);
        }
        #region Server Side Validation
        public List<FormValidationErrorDto> Validate(string schemaJson, Dictionary<string, object> formData)
        {
            var errors = new List<FormValidationErrorDto>();
            if (string.IsNullOrWhiteSpace(schemaJson))
            {
                return errors;
            }
            using var document = JsonDocument.Parse(schemaJson);
            ValidateElement(document.RootElement, formData, errors, true);
            return errors;
        }
        private void ValidateElement(JsonElement element, Dictionary<string, object> formData, List<FormValidationErrorDto> errors, bool parentVisible)
        {
            if (element.ValueKind != JsonValueKind.Object)
                return;
            var elementType = GetStringProperty(element, "type");
            var fieldName = GetStringProperty(element, "name");
            var fieldTitle = GetStringProperty(element, "title") ?? fieldName ?? "Field";
            // Ignore HTML elements
            if (elementType == "html")
                return;
            // Evaluate this element's own visibility
            var currentVisible = parentVisible && IsVisible(element, formData);
            if (!currentVisible)
                return;
            // "Filled later" questions, panels and pages are answered at a workflow step, not when applying; the
            // form page checks them when a step unlocks them (filled-later.js)
            if (element.TryGetProperty("filledLater", out var filledLater) && filledLater.ValueKind == JsonValueKind.True)
                return;
            // Normal question
            if (!string.IsNullOrWhiteSpace(fieldName))
            {
                ValidateQuestion(element, fieldName, fieldTitle, formData, errors);
            }
            // Normal panel / page
            if (element.TryGetProperty("elements", out var elements))
            {
                foreach (var child in elements.EnumerateArray())
                {
                    ValidateElement(child, formData, errors, currentVisible);
                }
            }

            // Pages
            if (element.TryGetProperty("pages", out var pages))
            {
                foreach (var page in pages.EnumerateArray())
                {
                    ValidateElement(page, formData, errors, currentVisible);
                }
            }

            // Dynamic panels
            if (elementType == "paneldynamic")
            {
                ValidateDynamicPanel(
                    element,
                    formData,
                    errors);
            }
        }
        private void ValidateQuestion(JsonElement element, string fieldName, string fieldTitle, Dictionary<string, object> formData, List<FormValidationErrorDto> errors)
        {
            // Check visibleIf
            if (!IsVisible(element, formData))
            {
                // Field is not applicable.
                return;
            }
            // Check required
            var isRequired = element.TryGetProperty("isRequired", out var requiredProperty) && requiredProperty.ValueKind == JsonValueKind.True;
            if (isRequired)
            {
                if (!formData.TryGetValue(fieldName, out var value) || IsEmpty(value))
                {
                    errors.Add(new FormValidationErrorDto
                    {
                        FieldName = fieldName,
                        FieldTitle = fieldTitle,
                        Message = $"{fieldTitle} is required."
                    });
                    // Don't run additional validators
                    // against an empty value.
                    return;
                }
            }
            // If field has value, validate it.
            if (formData.TryGetValue(fieldName, out var fieldValue) && !IsEmpty(fieldValue))
            {
                ValidateValidators(element, fieldName, fieldTitle, fieldValue, errors);
                ValidateInputType(element, fieldName, fieldTitle, fieldValue, errors);
            }
        }
        private bool IsEmpty(object? value)
        {
            if (value == null)
                return true;
            if (value is JsonElement element)
            {
                if (element.ValueKind == JsonValueKind.Null || element.ValueKind == JsonValueKind.Undefined)
                {
                    return true;
                }
                if (element.ValueKind == JsonValueKind.String)
                {
                    return string.IsNullOrWhiteSpace(element.GetString());
                }
                if (element.ValueKind == JsonValueKind.Array)
                {
                    return element.GetArrayLength() == 0;
                }
                return false;
            }
            if (value is string text)
                return string.IsNullOrWhiteSpace(text);

            return false;
        }
        private bool IsVisible(JsonElement element, Dictionary<string, object> formData)
        {
            if (!element.TryGetProperty("visibleIf", out var visibleProperty))
            {
                return true;
            }
            var expression = visibleProperty.GetString();
            if (string.IsNullOrWhiteSpace(expression))
                return true;
            return EvaluateExpression(expression, formData);
        }
        private bool EvaluateExpression(string expression, Dictionary<string, object> formData)
        {
            /*Example: {samepermanentpresent} = 'No'  */
            var match = Regex.Match(expression, @"^\{(.+?)\}\s*=\s*'(.+?)'$", RegexOptions.IgnoreCase);
            if (!match.Success)
            {
                // Unsupported expression.
                // Do NOT validate the field.
                return false;
            }

            var fieldName = match.Groups[1].Value.Trim();
            var expectedValue = match.Groups[2].Value.Trim();
            if (!formData.TryGetValue(fieldName, out var actualValue))
            {
                return false;
            }
            var actualValueString = GetStringValue(actualValue);
            return string.Equals(actualValueString, expectedValue, StringComparison.OrdinalIgnoreCase);
        }
        private string? GetStringValue(object? value)
        {
            if (value == null)
                return null;

            if (value is JsonElement element)
            {
                return element.ValueKind switch
                {
                    JsonValueKind.String => element.GetString(),

                    JsonValueKind.Number => element.ToString(),

                    JsonValueKind.True => "true",

                    JsonValueKind.False => "false",

                    _ => element.ToString()
                };
            }
            return Convert.ToString(value, CultureInfo.InvariantCulture);
        }
        private string? GetStringProperty(JsonElement element, string propertyName)
        {
            if (!element.TryGetProperty(propertyName, out var property))
            {
                return null;
            }
            return property.ValueKind == JsonValueKind.String ? property.GetString() : property.ToString();
        }
        private void ValidateValidators(JsonElement element, string fieldName, string fieldTitle, object value, List<FormValidationErrorDto> errors)
        {
            if (!element.TryGetProperty("validators", out var validators))
            {
                return;
            }
            if (validators.ValueKind != JsonValueKind.Array)
            {
                return;
            }
            foreach (var validator in validators.EnumerateArray())
            {
                var validatorType = GetStringProperty(validator, "type");
                switch (validatorType)
                {
                    case "text":
                        ValidateText(validator, fieldName, fieldTitle, value, errors);
                        break;
                    case "numeric":
                        ValidateNumeric(validator, fieldName, fieldTitle, value, errors);
                        break;
                    case "regex":
                        ValidateRegex(validator, fieldName, fieldTitle, value, errors);
                        break;
                }
            }
        }
        private void ValidateText(JsonElement validator, string fieldName, string fieldTitle, object value, List<FormValidationErrorDto> errors)
        {
            var text = GetStringValue(value) ?? string.Empty;

            if (validator.TryGetProperty("minLength", out var minProperty))
            {
                var minLength = minProperty.GetInt32();

                if (text.Length < minLength)
                {
                    errors.Add(new FormValidationErrorDto
                    {
                        FieldName = fieldName,
                        FieldTitle = fieldTitle,
                        Message = $"{fieldTitle} must contain at least {minLength} characters."
                    });
                }
            }

            if (validator.TryGetProperty("maxLength", out var maxProperty))
            {
                var maxLength = maxProperty.GetInt32();

                if (text.Length > maxLength)
                {
                    errors.Add(new FormValidationErrorDto
                    {
                        FieldName = fieldName,
                        FieldTitle = fieldTitle,
                        Message = $"{fieldTitle} cannot exceed {maxLength} characters."
                    });
                }
            }
        }
        private void ValidateNumeric(JsonElement validator, string fieldName, string fieldTitle, object value, List<FormValidationErrorDto> errors)
        {
            var text = GetStringValue(value);
            if (!decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out var number))
            {
                errors.Add(new FormValidationErrorDto
                {
                    FieldName = fieldName,
                    FieldTitle = fieldTitle,
                    Message = $"{fieldTitle} must be a valid number."
                });

                return;
            }
            // minValue
            if (validator.TryGetProperty("minValue", out var minProperty))
            {
                var min = GetDecimalValue(minProperty);
                if (min.HasValue && number < min.Value)
                {
                    errors.Add(new FormValidationErrorDto
                    {
                        FieldName = fieldName,
                        FieldTitle = fieldTitle,
                        Message = $"{fieldTitle} must be at least {min.Value}."
                    });
                }
            }

            // maxValue
            if (validator.TryGetProperty("maxValue", out var maxProperty))
            {
                var max = GetDecimalValue(maxProperty);

                if (max.HasValue && number > max.Value)
                {
                    errors.Add(new FormValidationErrorDto
                    {
                        FieldName = fieldName,
                        FieldTitle = fieldTitle,
                        Message = $"{fieldTitle} cannot be greater than {max.Value}."
                    });
                }
            }
        }
        private void ValidateRegex(JsonElement validator, string fieldName, string fieldTitle, object value, List<FormValidationErrorDto> errors)
        {
            var pattern = GetStringProperty(validator, "regex");
            if (string.IsNullOrWhiteSpace(pattern))
                return;
            var text = GetStringValue(value) ?? string.Empty;
            bool isValid;
            try
            {
                isValid = Regex.IsMatch(text, pattern);
            }
            catch
            {
                // Invalid regex in SchemaJson.
                // This should ideally be caught
                // when Admin saves the form schema.
                return;
            }

            if (!isValid)
            {
                var message = GetStringProperty(validator, "text") ?? $"{fieldTitle} has an invalid format.";

                errors.Add(new FormValidationErrorDto
                {
                    FieldName = fieldName,
                    FieldTitle = fieldTitle,
                    Message = message
                });
            }
        }
        private void ValidateInputType(JsonElement element, string fieldName, string fieldTitle, object value, List<FormValidationErrorDto> errors)
        {
            var inputType = GetStringProperty(element, "inputType");
            if (inputType != "number")
                return;
            var text = GetStringValue(value);
            if (!decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out var number))
            {
                errors.Add(new FormValidationErrorDto
                {
                    FieldName = fieldName,
                    FieldTitle = fieldTitle,
                    Message = $"{fieldTitle} must be a valid number."
                });

                return;
            }

            // min
            if (element.TryGetProperty("min", out var minProperty))
            {
                var min = GetDecimalValue(minProperty);
                if (min.HasValue && number < min.Value)
                {
                    errors.Add(new FormValidationErrorDto
                    {
                        FieldName = fieldName,
                        FieldTitle = fieldTitle,
                        Message = $"{fieldTitle} cannot be less than {min.Value}."
                    });
                }
            }

            // max
            if (element.TryGetProperty("max", out var maxProperty))
            {
                var max = GetDecimalValue(maxProperty);
                if (max.HasValue && number > max.Value)
                {
                    errors.Add(new FormValidationErrorDto
                    {
                        FieldName = fieldName,
                        FieldTitle = fieldTitle,
                        Message = $"{fieldTitle} cannot be greater than {max.Value}."
                    });
                }
            }
        }
        private void ValidateDynamicPanel(JsonElement element, Dictionary<string, object> formData, List<FormValidationErrorDto> errors)
        {
            var panelName = GetStringProperty(element, "name");
            if (string.IsNullOrWhiteSpace(panelName))
                return;
            if (!formData.TryGetValue(panelName, out var panelValue))
            {
                return;
            }
            if (panelValue is not JsonElement panelElement)
                return;
            if (panelElement.ValueKind != JsonValueKind.Array)
            {
                return;
            }
            if (!element.TryGetProperty("templateElements", out var templates))
            {
                return;
            }
            foreach (var row in panelElement.EnumerateArray())
            {
                if (row.ValueKind != JsonValueKind.Object)
                {
                    continue;
                }
                var rowData = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
                foreach (var property in row.EnumerateObject())
                {
                    rowData[property.Name] = property.Value;
                }
                foreach (var template in templates.EnumerateArray())
                {
                    ValidateElement(template, rowData, errors, true);
                }
            }
        }
        private decimal? GetDecimalValue(JsonElement element)
        {
            if (element.ValueKind == JsonValueKind.Number)
            {
                if (element.TryGetDecimal(out var number))
                {
                    return number;
                }
                return null;
            }

            if (element.ValueKind == JsonValueKind.String)
            {
                var value = element.GetString();
                if (string.IsNullOrWhiteSpace(value))
                {
                    return null;
                }

                if (decimal.TryParse(value, System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out var number))
                {
                    return number;
                }
            }

            return null;
        }
        #endregion
    }
}
