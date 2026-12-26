using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using ATOGRegistration.Shared.Exceptions;
using ATOGRegistration.Application.DTOs;
using ATOGRegistration.Application.Interfaces;
using ATOGRegistration.Domain.Entities;
using ATOGRegistration.Domain.Enums;
using ATOGRegistration.Infrastructure.Data;
using ATOGRegistration.Infrastructure.Services;
using ATOGRegistration.Shared.Models;
using System.Globalization;
using System.IO;
using System.Reflection.Emit;
using System.Text.Json;
using System.Threading;


namespace ATOGRegistration.Infrastructure.Services
{
    public class FormBuilderService : IFormBuilderService
    {
        private readonly ILogger<FormBuilderService> _logger;
        private readonly IJsonBase64ImageProcessor _imageProcessor;
        private readonly ApplicationDbContext _context;
        private readonly IIPAddressService _ipService;

        public FormBuilderService(ILogger<FormBuilderService> logger, IJsonBase64ImageProcessor imageProcessor, ApplicationDbContext context, IIPAddressService ipService)
        {
            _context = context;
            _logger = logger;
            _imageProcessor = imageProcessor;
            _ipService = ipService;
        }
        public async Task<Result> CreateAsync(CreateFormDefinitionDto model, string userId)
        {
            try
            {
                // Process base64 images in schema JSON and convert to file URLs
                var processedSchemaJson = model.SchemaJson ?? "{}";
                if (_imageProcessor.ContainsBase64Images(processedSchemaJson))
                {
                    _logger.LogInformation("Processing {Count} base64 images in form schema", _imageProcessor.CountBase64Images(processedSchemaJson));
                    processedSchemaJson = await _imageProcessor.ProcessJsonAsync(processedSchemaJson, "forms/schema-images");
                }

                var formDef = new utblFormBuilderFormDefinition
                {
                    Name = model.Name,
                    Description = model.Description,
                    Category = model.Category ?? string.Empty,
                    Version = 1,
                    Status = FormStatus.Draft,
                    SchemaJson = processedSchemaJson,
                    CreatedById = userId,
                    CreatedOn = DateTime.UtcNow
                };

                _context.utblFormBuilderFormDefinitions.Add(formDef);
                await _context.SaveChangesAsync();

                // Call the service cleanly using your required pattern
                var ipResult = await _ipService.GetIPAddress();
                var userName = await _ipService.GetProfileNameByUserIdAsync(userId);
                var auditLog = new utblGenAuditLog
                {
                    //AuditLogID = Guid.NewGuid(),
                    SourceName = "utblFormBuilderFormDefinitions",
                    IDCode = formDef.Id,
                    Action = $"Create {formDef.Name}",
                    Status = "Draft",
                    IPAddress = ipResult.Data,
                    ActionTakenBy = userId,
                    ActionTakenByName = userName.Data,
                };

                _context.utblGenAuditLogs.Add(auditLog);
                await _context.SaveChangesAsync();
                _logger.LogInformation("Form definition {FormName} created by user {UserId}", model.Name, userId);

                var dto = MapToDto(formDef);
                return Result<FormDefinitionDto>.Succeed(dto, "Success :Form definition created successfully");

            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error creating form definition");
                return Result.Fail(ex is UploadRejectedException ? ex.Message : "Error: creating form definition");
            }
        }
        public async Task<Result<FormDefinitionDto>> GetByIdAsync(string id)
        {
            try
            {
                var formDef = await _context.utblFormBuilderFormDefinitions.FirstOrDefaultAsync(f => f.Id == id);
                //var formDef = await _context.utblFormBuilderFormDefinitions.FirstOrDefaultAsync(f => f.Id == id);
                if (formDef == null)
                {
                    return Result<FormDefinitionDto>.Fail("Form definition not found");
                }
                return Result<FormDefinitionDto>.Succeed(new FormDefinitionDto()
                {
                    Id = formDef.Id,
                    Name = formDef.Name,
                    Description = formDef.Description,
                    Category = formDef.Category,
                    Version = formDef.Version,
                    Status = formDef.Status.ToString(),
                    SchemaJson = formDef.SchemaJson, // Complete SurveyJS JSON schema
                    CreatedOn = formDef.CreatedOn,
                    //CreatedBy = formDef.CreatedBy?.FullName,
                    LastModifiedOn = formDef.LastModifiedOn,
                    //LastModifiedBy = formDef.LastModifiedBy?.FullName,
                    PublishedOn = formDef.PublishedOn
                });


            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error retrieving form definition {FormId}", id);
                return Result<FormDefinitionDto>.Fail("Error retrieving form definition");
            }
        }
        public async Task<Result<FormPaginatedResult<FormDefinitionDto>>> GetAllAsync(PagedRequest request)
        {
            try
            {
                var query = _context.utblFormBuilderFormDefinitions.AsQueryable();
                if (!string.IsNullOrEmpty(request.SearchTerm))
                {
                    query = query.Where(f => f.Name.Contains(request.SearchTerm) || f.Description.Contains(request.SearchTerm));
                }
                if (!string.IsNullOrEmpty(request.Status))
                {
                    if (Enum.TryParse<FormStatus>(request.Status, out var status))
                    {
                        query = query.Where(f => f.Status == status);
                    }
                }
                var totalCount = await query.CountAsync();
                var formDefinitions = await query.OrderByDescending(f => f.CreatedOn).Skip((request.Page - 1) * request.PageSize).Take(request.PageSize).ToListAsync();
                // Map to DTOs in-memory
                var items = formDefinitions.Select(f => MapToDto(f)).ToList();

                var result = new FormPaginatedResult<FormDefinitionDto>(items, totalCount, request.Page, request.PageSize);
                return Result<FormPaginatedResult<FormDefinitionDto>>.Succeed(result);

                //var parSearchTerm = new SqlParameter("@SearchTerm", DBNull.Value);
                //if (!string.IsNullOrEmpty(request.SearchTerm))
                //    parSearchTerm.Value = request.SearchTerm;
                ////var parDescription = new SqlParameter("@Description", );
                //var parStatus = new SqlParameter("@Status", DBNull.Value);
                //if (!string.IsNullOrEmpty(request.Status))
                //{
                //    if (Enum.TryParse<FormStatus>(request.Status, out var status))
                //        parStatus.Value = (int)status;
                //}
                //var formDef = await _context.FormDefinitionDtos.FromSqlRaw("udspFormBuilderFormList @SearchTerm, @Status", parSearchTerm, parStatus).ToListAsync();
                //var totalCount = formDef.Count;
                //var formDefinitions = formDef.Skip((request.Page - 1) * request.PageSize).Take(request.PageSize).ToList();
                //foreach (var item in formDef)
                //{
                //    if (int.TryParse(item.Status, out var statusValue) && Enum.IsDefined(typeof(FormStatus), statusValue))
                //    {
                //        item.Status = ((FormStatus)statusValue).ToString();
                //    }
                //    else
                //    {
                //        item.Status = "Draft";
                //    }
                //}
                //return PaginatedResult<FormDefinitionDto>.Create(formDefinitions, totalCount, request.PageNumber, request.PageSize);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error retrieving form definitions");
                return Result<FormPaginatedResult<FormDefinitionDto>>.Fail("Error retrieving form definitions");
            }
        }
        public async Task<Result<FormDefinitionDto>> UpdateAsync(string id, UpdateFormDefinitionDto request, string userId)
        {
            try
            {
                //var formDef = await _context.utblFormBuilderFormDefinitions.FirstOrDefaultAsync(f => f.Id == id);
                var formDef = await _context.utblFormBuilderFormDefinitions.Include(f => f.Versions).FirstOrDefaultAsync(f => f.Id == id);
                if (formDef == null)
                {
                    return Result<FormDefinitionDto>.Fail("Form definition not found");
                }
                var isPublishing = false;
                var wasPublished = formDef.Status == FormStatus.Published;
                var schemaChanged = false;

                // Update metadata if provided
                if (!string.IsNullOrEmpty(request.Name))
                    formDef.Name = request.Name;

                if (!string.IsNullOrEmpty(request.Description))
                    formDef.Description = request.Description;

                if (!string.IsNullOrEmpty(request.Category))
                    formDef.Category = request.Category;

                // Update schema if provided
                if (!string.IsNullOrEmpty(request.SchemaJson))
                {
                    // Process base64 images in schema JSON and convert to file URLs
                    var processedSchemaJson = request.SchemaJson;
                    if (_imageProcessor.ContainsBase64Images(processedSchemaJson))
                    {
                        _logger.LogInformation("Processing {Count} base64 images in updated form schema",
                            _imageProcessor.CountBase64Images(processedSchemaJson));
                        processedSchemaJson = await _imageProcessor.ProcessJsonAsync(processedSchemaJson, "forms/schema-images");
                    }

                    schemaChanged = formDef.SchemaJson != processedSchemaJson;
                    formDef.SchemaJson = processedSchemaJson;
                }
                // Handle status changes and versioning
                if (!string.IsNullOrEmpty(request.Status))
                {
                    if (Enum.TryParse<FormStatus>(request.Status, out var status))
                    {
                        // Check if this is first publish OR publishing after being draft
                        if (status == FormStatus.Published && formDef.Status != FormStatus.Published)
                        {
                            isPublishing = true;
                            formDef.Status = FormStatus.Published;
                            formDef.PublishedOn = DateTime.UtcNow;

                            // Create Version 1 on first publish (if no versions exist)
                            if (!formDef.Versions.Any())
                            {
                                formDef.Version++; // Becomes 1
                                await CreateVersionAsync(formDef, "Form published", userId);
                            }
                        }
                        else
                        {
                            formDef.Status = status;
                        }
                    }
                }

                // If published and schema changed (not during initial publish), create new version
                if (wasPublished && schemaChanged && !isPublishing)
                {
                    formDef.Version++;
                    await CreateVersionAsync(formDef, "Schema updated", userId);
                }

                formDef.LastModifiedById = userId;
                formDef.LastModifiedOn = DateTime.UtcNow;
                await _context.SaveChangesAsync();

                // Call the service cleanly using your required pattern
                var ipResult = await _ipService.GetIPAddress();
                var userName = await _ipService.GetProfileNameByUserIdAsync(userId);
                var auditLog = new utblGenAuditLog
                {
                    //AuditLogID = Guid.NewGuid(),
                    SourceName = "utblFormBuilderFormDefinitions",
                    IDCode = formDef.Id,
                    Action = $"Update {formDef.Name} ",
                    Status = request.Status,
                    IPAddress = ipResult.Data,
                    ActionTakenBy = userId,
                    ActionTakenByName = userName.Data,
                };
                _context.utblGenAuditLogs.Add(auditLog);
                await _context.SaveChangesAsync();
                _logger.LogInformation("Form definition {FormId} updated by user {UserId}", id, userId);
                var dto = MapToDto(formDef);
                return Result<FormDefinitionDto>.Succeed(dto, "Success :Form definition updated successfully");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error updating form definition {FormId}", id);
                return Result<FormDefinitionDto>.Fail(ex is UploadRejectedException ? ex.Message : "Error updating form definition");
            }
        }
        public async Task<Result<bool>> DeleteAsync(string id, string userId)
        {
            try
            {
                var formDef = await _context.utblFormBuilderFormDefinitions.FindAsync(id);
                if (formDef == null)
                {
                    return Result<bool>.Fail("Form definition not found");
                }

                //_context.utblFormBuilderFormDefinitions.Remove(formDef);
                // Soft delete - only change status
                formDef.LastModifiedById = userId;
                formDef.LastModifiedOn = DateTime.UtcNow;
                formDef.Status = FormStatus.Archived;
                await _context.SaveChangesAsync();
                // Call the service cleanly using your required pattern
                var ipResult = await _ipService.GetIPAddress();
                var userName = await _ipService.GetProfileNameByUserIdAsync(userId);
                var auditLog = new utblGenAuditLog
                {
                    //AuditLogID = Guid.NewGuid(),
                    SourceName = "utblFormBuilderFormDefinitions",
                    IDCode = formDef.Id,
                    Action = $"Delete/Archived {formDef.Name}",
                    Status = "Archived",
                    IPAddress = ipResult.Data,
                    ActionTakenBy = userId,
                    ActionTakenByName = userName.Data,
                };
                _context.utblGenAuditLogs.Add(auditLog);
                await _context.SaveChangesAsync();
                _logger.LogInformation("Form definition {FormId} archived successfully", id);
                return Result<bool>.Succeed(true, "Form definition archived successfully");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error deleting form definition {FormId}", id);
                return Result<bool>.Fail("Error deleting form definition");
            }
        }
        public async Task<Result<FormDefinitionDto>> PublishAsync(string id, string userId)
        {
            try
            {
                var formDef = await _context.utblFormBuilderFormDefinitions.Include(f => f.Versions).FirstOrDefaultAsync(f => f.Id == id);
                if (formDef == null)
                {
                    return Result<FormDefinitionDto>.Fail("Form definition not found");
                }
                // If this is first publish or schema has changed since last version, create a version
                if (formDef.Status != FormStatus.Published || !formDef.Versions.Any())
                {
                    // Increment version number BEFORE creating snapshot
                    formDef.Version++;
                    // Create version snapshot with the new version number
                    await CreateVersionAsync(formDef, "Form published", userId);
                }
                formDef.Status = FormStatus.Published;
                formDef.PublishedOn = DateTime.UtcNow;
                formDef.LastModifiedById = userId;
                formDef.LastModifiedOn = DateTime.UtcNow;
                await _context.SaveChangesAsync();
                var ipResult = await _ipService.GetIPAddress();
                var userName = await _ipService.GetProfileNameByUserIdAsync(userId);
                var auditLog = new utblGenAuditLog
                {
                    //AuditLogID = Guid.NewGuid(),
                    SourceName = "utblFormBuilderFormDefinitions",
                    IDCode = formDef.Id,
                    Action = $"Published {formDef.Name}",
                    Status = "Published",
                    IPAddress = ipResult.Data,
                    ActionTakenBy = userId,
                    ActionTakenByName = userName.Data,
                };
                _context.utblGenAuditLogs.Add(auditLog);
                await _context.SaveChangesAsync();
                _logger.LogInformation("Form definition {FormId} published by user {UserId}", id, userId);
                var dto = MapToDto(formDef);
                return Result<FormDefinitionDto>.Succeed(dto, "Form definition published successfully");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error publishing form definition {FormId}", id);
                return Result<FormDefinitionDto>.Fail("Error publishing form definition");
            }
        }
        public async Task<Result<FormDefinitionDto>> SaveSchemaAsync(string id, string schemaJson, string userId)
        {
            try
            {
                var formDef = await _context.utblFormBuilderFormDefinitions.Include(f => f.Versions).FirstOrDefaultAsync(f => f.Id == id);

                if (formDef == null)
                {
                    return Result<FormDefinitionDto>.Fail("Form definition not found");
                }

                // If the form is published and the schema is changing, create a version
                if (formDef.Status == FormStatus.Published && formDef.SchemaJson != schemaJson)
                {
                    // Increment version BEFORE creating snapshot
                    formDef.Version++;
                    await CreateVersionAsync(formDef, "Schema updated", userId);
                }

                formDef.SchemaJson = schemaJson;
                formDef.LastModifiedById = userId;
                formDef.LastModifiedOn = DateTime.UtcNow;
                await _context.SaveChangesAsync();

                var ipResult = await _ipService.GetIPAddress();
                var userName = await _ipService.GetProfileNameByUserIdAsync(userId);
                var auditLog = new utblGenAuditLog
                {
                    //AuditLogID = Guid.NewGuid(),
                    SourceName = "utblFormBuilderFormDefinitions",
                    IDCode = formDef.Id,
                    Action = $"Update Schema of  {formDef.Name}",
                    Status = "",
                    IPAddress = ipResult.Data,
                    ActionTakenBy = userId,
                    ActionTakenByName = userName.Data,
                };
                _context.utblGenAuditLogs.Add(auditLog);
                await _context.SaveChangesAsync();
                _logger.LogInformation("Schema saved for form definition {FormId} by user {UserId}", id, userId);

                var dto = MapToDto(formDef);
                return Result<FormDefinitionDto>.Succeed(dto, "Schema saved successfully");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error saving schema for form definition {FormId}", id);
                return Result<FormDefinitionDto>.Fail("Error saving schema");
            }
        }
        public async Task<Result<FormDefinitionDto>> GetPublishedVersionAsync(string id)
        {
            try
            {
                // Officer report forms are never opened as an application, whatever their status
                var formDef = await _context.utblFormBuilderFormDefinitions.FirstOrDefaultAsync(f => f.Id == id && f.Status == FormStatus.Published
                    && f.Audience == FormAudience.Applicant);

                if (formDef == null)
                {
                    return Result<FormDefinitionDto>.Fail("Published form definition not found");
                }

                var dto = MapToDto(formDef);
                return Result<FormDefinitionDto>.Succeed(dto);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error retrieving published form definition {FormId}", id);
                return Result<FormDefinitionDto>.Fail("Error retrieving published form definition");
            }
        }
        public async Task<Result<List<FormListItem>>> GetActiveAsync()
        {
            try
            {
                var result = await _context.utblFormBuilderFormDefinitions
                    .Where(x => x.Status == FormStatus.Published && x.Audience == FormAudience.Applicant)
                    .Select(x => new FormListItem
                    {
                        Id = x.Id,
                        Name = x.Name,
                        Description = x.Description,
                        Version = x.Version
                    })
                    .ToListAsync();

                return Result<List<FormListItem>>.Succeed(result);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error retrieving form definitions");
                return Result<List<FormListItem>>.Fail("Error retrieving form definitions");
            }
        }

        private async Task CreateVersionAsync(utblFormBuilderFormDefinition formDef, string changeLog, string userId)
        {
            var version = new utblFormBuilderFormVersion
            {
                Id = Guid.NewGuid().ToString(),
                FormDefinitionId = formDef.Id,
                VersionNumber = formDef.Version,
                SchemaJson = formDef.SchemaJson,
                ChangeLog = changeLog,
                CreatedById = userId,
                CreatedOn = DateTime.UtcNow
            };

            await _context.utblFormBuilderFormVersions.AddAsync(version);
            _logger.LogInformation("Created version {Version} for form {FormId}", version.VersionNumber, formDef.Id);
        }
        private FormDefinitionDto MapToDto(utblFormBuilderFormDefinition formDef)
        {
            return new FormDefinitionDto
            {
                Id = formDef.Id,
                Name = formDef.Name,
                Description = formDef.Description,
                Category = formDef.Category,
                Version = formDef.Version,
                Status = formDef.Status.ToString(),
                SchemaJson = formDef.SchemaJson, // Complete SurveyJS JSON schema
                CreatedOn = formDef.CreatedOn,
                //CreatedBy = formDef.CreatedBy?.FullName,
                LastModifiedOn = formDef.LastModifiedOn,
                //LastModifiedBy = formDef.LastModifiedBy?.FullName,
                PublishedOn = formDef.PublishedOn
            };
        }

        #region Form Version
        public async Task<Result<List<FormDefinitionDto>>> GetVersionHistoryAsync(string id)
        {
            try
            {
                // Get the form definition to get name and metadata
                var formDef = await _context.utblFormBuilderFormDefinitions
                    .FirstOrDefaultAsync(f => f.Id == id);

                if (formDef == null)
                {
                    return Result<List<FormDefinitionDto>>.Fail("Form definition not found");
                }

                // Get all versions from FormVersions table (includes current version)
                var versions = await _context.utblFormBuilderFormVersions
                    .Where(v => v.FormDefinitionId == id)
                    .OrderByDescending(v => v.VersionNumber)
                    .ToListAsync();

                var dtos = new List<FormDefinitionDto>();

                // Convert all versions to DTOs
                // The latest version (highest VersionNumber) matches formDef.Version
                foreach (var version in versions)
                {
                    var isCurrentVersion = version.VersionNumber == formDef.Version;
                    dtos.Add(new FormDefinitionDto
                    {
                        Id = version.Id,
                        Name = $"{formDef.Name} (v{version.VersionNumber})",
                        Description = formDef.Description,
                        Category = formDef.Category,
                        Version = version.VersionNumber,
                        Status = isCurrentVersion ? formDef.Status.ToString() : "Archived",
                        SchemaJson = version.SchemaJson,
                        CreatedOn = version.CreatedOn,
                        LastModifiedOn = version.CreatedOn,
                        PublishedOn = isCurrentVersion ? formDef.PublishedOn : null
                    });
                }

                return Result<List<FormDefinitionDto>>.Succeed(dtos);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error retrieving version history for form {FormId}", id);
                return Result<List<FormDefinitionDto>>.Fail("Error retrieving version history");
            }
        }
        public async Task<Result<FormVersionDto>> GetVersionByNumberAsync(string formId, int versionNumber)
        {
            try
            {
                var version = await _context.utblFormBuilderFormVersions
                    .FirstOrDefaultAsync(v => v.FormDefinitionId == formId && v.VersionNumber == versionNumber);

                if (version == null)
                {
                    return Result<FormVersionDto>.Fail("Version not found");
                }

                var dto = new FormVersionDto
                {
                    Id = version.Id,
                    FormDefinitionId = version.FormDefinitionId,
                    VersionNumber = version.VersionNumber,
                    SchemaJson = version.SchemaJson,
                    ChangeLog = version.ChangeLog,
                    CreatedById = version.CreatedById,
                    CreatedOn = version.CreatedOn
                };

                return Result<FormVersionDto>.Succeed(dto);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error retrieving version {VersionNumber} for form {FormId}", versionNumber, formId);
                return Result<FormVersionDto>.Fail("Error retrieving version");
            }
        }

        public async Task<Result<FormDefinitionDto>> RestoreVersionAsync(string formId, int versionNumber, string userId)
        {
            try
            {
                var formDef = await _context.utblFormBuilderFormDefinitions
                    .Include(f => f.Versions)
                    .FirstOrDefaultAsync(f => f.Id == formId);

                if (formDef == null)
                {
                    return Result<FormDefinitionDto>.Fail("Form definition not found");
                }

                var version = formDef.Versions.FirstOrDefault(v => v.VersionNumber == versionNumber);
                if (version == null)
                {
                    return Result<FormDefinitionDto>.Fail($"Version {versionNumber} not found");
                }

                // Create a version of the current state before restoring
                if (formDef.Status == FormStatus.Published)
                {
                    // Increment version BEFORE creating snapshot
                    formDef.Version++;
                    await CreateVersionAsync(formDef, $"Before restoring to v{versionNumber}", userId);
                }

                // Restore the schema
                formDef.SchemaJson = version.SchemaJson;
                formDef.LastModifiedById = userId;
                formDef.LastModifiedOn = DateTime.UtcNow;

                await _context.SaveChangesAsync();

                _logger.LogInformation("Restored form {FormId} to version {VersionNumber} by user {UserId}",
                    formId, versionNumber, userId);

                var dto = MapToDto(formDef);
                return Result<FormDefinitionDto>.Succeed(dto, $"Form restored to version {versionNumber}");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error restoring form {FormId} to version {VersionNumber}", formId, versionNumber);
                return Result<FormDefinitionDto>.Fail("Error restoring version");
            }
        }

        public async Task<Result<VersionComparisonDto>> CompareVersionsAsync(string formId, int version1, int version2)
        {
            try
            {
                var formDef = await _context.utblFormBuilderFormDefinitions
                    .Include(f => f.Versions)
                    .FirstOrDefaultAsync(f => f.Id == formId);

                if (formDef == null)
                {
                    return Result<VersionComparisonDto>.Fail("Form definition not found");
                }

                // Get version 1
                FormVersionDto? v1Dto = null;
                if (version1 == formDef.Version)
                {
                    v1Dto = new FormVersionDto
                    {
                        Id = formDef.Id,
                        FormDefinitionId = formDef.Id,
                        VersionNumber = formDef.Version,
                        SchemaJson = formDef.SchemaJson,
                        ChangeLog = "Current version",
                        CreatedById = formDef.LastModifiedById ?? formDef.CreatedById,
                        CreatedOn = formDef.LastModifiedOn ?? formDef.CreatedOn
                    };
                }
                else
                {
                    var v1 = formDef.Versions.FirstOrDefault(v => v.VersionNumber == version1);
                    if (v1 == null)
                    {
                        return Result<VersionComparisonDto>.Fail($"Version {version1} not found");
                    }
                    v1Dto = new FormVersionDto
                    {
                        Id = v1.Id,
                        FormDefinitionId = v1.FormDefinitionId,
                        VersionNumber = v1.VersionNumber,
                        SchemaJson = v1.SchemaJson,
                        ChangeLog = v1.ChangeLog,
                        CreatedById = v1.CreatedById,
                        CreatedOn = v1.CreatedOn
                    };
                }

                // Get version 2
                FormVersionDto? v2Dto = null;
                if (version2 == formDef.Version)
                {
                    v2Dto = new FormVersionDto
                    {
                        Id = formDef.Id,
                        FormDefinitionId = formDef.Id,
                        VersionNumber = formDef.Version,
                        SchemaJson = formDef.SchemaJson,
                        ChangeLog = "Current version",
                        CreatedById = formDef.LastModifiedById ?? formDef.CreatedById,
                        CreatedOn = formDef.LastModifiedOn ?? formDef.CreatedOn
                    };
                }
                else
                {
                    var v2 = formDef.Versions.FirstOrDefault(v => v.VersionNumber == version2);
                    if (v2 == null)
                    {
                        return Result<VersionComparisonDto>.Fail($"Version {version2} not found");
                    }
                    v2Dto = new FormVersionDto
                    {
                        Id = v2.Id,
                        FormDefinitionId = v2.FormDefinitionId,
                        VersionNumber = v2.VersionNumber,
                        SchemaJson = v2.SchemaJson,
                        ChangeLog = v2.ChangeLog,
                        CreatedById = v2.CreatedById,
                        CreatedOn = v2.CreatedOn
                    };
                }

                // Compare schemas
                var changes = CompareSchemas(v1Dto.SchemaJson, v2Dto.SchemaJson);

                var comparison = new VersionComparisonDto
                {
                    Version1 = v1Dto,
                    Version2 = v2Dto,
                    Changes = changes
                };

                return Result<VersionComparisonDto>.Succeed(comparison);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error comparing versions {V1} and {V2} for form {FormId}", version1, version2, formId);
                return Result<VersionComparisonDto>.Fail("Error comparing versions");
            }
        }

        private List<FieldChange> CompareSchemas(string schema1Json, string schema2Json)
        {
            var changes = new List<FieldChange>();

            try
            {
                var schema1 = JsonSerializer.Deserialize<JsonElement>(schema1Json);
                var schema2 = JsonSerializer.Deserialize<JsonElement>(schema2Json);

                // Extract fields from both schemas
                var fields1 = ExtractFields(schema1);
                var fields2 = ExtractFields(schema2);

                // Find added fields
                foreach (var field2 in fields2)
                {
                    if (!fields1.ContainsKey(field2.Key))
                    {
                        changes.Add(new FieldChange
                        {
                            FieldName = field2.Key,
                            ChangeType = "Added",
                            OldValue = null,
                            NewValue = field2.Value
                        });
                    }
                    else if (fields1[field2.Key] != field2.Value)
                    {
                        changes.Add(new FieldChange
                        {
                            FieldName = field2.Key,
                            ChangeType = "Modified",
                            OldValue = fields1[field2.Key],
                            NewValue = field2.Value
                        });
                    }
                }

                // Find removed fields
                foreach (var field1 in fields1)
                {
                    if (!fields2.ContainsKey(field1.Key))
                    {
                        changes.Add(new FieldChange
                        {
                            FieldName = field1.Key,
                            ChangeType = "Removed",
                            OldValue = field1.Value,
                            NewValue = null
                        });
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error comparing schemas");
            }

            return changes;
        }

        private Dictionary<string, string> ExtractFields(JsonElement schema)
        {
            var fields = new Dictionary<string, string>();

            try
            {
                if (schema.TryGetProperty("elements", out var elements) && elements.ValueKind == JsonValueKind.Array)
                {
                    foreach (var element in elements.EnumerateArray())
                    {
                        if (element.TryGetProperty("name", out var name) &&
                            element.TryGetProperty("type", out var type))
                        {
                            fields[name.GetString() ?? ""] = type.GetString() ?? "";
                        }
                    }
                }
                // Also check for "pages" structure
                else if (schema.TryGetProperty("pages", out var pages) && pages.ValueKind == JsonValueKind.Array)
                {
                    foreach (var page in pages.EnumerateArray())
                    {
                        if (page.TryGetProperty("elements", out var pageElements) &&
                            pageElements.ValueKind == JsonValueKind.Array)
                        {
                            foreach (var element in pageElements.EnumerateArray())
                            {
                                if (element.TryGetProperty("name", out var name) &&
                                    element.TryGetProperty("type", out var type))
                                {
                                    fields[name.GetString() ?? ""] = type.GetString() ?? "";
                                }
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error extracting fields from schema");
            }

            return fields;
        }
        #endregion
    }
}
