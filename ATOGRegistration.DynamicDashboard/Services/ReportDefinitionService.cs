using Microsoft.EntityFrameworkCore;
using ATOGRegistration.DynamicDashboard.Contracts;
using ATOGRegistration.DynamicDashboard.Contracts.DTOs.DynamicReport;
using ATOGRegistration.DynamicDashboard.Contracts.Response;
using ATOGRegistration.DynamicDashboard.Contracts.ViewModels.Report;
using ATOGRegistration.DynamicDashboard.Data;
using ATOGRegistration.DynamicDashboard.Data.Entities;
using ATOGRegistration.DynamicDashboard.Services.Interfaces;
using System.Text.Json;

namespace ATOGRegistration.DynamicDashboard.Services
{
    internal class ReportDefinitionService : IReportDefinitionService
    {
        private readonly DynamicDashboardDbContext _db;
        private readonly ICurrentUserContext _currentUser;

        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            PropertyNameCaseInsensitive = true
        };

        public ReportDefinitionService(DynamicDashboardDbContext db, ICurrentUserContext currentUser)
        {
            _db = db;
            _currentUser = currentUser;
        }

        public async Task<IEnumerable<ReportDefinitionViewModel>> GetAllAsync(CancellationToken cancellationToken = default)
        {
            var reports = await _db.Reports
                .AsNoTracking()
                .Include(x => x.DatasetDefinition)
                .Include(x => x.AccessRules)
                .OrderBy(x => x.DisplayOrder)
                .ThenBy(x => x.Name)
                .ToListAsync(cancellationToken);

            return reports.Select(MapToViewModel);
        }

        public async Task<PaginatedResult<ReportDefinitionViewModel>> GetPagedAsync(FilterQuery query, CancellationToken cancellationToken = default)
        {
            var pageNo = Math.Max(1, query.PageNo);
            var pageSize = Math.Max(1, query.PageSize);

            var reportsQuery = _db.Reports
                .AsNoTracking()
                .Include(x => x.DatasetDefinition)
                .Include(x => x.AccessRules);

            var totalRecords = await reportsQuery.CountAsync(cancellationToken);

            var reports = await reportsQuery
                .OrderBy(x => x.DisplayOrder)
                .ThenBy(x => x.Name)
                .Skip((pageNo - 1) * pageSize)
                .Take(pageSize)
                .ToListAsync(cancellationToken);

            var items = reports
                .Select(MapToViewModel)
                .ToList();

            return PaginatedResult<ReportDefinitionViewModel>.Create(
                items,
                totalRecords,
                pageNo,
                pageSize);
        }

        public async Task<ReportDefinitionViewModel?> GetByIDAsync(long reportID, CancellationToken cancellationToken = default)
        {
            var report = await _db.Reports
                .AsNoTracking()
                .Include(x => x.DatasetDefinition)
                .Include(x => x.AccessRules)
                .FirstOrDefaultAsync(
                    x => x.ReportID == reportID,
                    cancellationToken);

            return report == null ? null : MapToViewModel(report);
        }

        public async Task<long> SaveAsync(ReportDefinitionViewModel model, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(model);

            ValidateReport(model);

            var accessRules = ValidateAccessRules(model.AccessRules);

            var isNew = !model.ReportID.HasValue;

            ReportDefinition report;

            if (isNew)
            {
                report = new ReportDefinition
                {
                    TransDate = DateTime.UtcNow
                };

                _db.Reports.Add(report);
            }
            else
            {
                report = await _db.Reports
                    .Include(x => x.AccessRules)
                    .FirstOrDefaultAsync(
                        x => x.ReportID == model.ReportID,
                        cancellationToken)
                    ?? throw new KeyNotFoundException("Report not found.");
            }

            // Validate unique report key.
            var duplicateKey = await _db.Reports.AnyAsync(
                x => x.ReportKey == model.ReportKey &&
                     x.ReportID != report.ReportID,
                cancellationToken);

            if (duplicateKey)
            {
                throw new InvalidOperationException(
                    "A report with this key already exists.");
            }

            // Validate that the selected dataset definition exists and is active.
            var datasetExists = await _db.Datasets.AnyAsync(
                x => x.DatasetDefinitionID == model.DatasetDefinitionID &&
                     x.IsActive,
                cancellationToken);

            if (!datasetExists)
            {
                throw new InvalidOperationException(
                    "The selected dataset is invalid or inactive.");
            }

            var now = DateTime.UtcNow;
            var userID = _currentUser.UserID;

            // Update report definition.
            report.ReportKey = model.ReportKey;
            report.Name = model.Name;
            report.Description = model.Description;
            report.DatasetDefinitionID = model.DatasetDefinitionID;

            report.TableConfiguration = JsonSerializer.Serialize(
                model.TableConfiguration,
                JsonOptions);

            report.AggregationConfiguration =
                model.AggregationConfiguration == null
                    ? null
                    : JsonSerializer.Serialize(
                        model.AggregationConfiguration,
                        JsonOptions);

            report.SummaryConfiguration =
                model.SummaryConfiguration == null
                    ? null
                    : JsonSerializer.Serialize(
                        model.SummaryConfiguration,
                        JsonOptions);

            report.IsActive = model.IsActive;
            report.DisplayOrder = model.DisplayOrder;
            report.LastUpdatedBy = userID;

            // Replace existing access rules.
            if (!isNew)
            {
                _db.ReportAccesses.RemoveRange(report.AccessRules);
                report.AccessRules.Clear();
            }

            foreach (var rule in accessRules)
            {
                report.AccessRules.Add(new ReportAccess
                {
                    AccessType = rule.AccessType,
                    SubjectID = rule.SubjectID,
                    TransDate = now,
                    LastUpdatedBy = userID
                });
            }

            await _db.SaveChangesAsync(cancellationToken);

            return report.ReportID;
        }

        public async Task<bool> SetActiveAsync(long reportID, bool isActive, CancellationToken cancellationToken = default)
        {
            var report = await _db.Reports
                .FirstOrDefaultAsync(
                    x => x.ReportID == reportID,
                    cancellationToken);

            if (report == null)
                return false;

            if (report.IsActive == isActive)
                return true;

            report.IsActive = isActive;
            report.LastUpdatedBy = _currentUser.UserID;

            await _db.SaveChangesAsync(cancellationToken);

            return true;
        }

        public async Task<IEnumerable<ReportMetadata>> GetAccessibleReportsAsync(CancellationToken cancellationToken = default)
        {
            if (!_currentUser.IsAuthenticated)
                return Enumerable.Empty<ReportMetadata>();

            var userID = _currentUser.UserID;
            var roles = _currentUser.Roles.ToArray();

            var reports = await _db.Reports
                .AsNoTracking()
                .Where(report =>
                    report.IsActive &&
                    report.AccessRules.Any(access =>
                        (access.AccessType == "User" &&
                         access.SubjectID == userID) ||
                        (access.AccessType == "Role" &&
                         roles.Contains(access.SubjectID))))
                .OrderBy(report => report.DisplayOrder)
                .ThenBy(report => report.Name)
                .Select(report => new ReportMetadata
                {
                    ReportID = report.ReportID,
                    ReportKey = report.ReportKey,
                    Name = report.Name,
                    Description = report.Description,
                    DisplayOrder = report.DisplayOrder
                })
                .ToListAsync(cancellationToken);

            return reports;
        }

        private static void ValidateReport(ReportDefinitionViewModel model)
        {
            if (string.IsNullOrWhiteSpace(model.ReportKey))
                throw new ArgumentException("Report key is required.");

            if (model.ReportKey.Length > 100)
                throw new ArgumentException("Report key cannot exceed 100 characters.");

            if (string.IsNullOrWhiteSpace(model.Name))
                throw new ArgumentException("Report name is required.");

            if (model.Name.Length > 200)
                throw new ArgumentException("Report name cannot exceed 200 characters.");

            if (model.Description?.Length > 1000)
                throw new ArgumentException("Report description cannot exceed 1000 characters.");

            if (model.DatasetDefinitionID <= 0)
                throw new ArgumentException("A valid dataset must be selected.");

            if (model.TableConfiguration == null)
                throw new ArgumentException("Table configuration is required.");
        }

        private static List<ReportAccessViewModel> ValidateAccessRules(IEnumerable<ReportAccessViewModel>? accessRules)
        {
            var rules = (accessRules ?? [])
                .Select(x =>
                {
                    if (string.IsNullOrWhiteSpace(x.SubjectID))
                    {
                        throw new ArgumentException(
                            "Access rule SubjectID is required.");
                    }

                    var accessType = x.AccessType?.Trim();

                    if (string.Equals(
                        accessType, "Role", StringComparison.OrdinalIgnoreCase))
                    {
                        accessType = "Role";
                    }
                    else if (string.Equals(
                        accessType, "User", StringComparison.OrdinalIgnoreCase))
                    {
                        accessType = "User";
                    }
                    else
                    {
                        throw new ArgumentException(
                            "Access type must be either 'Role' or 'User'.");
                    }

                    var subjectID = x.SubjectID.Trim();

                    if (subjectID.Length > 150)
                    {
                        throw new ArgumentException(
                            "Access rule SubjectID cannot exceed 150 characters.");
                    }

                    return new ReportAccessViewModel
                    {
                        AccessType = accessType,
                        SubjectID = subjectID
                    };
                })
                .ToList();

            var duplicateRule = rules
                .GroupBy(
                    x => (x.AccessType, x.SubjectID),
                    new AccessRuleComparer())
                .Any(g => g.Count() > 1);

            if (duplicateRule)
            {
                throw new ArgumentException(
                    "Duplicate report access rules are not allowed.");
            }

            return rules;
        }

        private static ReportDefinitionViewModel MapToViewModel(ReportDefinition report)
        {
            return new ReportDefinitionViewModel
            {
                ReportID = report.ReportID,
                ReportKey = report.ReportKey,
                Name = report.Name,
                Description = report.Description,

                DatasetDefinitionID = report.DatasetDefinitionID,
                DatasetName = report.DatasetDefinition?.Name,
                DatasetKey = report.DatasetDefinition?.DatasetKey,

                TableConfiguration =
                    JsonSerializer.Deserialize<ReportTableConfiguration>(
                        report.TableConfiguration,
                        JsonOptions) ?? new(),

                AggregationConfiguration = string.IsNullOrWhiteSpace(report.AggregationConfiguration)
                    ? null
                    : JsonSerializer.Deserialize<AggregationConfiguration>(report.AggregationConfiguration, JsonOptions),

                SummaryConfiguration = string.IsNullOrWhiteSpace(report.SummaryConfiguration)
                    ? null
                    : JsonSerializer.Deserialize<ReportSummaryConfiguration>(report.SummaryConfiguration, JsonOptions),

                IsActive = report.IsActive,
                DisplayOrder = report.DisplayOrder,

                AccessRules = report.AccessRules
                    .Select(x => new ReportAccessViewModel
                    {
                        AccessType = x.AccessType,
                        SubjectID = x.SubjectID
                    })
                    .ToList()
            };
        }

        private sealed class AccessRuleComparer : IEqualityComparer<(string AccessType, string SubjectID)>
        {
            public bool Equals(
                (string AccessType, string SubjectID) x,
                (string AccessType, string SubjectID) y)
            {
                return StringComparer.OrdinalIgnoreCase.Equals(
                           x.AccessType, y.AccessType)
                       && StringComparer.OrdinalIgnoreCase.Equals(
                           x.SubjectID, y.SubjectID);
            }

            public int GetHashCode((string AccessType, string SubjectID) obj)
            {
                return HashCode.Combine(
                    StringComparer.OrdinalIgnoreCase.GetHashCode(obj.AccessType),
                    StringComparer.OrdinalIgnoreCase.GetHashCode(obj.SubjectID));
            }
        }
    }
}