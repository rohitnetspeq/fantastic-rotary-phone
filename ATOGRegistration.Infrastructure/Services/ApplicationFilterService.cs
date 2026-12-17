using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ATOGRegistration.Infrastructure.Data;
using ATOGRegistration.Application.DTOs.Dashboard;
using ATOGRegistration.Application.DTOs.DynamicDashboard;
using ATOGRegistration.Application.Helpers;
using ATOGRegistration.Application.Interfaces;
using ATOGRegistration.Application.Interfaces.Permission;
using ATOGRegistration.Domain.Entities;
using ATOGRegistration.Domain.Enums;
using System.Text.Json;

namespace ATOGRegistration.Infrastructure.Services
{
    public class ApplicationFilterService : IApplicationFilterService
    {
        private readonly ApplicationDbContext _context;
        private readonly ICurrentUserService _currentUserService;
        private readonly ApplicationVisibilityOptions _visibility;
        private readonly IPermissionService _permissions;

        private static readonly JsonSerializerOptions _jsonOptions = new()
        {
            PropertyNameCaseInsensitive = true
        };

        public ApplicationFilterService(ApplicationDbContext context, ICurrentUserService currentUser, IOptions<ApplicationVisibilityOptions> visibility,
            IPermissionService permissions)
        {
            _context = context;
            _currentUserService = currentUser;
            _visibility = visibility.Value;
            _permissions = permissions;
        }

        public async Task<IQueryable<ApplicationQueryItem>> GetApplicationQueryAsync()
        {
            var query =
                from application in _context.utblFormBuilderApplications
                    .AsNoTracking()

                join submission in _context.utblFormBuilderFormSubmissions
                    on application.Id equals submission.ApplicationId

                select new ApplicationQueryItem
                {
                    Application = application,
                    DataJson = submission.DataJson,
                    FormDefinitionId = submission.FormDefinitionId,
                    // The submitter's name as Sikkim GO gave it at their last sign-in
                    SubmittedBy = _context.utblUserProfiles.Where(p => p.UserId == submission.SubmittedById).Select(p => p.Name).FirstOrDefault()
                };

            // A draft (or a finished form whose fee is being paid) belongs to the user who created it: nobody else
            // sees it (Super Admin and Admin included), in lists and in dashboard figures alike
            var currentUserId = _currentUserService.UserID;
            query = query.Where(x => (x.Application.Status != ApplicationStatus.Draft && x.Application.Status != ApplicationStatus.PaymentPending)
                || x.Application.CreatedById == currentUserId);

            // Holders of Applications.ViewAll see every application; everyone else sees what their jurisdiction covers
            if (await _permissions.HoldsAsync(currentUserId, _currentUserService.Roles, PlatformPermissions.ViewAllApplications))
                return query;

            // Their workflow work, narrowed by their jurisdiction and postings: see dbo.udfApplicationsInUserJurisdiction
            // in Data/Scripts/20261204_ApplicationVisibilityByWork.sql
            var roles = "|" + string.Join("|", _currentUserService.Roles) + "|";
            var area = _visibility.AreaApplications;
            var withoutWorkflow = _visibility.ApplicationsWithoutWorkflow;
            var covered = _context.Database.SqlQuery<string>(
                $"SELECT ApplicationId AS [Value] FROM dbo.udfApplicationsInUserJurisdiction({currentUserId}, {roles}, {area}, {withoutWorkflow})");
            return query.Where(x => x.Application.CreatedById == currentUserId || covered.Contains(x.Application.Id));
        }


        public IQueryable<ApplicationQueryItem> GetFilterResolvedQuery(IQueryable<ApplicationQueryItem> query, ApplicationFilter filter)
        {
            if (filter == null)
                return query;

            var role = _currentUserService.Role;


            if (!string.IsNullOrWhiteSpace(filter.SearchTerm))
            {
                var searchTerm = filter.SearchTerm.Trim();

                query = query.Where(x =>
                    x.Application.Name.Contains(searchTerm));
            }

            if (filter.District is not null)
            {
                query = query.Where(x =>
                    x.Application.DistrictID == filter.District);
            }

            if (filter.Block is not null)
            {
                query = query.Where(x =>
                    x.Application.BlockID == filter.Block);
            }

            if (filter.GPU is not null)
            {
                query = query.Where(x =>
                    x.Application.GPUID == filter.GPU);
            }

            if (filter.Gender is not null &&
                !string.IsNullOrWhiteSpace(filter.Gender))
            {
                query = query.Where(x =>
                    x.Application.Gender == filter.Gender);
            }

            if (filter.Survey is not null)
            {
                query = query.Where(x =>
                    x.Application.SurveyID == filter.Survey);
            }

            if (filter.Form is not null)
            {
                query = query.Where(x => x.FormDefinitionId == filter.Form);
            }

            if (!string.IsNullOrWhiteSpace(filter.Status) &&
                Enum.TryParse<ApplicationStatus>(
                    filter.Status,
                    true,
                    out var status))
            {
                query = query.Where(x =>
                    x.Application.Status == status);
            }
            else
            {
                if (role is ("SWO" or "HQ Official"))
                    query = query.Where(x => x.Application.Status != ApplicationStatus.Draft && x.Application.Status != ApplicationStatus.PaymentPending);

                //if (role is "HQ Official")
                //    query = query.Where(x => x.Application.Status == ApplicationStatus.Approved);
            }

            bool? isDeadFilter = filter.IsDead ?? filter.IsDeceased;

            if (isDeadFilter.HasValue)
            {
                query = query.Where(x => x.Application.IsDead == isDeadFilter.Value);
            }
            //else
            //{
            //    query = query.Where(x => x.Application.IsDead == filter.IsDead);
            //}
            return query;
        }

        public async Task<IQueryable<ApplicationQueryItem>> GetJsonFilterResolvedQuery(IQueryable<ApplicationQueryItem> query, ApplicationFilter filter)
        {
            if (filter == null)
                return query;

            // Check whether any JSON-based filter is actually being used.
            var hasJsonFilters =
                filter.Disability is not null ||
                filter.HasCaregiver is not null ||
                filter.HasPaidCaregiver is not null ||
                filter.HasPension is not null ||
                filter.IsReceivingService is not null;

            if (!hasJsonFilters)
                return query;

            // Load only the data required for JSON evaluation.
            var applications = await query
                .Select(x => new
                {
                    x.Application.Id,
                    x.DataJson
                })
                .ToListAsync();

            var tempData = DeserializeBeneficiaryData(applications.FirstOrDefault()?.DataJson);

            // Get paid caregiver type IDs only when required.
            var paidCaregiverTypeIds = new List<long>();

            if (filter.HasPaidCaregiver is not null)
            {
                paidCaregiverTypeIds = await _context.utblMstCaregiverTypes
                    .AsNoTracking()
                    .Where(x => x.IsPaid)
                    .Select(x => x.CaregiverTypeID)
                    .ToListAsync();
            }

            var matchingApplicationIds = applications
                .Select(x => new
                {
                    x.Id,
                    Data = DeserializeBeneficiaryData(x.DataJson)
                })
                .Where(x => x.Data is not null)
                .Where(x =>
                    MatchesJsonFilters(
                        x.Data!,
                        filter,
                        paidCaregiverTypeIds))
                .Select(x => x.Id)
                .ToList();

            return query.Where(x =>
                matchingApplicationIds.Contains(
                    x.Application.Id));
        }

        public IQueryable<utblMstDistrict> GetDistrictQuery()
        {
            return _context.utblMstDistricts
                .AsNoTracking()
                .Where(x => x.IsActive);

            //if (_userFilter.Role is not ("Inspectors" or "SWO"))
            //    return query;

            //if (_userFilter.DistrictID is not null)
            //    return query.Where(x => x.DistrictID == _userFilter.DistrictID);

            //if (_userFilter.BlockID is not null)
            //    return query.Where(x => x.Blocks.Any(b => b.BlockID == _userFilter.BlockID));

            //if (_userFilter.GPUID is not null)
            //    return query.Where(x => x.GPUs.Any(g => g.GPUID == _userFilter.GPUID));
        }

        //public BeneficiaryMetadata? DeserializeBeneficiaryData(string? json)
        //{
        //    if (string.IsNullOrWhiteSpace(json))
        //        return null;

        //    try
        //    {
        //        var data = JsonSerializer.Deserialize<BeneficiaryMetadata>(
        //            json,
        //            _jsonOptions);
        //        return JsonSerializer.Deserialize<BeneficiaryMetadata>(
        //            json,
        //            _jsonOptions);
        //    }
        //    catch (JsonException)
        //    {
        //        return null;
        //    }
        //}
        public BeneficiaryMetadata? DeserializeBeneficiaryData(string? json)
        {
            if (string.IsNullOrWhiteSpace(json))
                return null;

            try
            {
                return JsonSerializer.Deserialize<BeneficiaryMetadata>(
                    json,
                    _jsonOptions);
            }
            catch (JsonException)
            {
                return null;
            }
        }

        private static bool MatchesJsonFilters(BeneficiaryMetadata data, ApplicationFilter filter, List<long> paidCaregiverTypeIds)
        {
            if (filter.HasCaregiver.HasValue)
            {
                var hasCaregiver = IsYes(data.Caregiver);

                if (hasCaregiver != filter.HasCaregiver.Value)
                    return false;
            }

            if (filter.HasPension.HasValue)
            {
                var hasPension = IsYes(data.PensionReceiving);

                if (hasPension != filter.HasPension.Value)
                    return false;
            }

            if (filter.IsReceivingService.HasValue)
            {
                var isReceivingService =
                    data?.ServicesReceiving?.Count() > 0;

                if (isReceivingService != filter.IsReceivingService.Value)
                    return false;
            }

            if (filter.HasPaidCaregiver.HasValue)
            {
                var hasPaidCaregiver =
                    data.CaregiverType.HasValue &&
                    paidCaregiverTypeIds.Contains(data.CaregiverType.Value);

                if (hasPaidCaregiver != filter.HasPaidCaregiver.Value)
                    return false;
            }

            return true;
        }

        private static bool IsYes(string? value)
        {
            return string.Equals(
                value,
                "Yes",
                StringComparison.OrdinalIgnoreCase);
        }

        public async Task<List<DeserializedBeneficiaryData>> GetDeserializedDataAsync(IQueryable<utblFormBuilderApplication> query)
        {
            var data = await (
                from application in query
                join submission in _context.utblFormBuilderFormSubmissions
                    on application.Id equals submission.ApplicationId
                select new
                {
                    application.Id,
                    submission.DataJson
                }
            ).ToListAsync();

            return data
                .Select(x => new DeserializedBeneficiaryData
                {
                    Id = x.Id,
                    Data = DeserializeBeneficiaryData(x.DataJson)
                })
                .ToList();
        }
    }
}
