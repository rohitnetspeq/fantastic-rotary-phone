using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Platform.Application.DTOs;
using Platform.Application.DTOs.Dashboard;
using Platform.Application.Interfaces;
using Platform.Domain.Entities;
using Platform.Domain.Enums;
using Platform.Infrastructure.Data;
using Platform.Payment.Interfaces;
using Platform.Payment.Models.Dtos;
using Platform.Shared.Models;
using System.Data;
using System.Text.Json;

namespace Platform.Infrastructure.Services
{
    public class ApplicationService : IApplicationService
    {

        private readonly ILogger<ApplicationService> _logger;
        //private readonly IJsonBase64ImageProcessor _imageProcessor;
        private readonly ApplicationDbContext _context;
        private readonly IIPAddressService _ipService;
        private readonly IApplicationWorkflowBridge _workflowBridge;
        private readonly IApplicationFilterService _applicationFilterService;
        private readonly IApplicationStatusService _statusService;
        private readonly ILicenceRenewalService _renewals;
        private readonly IServiceProvider _services;

        public ApplicationService(ApplicationDbContext context, ILogger<ApplicationService> logger, IIPAddressService ipService,
            IApplicationWorkflowBridge workflowBridge, IApplicationFilterService applicationFilterService, IApplicationStatusService statusService,
            ILicenceRenewalService renewals, IServiceProvider services)
        {
            _renewals = renewals;
            _services = services;
            _statusService = statusService;
            _workflowBridge = workflowBridge;
            _applicationFilterService = applicationFilterService;
            _context = context;
            _logger = logger;
            _ipService = ipService;
        }
        public async Task<Result<ApplicationDto>> GetByIdAsync(string id)
        {
            try
            {
                //var application = await _context.utblFormBuilderApplications.Include(a => a.CreatedBy).Include(a => a.Forms).ThenInclude(f => f.FormDefinition).Include(a => a.Forms).ThenInclude(f => f.Submissions).FirstOrDefaultAsync(a => a.Id == id);
                var application = await _context.utblFormBuilderApplications.Include(a => a.Forms).ThenInclude(f => f.FormDefinition).Include(a => a.Forms).FirstOrDefaultAsync(a => a.Id == id);
                if (application == null)
                    return Result<ApplicationDto>.Fail("Application not found");
                var dto = MapToDto(application, await ProfileNamesAsync(new[] { application.CreatedById }));

                // Include submission data from the latest submission
                //var latestSubmission = application.Forms.SelectMany(f => f.Submissions).OrderByDescending(s => s.SubmittedOn).FirstOrDefault();
                //if (latestSubmission != null && !string.IsNullOrEmpty(latestSubmission.DataJson))
                //{
                //    dto.SubmissionData = latestSubmission.DataJson;
                //}

                return Result<ApplicationDto>.Succeed(dto);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error retrieving application {Id}", id);
                return Result<ApplicationDto>.Fail("Error retrieving application");
            }
        }

        public async Task<Result<PaginatedResult<ApplicationListItemDto>>> GetAllAsync(PagedRequest request)
        {
            try
            {
                var query = _context.utblFormBuilderApplications.Include(a => a.Forms).AsQueryable();

                var totalCount = await query.CountAsync();
                var items = await query.OrderByDescending(a => a.CreatedOn).Skip((request.PageNumber - 1) * request.PageSize).Take(request.PageSize).ToListAsync();

                var names = await ProfileNamesAsync(items.Select(a => a.CreatedById));
                var dtos = items.Select(a => MapToListItemDto(a, names)).ToList();
                var paginatedResult = new PaginatedResult<ApplicationListItemDto>(dtos, totalCount, request.PageNumber, request.PageSize);

                return Result<PaginatedResult<ApplicationListItemDto>>.Succeed(paginatedResult);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error retrieving applications");
                return Result<PaginatedResult<ApplicationListItemDto>>.Fail("Error retrieving applications");
            }
        }

        public async Task<Result<PaginatedResult<ApplicationListItemDto>>> GetApplicationsListByUserAsync(string userId, PagedRequest request)
        {
            try
            {
                // The query and workflow actions must be evaluated for the same signed-in user.
                var currentUserId = _services.GetRequiredService<ICurrentUserService>().UserID;
                if (string.IsNullOrWhiteSpace(currentUserId) ||
                    !string.Equals(userId, currentUserId, StringComparison.Ordinal))
                    return Result<PaginatedResult<ApplicationListItemDto>>.Fail("Invalid application user.");

                var filters = request as ApplicationListRequest ?? new ApplicationListRequest
                {
                    PageNumber = request.PageNumber, PageSize = request.PageSize, SearchTerm = request.SearchTerm,
                    SortBy = request.SortBy, SortDescending = request.SortDescending, Status = request.Status
                };

                var pageNumber = Math.Max(filters.PageNumber, 1);
                var pageSize = Math.Clamp(filters.PageSize, 1, 100);
                if ((long)(pageNumber - 1) * pageSize > int.MaxValue)
                    return Result<PaginatedResult<ApplicationListItemDto>>.Fail("Page number is too large.");
                if (filters.DateOfBirthFrom.HasValue && filters.DateOfBirthTo.HasValue &&
                    filters.DateOfBirthFrom.Value.Date > filters.DateOfBirthTo.Value.Date)
                    return Result<PaginatedResult<ApplicationListItemDto>>.Fail("Invalid date of birth range.");

                // Reuse the existing permission/jurisdiction query. IDs supplied by a dashboard only narrow it.
                var visible = await _applicationFilterService.GetApplicationQueryAsync();
                var visibleIds = visible.Select(x => x.Application.Id).Distinct();
                var applications = _context.utblFormBuilderApplications.AsNoTracking()
                    .Where(a => visibleIds.Contains(a.Id));

                if (filters.ApplicationIds != null)
                {
                    var ids = filters.ApplicationIds.Where(id => !string.IsNullOrWhiteSpace(id))
                        .Select(id => id.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
                    if (ids.Length == 0)
                        return Result<PaginatedResult<ApplicationListItemDto>>.Succeed(
                            new PaginatedResult<ApplicationListItemDto>(Array.Empty<ApplicationListItemDto>(), 0, pageNumber, pageSize));
                    if (ids.Length > 5000 || ids.Any(id => id.Length > 450))
                        return Result<PaginatedResult<ApplicationListItemDto>>.Fail("Too many or invalid application IDs.");
                    applications = applications.Where(a => ids.Contains(a.Id));
                }

                // Standard status is the base application enum. For custom workflow statuses use StatusDetailID.
                if (!string.IsNullOrWhiteSpace(filters.Status))
                {
                    if (!Enum.TryParse<ApplicationStatus>(filters.Status.Trim().Replace(" ", ""), true, out var status)
                        || !Enum.IsDefined(status))
                        return Result<PaginatedResult<ApplicationListItemDto>>.Fail("Invalid application status.");
                    applications = applications.Where(a => a.Status == status);
                }
                if (filters.StatusDetailID.HasValue)
                    applications = applications.Where(a => a.StatusDetailID == filters.StatusDetailID.Value);

                var fields = ApplicationListFields.Query(_context, _services.GetRequiredService<IConfiguration>());
                var query = from application in applications
                            join field in fields on application.Id equals field.ApplicationId
                            select new { Application = application, Fields = field };

                if (!string.IsNullOrWhiteSpace(filters.SearchTerm))
                {
                    var term = filters.SearchTerm.Trim();
                    query = query.Where(x => x.Application.ApplicationNumber.Contains(term)
                        || (x.Fields.ApplicantName != null && x.Fields.ApplicantName.Contains(term))
                        || (x.Fields.ContactNumber != null && x.Fields.ContactNumber.Contains(term)));
                }
                if (!string.IsNullOrWhiteSpace(filters.ApplicationNumber))
                {
                    var term = filters.ApplicationNumber.Trim();
                    query = query.Where(x => x.Application.ApplicationNumber.Contains(term));
                }
                if (!string.IsNullOrWhiteSpace(filters.FormDefinitionId))
                {
                    var formId = filters.FormDefinitionId.Trim();
                    query = query.Where(x => x.Fields.FormDefinitionId == formId);
                }
                if (!string.IsNullOrWhiteSpace(filters.FormName))
                {
                    var term = filters.FormName.Trim();
                    query = query.Where(x => x.Fields.FormName != null && x.Fields.FormName.Contains(term));
                }
                if (!string.IsNullOrWhiteSpace(filters.ApplicantName))
                {
                    var term = filters.ApplicantName.Trim();
                    query = query.Where(x => x.Fields.ApplicantName != null && x.Fields.ApplicantName.Contains(term));
                }
                if (!string.IsNullOrWhiteSpace(filters.Gender))
                {
                    var gender = filters.Gender.Trim();
                    query = query.Where(x => x.Fields.Gender == gender || x.Fields.GenderName == gender);
                }
                if (filters.DistrictID.HasValue)
                    query = query.Where(x => x.Fields.DistrictID == filters.DistrictID.Value);
                if (!string.IsNullOrWhiteSpace(filters.DistrictName))
                {
                    var district = filters.DistrictName.Trim();
                    query = query.Where(x => x.Fields.DistrictName != null && x.Fields.DistrictName.Contains(district));
                }
                if (filters.DateOfBirthFrom.HasValue)
                {
                    var dobFrom = filters.DateOfBirthFrom.Value.Date;
                    query = query.Where(x => x.Fields.DateOfBirth >= dobFrom);
                }
                if (filters.DateOfBirthTo.HasValue)
                {
                    var dobTo = filters.DateOfBirthTo.Value.Date;
                    query = query.Where(x => x.Fields.DateOfBirth <= dobTo);
                }
                if (!string.IsNullOrWhiteSpace(filters.ContactNumber))
                {
                    var contact = filters.ContactNumber.Trim();
                    query = query.Where(x => x.Fields.ContactNumber != null && x.Fields.ContactNumber.Contains(contact));
                }

                // Both total and page use precisely the same narrowed query; order has a deterministic tie-breaker.
                var totalCount = await query.CountAsync();
                if (totalCount == 0 || (long)(pageNumber - 1) * pageSize >= totalCount)
                    return Result<PaginatedResult<ApplicationListItemDto>>.Succeed(
                        new PaginatedResult<ApplicationListItemDto>(Array.Empty<ApplicationListItemDto>(), totalCount, pageNumber, pageSize));
                var desc = filters.SortDescending;
                var ordered = (filters.SortBy ?? "").Trim().ToLowerInvariant() switch
                {
                    "applicationnumber" => desc ? query.OrderByDescending(x => x.Application.ApplicationNumber) : query.OrderBy(x => x.Application.ApplicationNumber),
                    "formname" or "category" => desc ? query.OrderByDescending(x => x.Fields.FormName) : query.OrderBy(x => x.Fields.FormName),
                    "name" or "applicantname" => desc ? query.OrderByDescending(x => x.Fields.ApplicantName) : query.OrderBy(x => x.Fields.ApplicantName),
                    "gender" => desc ? query.OrderByDescending(x => x.Fields.GenderName) : query.OrderBy(x => x.Fields.GenderName),
                    "district" or "districtname" => desc ? query.OrderByDescending(x => x.Fields.DistrictName) : query.OrderBy(x => x.Fields.DistrictName),
                    "dateofbirth" => desc ? query.OrderByDescending(x => x.Fields.DateOfBirth) : query.OrderBy(x => x.Fields.DateOfBirth),
                    "contactnumber" => desc ? query.OrderByDescending(x => x.Fields.ContactNumber) : query.OrderBy(x => x.Fields.ContactNumber),
                    "submittedon" => desc ? query.OrderByDescending(x => x.Application.SubmittedOn) : query.OrderBy(x => x.Application.SubmittedOn),
                    "createdon" => desc ? query.OrderByDescending(x => x.Application.CreatedOn) : query.OrderBy(x => x.Application.CreatedOn),
                    _ => query.OrderByDescending(x => x.Application.CreatedOn)
                };
                var rows = await ordered.ThenByDescending(x => x.Application.Id)
                    .Skip((pageNumber - 1) * pageSize)
                    .Take(pageSize)
                    .Select(x => new
                    {
                        x.Application.Id,
                        x.Fields.FormDefinitionId,
                        x.Fields.FormName,
                        x.Fields.GenderName,
                        x.Fields.DateOfBirth,
                        x.Fields.ContactNumber,
                        x.Application.ApplicationNumber,
                        x.Application.ApplicationType,
                        x.Application.Status,
                        x.Application.StatusDetailID,
                        Name = x.Fields.ApplicantName,
                        x.Fields.DistrictID,
                        x.Fields.DistrictName,
                        x.Application.BlockID,
                        BlockName = x.Application.Block != null ? x.Application.Block.BlockName : null,
                        x.Application.GPUID,
                        GPUName = x.Application.GPU != null ? x.Application.GPU.GPUName : null,
                        x.Application.SurveyID,
                        SurveyName = x.Application.Survey != null ? x.Application.Survey.SurveyName : null,
                        x.Application.Age,
                        x.Fields.Gender,
                        x.Application.DisabilityTypeID,
                        DisabilityTypeName = x.Application.DisabilityType != null ? x.Application.DisabilityType.Name : null,
                        x.Application.CreatedOn,
                        x.Application.SubmittedOn,
                        CreatedBy = _context.utblUserProfiles.Where(p => p.UserId == x.Application.CreatedById).Select(p => p.Name).FirstOrDefault(),
                        x.Application.LastModifiedOn,
                        LastModifiedBy = _context.utblUserProfiles.Where(p => p.UserId == x.Application.LastModifiedById).Select(p => p.Name).FirstOrDefault()
                    })
                    .ToListAsync();

                var items = rows.Select(r => new ApplicationListItemDto
                {
                    Id = r.Id,
                    FormDefinitionId = r.FormDefinitionId,
                    FormName = r.FormName,
                    GenderName = r.GenderName,
                    DateOfBirth = r.DateOfBirth,
                    ContactNumber = r.ContactNumber,
                    ApplicationNumber = r.ApplicationNumber,
                    ApplicationType = r.ApplicationType,
                    StatusID = (int)r.Status,
                    Status = r.Status.ToString(),
                    Name = r.Name ?? string.Empty,
                    DistrictID = r.DistrictID,
                    DistrictName = r.DistrictName,
                    BlockID = r.BlockID,
                    BlockName = r.BlockName,
                    GPUID = r.GPUID,
                    GPUName = r.GPUName,
                    SurveyID = r.SurveyID,
                    SurveyName = r.SurveyName,
                    Age = r.Age,
                    Gender = r.Gender,
                    DisabilityTypeID = r.DisabilityTypeID,
                    DisabilityTypeName = r.DisabilityTypeName,
                    CreatedOn = r.CreatedOn,
                    SubmittedOn = r.SubmittedOn,
                    CreatedBy = r.CreatedBy ?? string.Empty,
                    LastModifiedOn = r.LastModifiedOn,
                    LastModifiedBy = r.LastModifiedBy
                }).ToList();

                // Status names and colours come from the status master (custom status when the workflow set one)
                foreach (var (item, row) in items.Zip(rows))
                {
                    var display = await _statusService.ResolveAsync((int)row.Status, row.StatusDetailID);
                    item.Status = display.Name;
                    item.StatusColor = display.Color;
                }

                // Where an unpaid fee stands (payment failed, bank receipt awaiting verification or not accepted, ...)
                await AddPaymentNotesAsync(items);

                // Workflow-managed applications also show their stage and the user's workflow actions
                var workflow = await GetWorkflowInfoAsync(items.Select(a => a.Id).ToList(), currentUserId, includeActions: true);
                foreach (var item in items)
                {
                    if (workflow.TryGetValue(item.Id, out var info))
                        item.Workflow = info;
                }

                // Licences issued for them (Renew button), and the licence a renewal application renews
                var licences = await GetLicenceInfoAsync(items.Select(a => a.Id).ToList(), currentUserId);
                foreach (var item in items)
                {
                    if (licences.TryGetValue(item.Id, out var licence))
                        item.Licence = licence;
                }
                await AddDocumentsAsync(items, currentUserId);
                var dtos = items;
                //var dtos = items.Select(MapToListItemDto).ToList();
                var paginatedResult = new PaginatedResult<ApplicationListItemDto>(dtos, totalCount, pageNumber, pageSize);
                return Result<PaginatedResult<ApplicationListItemDto>>.Succeed(paginatedResult);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error retrieving user applications");
                return Result<PaginatedResult<ApplicationListItemDto>>.Fail("Error retrieving user applications");
            }
        }

        public async Task<Result<PaginatedResult<ApplicationListItemDto>>> GetFilteredApplicationsListByUserAsync(string userId, ApplicationFilter filter)
        {
            try
            {
                var pageNumber = Math.Max(filter.PageNo, 1);
                var pageSize = filter.PageSize is > 0 and <= 50 ? filter.PageSize : 10;

                // Same visibility as the dashboard's beneficiary list (zone mapping for officers, everything for admins)
                var query = await _applicationFilterService.GetApplicationQueryAsync();

                // Apply database-level filters BEFORE counting and paging
                if (filter.District is > 0)
                {
                    query = query.Where(x => x.Application.DistrictID == filter.District.Value);
                }

                if (filter.Block is > 0)
                {
                    query = query.Where(x => x.Application.BlockID == filter.Block.Value);
                }

                if (filter.GPU is > 0)
                {
                    query = query.Where(x => x.Application.GPUID == filter.GPU.Value);
                }

                if (!string.IsNullOrWhiteSpace(filter.SearchTerm))
                {
                    var term = filter.SearchTerm.Trim();
                    query = query.Where(x =>
                        (x.Application.Name != null && x.Application.Name.Contains(term)) ||
                        (x.Application.ApplicationNumber != null && x.Application.ApplicationNumber.Contains(term)));
                }

                var totalCount = await query.CountAsync();

                var rows = await query
                    .OrderByDescending(x => x.Application.CreatedOn)
                    .Skip((pageNumber - 1) * pageSize)
                    .Take(pageSize)
                    .Select(x => new
                    {
                        x.Application.Id,
                        x.FormDefinitionId,
                        x.Application.ApplicationNumber,
                        x.Application.ApplicationType,
                        x.Application.Status,
                        x.Application.StatusDetailID,
                        x.Application.Name,
                        x.Application.DistrictID,
                        DistrictName = x.Application.District != null ? x.Application.District.DistrictName : null,
                        x.Application.BlockID,
                        BlockName = x.Application.Block != null ? x.Application.Block.BlockName : null,
                        x.Application.GPUID,
                        GPUName = x.Application.GPU != null ? x.Application.GPU.GPUName : null,
                        x.Application.SurveyID,
                        SurveyName = x.Application.Survey != null ? x.Application.Survey.SurveyName : null,
                        x.Application.Age,
                        x.Application.Gender,
                        x.Application.DisabilityTypeID,
                        DisabilityTypeName = x.Application.DisabilityType != null ? x.Application.DisabilityType.Name : null,
                        x.Application.CreatedOn,
                        x.Application.SubmittedOn,
                        CreatedBy = _context.utblUserProfiles.Where(p => p.UserId == x.Application.CreatedById).Select(p => p.Name).FirstOrDefault(),
                        x.Application.LastModifiedOn,
                        LastModifiedBy = _context.utblUserProfiles.Where(p => p.UserId == x.Application.LastModifiedById).Select(p => p.Name).FirstOrDefault()
                    })
                    .ToListAsync();

                var items = rows.Select(r => new ApplicationListItemDto
                {
                    Id = r.Id,
                    FormDefinitionId = r.FormDefinitionId,
                    ApplicationNumber = r.ApplicationNumber,
                    ApplicationType = r.ApplicationType,
                    StatusID = (int)r.Status,
                    Status = r.Status.ToString(),
                    Name = r.Name,
                    DistrictID = r.DistrictID,
                    DistrictName = r.DistrictName,
                    BlockID = r.BlockID,
                    BlockName = r.BlockName,
                    GPUID = r.GPUID,
                    GPUName = r.GPUName,
                    SurveyID = r.SurveyID,
                    SurveyName = r.SurveyName,
                    Age = r.Age,
                    Gender = r.Gender,
                    DisabilityTypeID = r.DisabilityTypeID,
                    DisabilityTypeName = r.DisabilityTypeName,
                    CreatedOn = r.CreatedOn,
                    SubmittedOn = r.SubmittedOn,
                    CreatedBy = r.CreatedBy ?? string.Empty,
                    LastModifiedOn = r.LastModifiedOn,
                    LastModifiedBy = r.LastModifiedBy
                }).ToList();

                foreach (var (item, row) in items.Zip(rows))
                {
                    var display = await _statusService.ResolveAsync((int)row.Status, row.StatusDetailID);
                    item.Status = display.Name;
                    item.StatusColor = display.Color;
                }

                var workflow = await GetWorkflowInfoAsync(items.Select(a => a.Id).ToList(), userId, includeActions: true);
                foreach (var item in items)
                {
                    if (workflow.TryGetValue(item.Id, out var info))
                        item.Workflow = info;
                }

                var licences = await GetLicenceInfoAsync(items.Select(a => a.Id).ToList(), userId);
                foreach (var item in items)
                {
                    if (licences.TryGetValue(item.Id, out var licence))
                        item.Licence = licence;
                }
                await AddDocumentsAsync(items, userId);

                var paginatedResult = new PaginatedResult<ApplicationListItemDto>(items, totalCount, pageNumber, pageSize);
                return Result<PaginatedResult<ApplicationListItemDto>>.Succeed(paginatedResult);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error retrieving filtered user applications");
                return Result<PaginatedResult<ApplicationListItemDto>>.Fail("Error retrieving user applications");
            }
        }


        /// <summary>The list still loads (with legacy statuses) if the workflow lookup fails.</summary>
        /// <summary>
        /// The unpaid fee's state on each row. The payment service is resolved here, not in the constructor: payment
        /// handlers depend on application services, and a constructor cycle would hang startup.
        /// </summary>
        private async Task AddPaymentNotesAsync(IReadOnlyList<ApplicationListItemDto> items)
        {
            var payments = _services.GetService<IPaymentService>();
            if (payments == null || items.Count == 0)
                return;
            try
            {
                var states = await payments.GetPaymentStatesAsync(items.Select(i => i.Id).ToList());
                foreach (var item in items)
                {
                    if (!states.TryGetValue(item.Id, out var state))
                        continue;
                    // A bank receipt waiting for an officer is the application's status (not "payment pending")
                    if (state.State == SubjectPaymentStates.AwaitingVerification)
                    {
                        item.Status = SubjectPaymentStates.AwaitingVerificationStatus;
                        item.StatusColor = "warning";
                        if (!string.IsNullOrEmpty(state.ReceiptNumber))
                        {
                            item.PaymentNote = $"Bank receipt {state.ReceiptNumber}";
                            item.PaymentNoteColor = "secondary";
                        }
                        continue;
                    }
                    item.PaymentNote = state.Text;
                    item.PaymentNoteColor = SubjectPaymentStates.Color(state.State);
                }
            }
            catch (Exception ex)
            {
                // The list is still useful without it
                _logger.LogWarning(ex, "Payment states could not be read for the applications list");
            }
        }

        private async Task<IReadOnlyDictionary<string, ApplicationWorkflowInfoDto>> GetWorkflowInfoAsync(List<string> applicationIds, string userId, bool includeActions)
        {
            try
            {
                return await _workflowBridge.GetListInfoAsync(applicationIds, userId, includeActions);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error loading workflow status for the applications list");
                return new Dictionary<string, ApplicationWorkflowInfoDto>();
            }
        }

        public async Task<(ApplicationLicenceInfoDto? Licence, List<ApplicationDocumentInfoDto> Documents)> GetIssuedOutputsAsync(string applicationId, string userId)
        {
            var item = new ApplicationListItemDto { Id = applicationId };
            var licences = await GetLicenceInfoAsync(new List<string> { applicationId }, userId);
            licences.TryGetValue(applicationId, out var licence);
            await AddDocumentsAsync(new List<ApplicationListItemDto> { item }, userId);
            return (licence, item.Documents);
        }

        /// <summary>
        /// The documents issued for each row (Admin → Licences → Documents) the user may download: the holder those
        /// their type allows; officers all. The list still loads without them if the lookup fails.
        /// </summary>
        private async Task AddDocumentsAsync(List<ApplicationListItemDto> items, string userId)
        {
            try
            {
                var documents = await _services.GetRequiredService<Platform.Licensing.Interfaces.IDocumentIssuingService>()
                    .ListForSubjectsAsync(items.Select(a => a.Id).ToList());
                foreach (var group in documents.GroupBy(d => d.SubjectId))
                {
                    var item = items.FirstOrDefault(a => a.Id == group.Key);
                    if (item == null)
                        continue;
                    item.Documents = group
                        .Where(d => d.ApplicantCanDownload || d.HolderUserId != userId)
                        .Select(d => new ApplicationDocumentInfoDto { DocumentId = d.Id, Title = d.Title, Number = d.Number, DownloadLabel = d.DownloadLabel, IsValid = d.IsValid })
                        .ToList();
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error loading documents for the applications list");
            }
        }

        /// <summary>The list still loads (without licences) if the licensing lookup fails.</summary>
        private async Task<IReadOnlyDictionary<string, ApplicationLicenceInfoDto>> GetLicenceInfoAsync(List<string> applicationIds, string userId)
        {
            try
            {
                return await _renewals.GetListInfoAsync(applicationIds, userId);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error loading licences for the applications list");
                return new Dictionary<string, ApplicationLicenceInfoDto>();
            }
        }

        public async Task<Result<bool>> ProcessWorkflowActionAsync(ApplicationActionRequestDto request, string userId)
        {
            var application = await _context.utblFormBuilderApplications.FirstOrDefaultAsync(x => x.Id == request.ApplicationId);
            if (application == null)
            {
                throw new KeyNotFoundException("Application not found.");
            }

            // Workflow-managed applications: the engine checks the officer's eligibility, moves the application
            // and updates its status. Others keep the legacy status changes below.
            var workflowResult = await _workflowBridge.TryProcessActionAsync(request, userId);
            if (workflowResult != null && !workflowResult.IsSuccess)
                return Result<bool>.Fail(workflowResult.Message ?? "The action could not be completed.");

            if (workflowResult != null)
            {
                // Status was already updated by the engine. Only LastModifiedOn is modified below, and EF writes
                // modified properties only, so the tracked (stale) Status is not saved back.
            }
            else if (request.Action == "Return")
            {
                application.Status = ApplicationStatus.Returned;
            }
            else if (request.Action == "Approve")
            {
                application.Status = ApplicationStatus.Approved;
            }
            else if (request.Action == "Convert")
            {
                application.IsConverted = true;
                application.Status = ApplicationStatus.Approved;
            }
            else
            {
                throw new InvalidOperationException("Invalid action.");
            }
            var Status = string.Empty;
            var ActionMsg = string.Empty;
            if (request.Action == "Return")
            {
                Status = "Returned";
                ActionMsg = $"{application.ApplicationNumber} application has been returned for correction to inspector";
            }
            else if (request.Action == "Approve")
            {
                Status = "Approved";
                ActionMsg = $"{application.ApplicationNumber} application has been approved successfully";
            }
            else if (request.Action == "Convert")
            {
                Status = "Approved";
                ActionMsg = $"{application.ApplicationNumber} application has been converted from Form B to Form A successfully";
            }
            else if (request.Action == "Reject")
            {
                Status = "Rejected";
                ActionMsg = $"{application.ApplicationNumber} application has been rejected";
            }
            else
            {
                Status = "Submitted";
                ActionMsg = $"{application.ApplicationNumber} application has been Submitted successfully";
            }
            application.LastModifiedOn = DateTime.UtcNow;
            await _context.SaveChangesAsync();

            //Audit Logs
            var ipResult = await _ipService.GetIPAddress();
            var userName = await _ipService.GetProfileNameByUserIdAsync(userId);
            var auditLog = new utblGenAuditLog
            {
                //AuditLogID = Guid.NewGuid(),
                SourceName = "utblFormBuilderFormSubmissions",
                IDCode = request.ApplicationId,
                Action = ActionMsg,
                Status = Status,
                IPAddress = ipResult.Data,
                ActionTakenBy = userId,
                ActionTakenByName = userName.Data,
            };
            _context.utblGenAuditLogs.Add(auditLog);
            await _context.SaveChangesAsync();

            return Result<bool>.Succeed(true, "Application submitted successfully");
        }

        private async Task<string> GenerateApplicationNumberAsync()
        {
            var count = await _context.utblFormBuilderApplications.CountAsync();
            var date = DateTime.UtcNow;
            return $"APP-{date:yyyyMMdd}-{(count + 1):D6}";
        }

        /// <summary>The user names Sikkim GO gave these people (utblUserProfiles), by sub.</summary>
        private async Task<Dictionary<string, string>> ProfileNamesAsync(IEnumerable<string?> userIds)
        {
            var ids = userIds.Where(id => !string.IsNullOrEmpty(id)).Select(id => id!).Distinct().ToList();
            return await _context.utblUserProfiles.AsNoTracking().Where(p => ids.Contains(p.UserId))
                .ToDictionaryAsync(p => p.UserId, p => p.UserName ?? p.Name);
        }

        private ApplicationDto MapToDto(utblFormBuilderApplication application, IReadOnlyDictionary<string, string> names)
        {
            return new ApplicationDto
            {
                Id = application.Id,
                ApplicationNumber = application.ApplicationNumber,
                ApplicationType = application.ApplicationType,
                Status = application.Status.ToString(),
                CreatedOn = application.CreatedOn,
                CreatedBy = names.GetValueOrDefault(application.CreatedById) ?? string.Empty,
                SubmittedOn = application.SubmittedOn,
                //CompletedOn = application.CompletedOn,
                //AssignedTo = application.AssignedTo?.UserName,
                Metadata = string.IsNullOrEmpty(application.MetadataJson)
                    ? new Dictionary<string, object>()
                    : JsonSerializer.Deserialize<Dictionary<string, object>>(application.MetadataJson) ?? new Dictionary<string, object>(),
                Forms = application.Forms?.Select(f => new ApplicationFormDto
                {
                    Id = f.Id,
                    ApplicationId = f.ApplicationId,
                    FormDefinitionId = f.FormDefinitionId,
                    FormName = f.FormDefinition?.Name ?? string.Empty,
                    //Status = f.Status.ToString(),
                    SubmittedOn = f.SubmittedOn
                }).ToList() ?? new List<ApplicationFormDto>()
            };
        }


        private ApplicationListItemDto MapToListItemDto(utblFormBuilderApplication application, IReadOnlyDictionary<string, string> names)
        {
            return new ApplicationListItemDto
            {
                Id = application.Id,
                ApplicationNumber = application.ApplicationNumber,
                ApplicationType = application.ApplicationType,
                Status = application.Status.ToString(),
                CreatedOn = application.CreatedOn,
                SubmittedOn = application.SubmittedOn,
                CreatedBy = names.GetValueOrDefault(application.CreatedById) ?? string.Empty,
                TotalForms = application.Forms?.Count ?? 0,
                //CompletedForms = application.Forms?.Count(f => f.Status == Domain.Enums.ApplicationStatus.Submitted) ?? 0
                CompletedForms = application.Forms?.Count() ?? 0
            };
        }

        public async Task<Result> AlterDeadStatusAsync(string applicationId, string userId)
        {
            try
            {
                var application = await _context.utblFormBuilderApplications.FirstOrDefaultAsync(x => x.Id == applicationId);
                if (application == null)
                {
                    throw new KeyNotFoundException("Application not found.");
                }
                application.IsDead = !application.IsDead;
                application.LastModifiedOn = DateTime.UtcNow;

                //Audit Logs
                var ipResult = await _ipService.GetIPAddress();
                var userName = await _ipService.GetProfileNameByUserIdAsync(userId);
                var ActionMsg = $"{application.ApplicationNumber} application has been marked as {(application.IsDead ? "Dead" : "Not Dead")}";

                var auditLog = new utblGenAuditLog
                {
                    SourceName = "utblFormBuilderApplications",
                    IDCode = applicationId,
                    Action = ActionMsg,
                    Status = application.Status.ToString(),
                    IPAddress = ipResult.Data,
                    ActionTakenBy = userId,
                    ActionTakenByName = userName.Data,
                };

                _context.utblGenAuditLogs.Add(auditLog);

                await _context.SaveChangesAsync();
                return Result.Succeed("Application dead status updated successfully");
            }
            catch (Exception ex)
            {
                return Result.Fail("Error altering dead status for application");
            }
        }
    }
}

