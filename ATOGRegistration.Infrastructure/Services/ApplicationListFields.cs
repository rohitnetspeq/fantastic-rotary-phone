using ATOGRegistration.Application.DTOs;
using ATOGRegistration.Domain.Entities;
using ATOGRegistration.Domain.Enums;
using ATOGRegistration.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.Configuration;


namespace ATOGRegistration.Infrastructure.Services
{

    /// <summary>The minimal projection needed to resolve configured answers from the latest submission.</summary>
    public sealed class ApplicationListCandidate
    {
        public string ApplicationId { get; init; } = string.Empty;
        public string FormDefinitionId { get; init; } = string.Empty;
        public string? FormName { get; init; }
        public string ApplicationNumber { get; init; } = string.Empty;
        public string? ApplicantName { get; init; }
        public string? Gender { get; init; }
        public long? DistrictID { get; init; }
        public DateTime CreatedOn { get; init; }
        public DateTime? SubmittedOn { get; init; }
        public DateTime? LastModifiedOn { get; init; }
        public ApplicationStatus Status { get; init; }
        public int? StatusDetailID { get; init; }
        public string? DataJson { get; init; }
    }

    /// <summary>
    /// Read-only application-list fields. SQL-translatable filters and normal paging use EF LINQ.
    /// Dynamic question values are resolved in C# from the authorized candidate submissions.
    /// </summary>
    public sealed class ApplicationListFields
    {
        public string ApplicationId { get; init; } = string.Empty;
        public string FormDefinitionId { get; init; } = string.Empty;
        public string? FormName { get; init; }
        public string ApplicationNumber { get; init; } = string.Empty;
        public string? ApplicantName { get; init; }
        public string? Gender { get; init; }
        public string? GenderName { get; init; }
        public long? DistrictID { get; init; }
        public string? DistrictName { get; init; }
        public DateTime? DateOfBirth { get; init; }
        public string? ContactNumber { get; init; }

        /// <summary>Supply the existing permission/jurisdiction-filtered applications query.</summary>
        public static IQueryable<ApplicationListCandidate> Query(
            ApplicationDbContext db, IQueryable<utblFormBuilderApplication> applications)
        {
            var submissions = db.utblFormBuilderFormSubmissions.AsNoTracking();
            return from application in applications
                   join submission in submissions on application.Id equals submission.ApplicationId
                   // Keep a single, deterministic latest submission for each application.
                   where submission.Id == submissions.Where(s => s.ApplicationId == application.Id)
                       .OrderByDescending(s => s.SubmittedOn).ThenByDescending(s => s.Id)
                       .Select(s => s.Id).FirstOrDefault()
                   join definition in db.utblFormBuilderFormDefinitions.AsNoTracking()
                       on submission.FormDefinitionId equals definition.Id into definitions
                   from definition in definitions.DefaultIfEmpty()
                   select new ApplicationListCandidate
                   {
                       ApplicationId = application.Id,
                       FormDefinitionId = submission.FormDefinitionId,
                       FormName = definition != null && definition.Name != "" ? definition.Name : application.ApplicationType,
                       ApplicationNumber = application.ApplicationNumber,
                       ApplicantName = application.Name,
                       Gender = application.Gender,
                       DistrictID = application.DistrictID,
                       CreatedOn = application.CreatedOn,
                       SubmittedOn = application.SubmittedOn,
                       LastModifiedOn = application.LastModifiedOn,
                       Status = application.Status,
                       StatusDetailID = application.StatusDetailID,
                       DataJson = submission.DataJson
                   };
        }

        public static async Task<(List<ApplicationListFields> Items, int TotalCount)> GetPageAsync(
            ApplicationDbContext db, IQueryable<utblFormBuilderApplication> applications,
            IConfiguration configuration, ApplicationListRequest filters, int pageNumber, int pageSize,
            ApplicationListQueue? defaultQueue = null)
        {
            var query = Query(db, applications);
            if (!string.IsNullOrWhiteSpace(filters.ApplicationNumber))
            {
                var number = filters.ApplicationNumber.Trim();
                query = query.Where(x => x.ApplicationNumber.Contains(number));
            }
            if (!string.IsNullOrWhiteSpace(filters.FormDefinitionId))
            {
                var id = filters.FormDefinitionId.Trim();
                query = query.Where(x => x.FormDefinitionId == id);
            }
            if (!string.IsNullOrWhiteSpace(filters.FormName))
            {
                var name = filters.FormName.Trim();
                query = query.Where(x => x.FormName != null && x.FormName.Contains(name));
            }

            var sort = (filters.SortBy ?? "").Trim().ToLowerInvariant();
            var descending = filters.SortDescending;
            var dynamicSort = sort is "name" or "applicantname" or "gender" or "district" or "districtname" or "dateofbirth" or "contactnumber";
            var dynamicFilter = !string.IsNullOrWhiteSpace(filters.SearchTerm)
                || !string.IsNullOrWhiteSpace(filters.ApplicantName)
                || !string.IsNullOrWhiteSpace(filters.Gender)
                || filters.DistrictID.HasValue
                || !string.IsNullOrWhiteSpace(filters.DistrictName)
                || filters.DateOfBirthFrom.HasValue || filters.DateOfBirthTo.HasValue
                || !string.IsNullOrWhiteSpace(filters.ContactNumber);
            var skip = (pageNumber - 1) * pageSize;

            if (sort.Length == 0 && defaultQueue != null)
            {
                var queueResolver = await LoadResolverAsync(db, configuration);
                return await defaultQueue.GetPageAsync(db, query, dynamicFilter, queueResolver,
                    fields => Matches(fields, filters), skip, pageSize);
            }

            var ordered = sort switch
            {
                "applicationnumber" => descending ? query.OrderByDescending(x => x.ApplicationNumber) : query.OrderBy(x => x.ApplicationNumber),
                "formname" or "category" => descending ? query.OrderByDescending(x => x.FormName) : query.OrderBy(x => x.FormName),
                "submittedon" => descending ? query.OrderByDescending(x => x.SubmittedOn) : query.OrderBy(x => x.SubmittedOn),
                "createdon" => descending ? query.OrderByDescending(x => x.CreatedOn) : query.OrderBy(x => x.CreatedOn),
                _ => query.OrderByDescending(x => x.CreatedOn)
            };
            ordered = ordered.ThenByDescending(x => x.ApplicationId);

            // Fast path: the count and page are both evaluated by the database. Only page submissions are parsed.
            if (!dynamicFilter && !dynamicSort)
            {
                var count = await query.CountAsync();
                if (skip >= count)
                    return (new List<ApplicationListFields>(), count);

                var resolver = await LoadResolverAsync(db, configuration);
                var candidates = await ordered.Skip(skip).Take(pageSize).ToListAsync();
                return (candidates.Select(resolver).ToList(), count);
            }

            // Arbitrary configured JSON keys cannot be translated by EF's JSON-owned entity mapping.
            // Scan only already-authorized candidates, streaming their submissions and retaining only resolved scalar fields.
            // With database ordering, retain just the requested page; dynamic answer sorting needs all matching scalar rows.
            var resolve = await LoadResolverAsync(db, configuration);
            var matched = new List<ApplicationListFields>();
            var totalCount = 0;
            await foreach (var candidate in ordered.AsAsyncEnumerable())
            {
                var fields = resolve(candidate);
                if (!Matches(fields, filters))
                    continue;

                if (dynamicSort || (totalCount >= skip && matched.Count < pageSize))
                    matched.Add(fields);
                totalCount++;
            }

            if (dynamicSort)
            {
                var comparer = StringComparer.OrdinalIgnoreCase;
                var sorted = sort switch
                {
                    "name" or "applicantname" => descending ? matched.OrderByDescending(x => x.ApplicantName, comparer) : matched.OrderBy(x => x.ApplicantName, comparer),
                    "gender" => descending ? matched.OrderByDescending(x => x.GenderName, comparer) : matched.OrderBy(x => x.GenderName, comparer),
                    "district" or "districtname" => descending ? matched.OrderByDescending(x => x.DistrictName, comparer) : matched.OrderBy(x => x.DistrictName, comparer),
                    "dateofbirth" => descending ? matched.OrderByDescending(x => x.DateOfBirth) : matched.OrderBy(x => x.DateOfBirth),
                    _ => descending ? matched.OrderByDescending(x => x.ContactNumber, comparer) : matched.OrderBy(x => x.ContactNumber, comparer)
                };
                matched = sorted.ThenByDescending(x => x.ApplicationId, StringComparer.Ordinal)
                    .Skip(skip).Take(pageSize).ToList();
            }
            return (matched, totalCount);
        }

        private static bool Matches(ApplicationListFields fields, ApplicationListRequest filters)
        {
            static bool Contains(string? value, string? filter) =>
                string.IsNullOrWhiteSpace(filter) || (value?.Contains(filter.Trim(), StringComparison.OrdinalIgnoreCase) ?? false);

            return (string.IsNullOrWhiteSpace(filters.SearchTerm) ||
                    Contains(fields.ApplicationNumber, filters.SearchTerm) ||
                    Contains(fields.ApplicantName, filters.SearchTerm) ||
                    Contains(fields.ContactNumber, filters.SearchTerm))
                && Contains(fields.ApplicantName, filters.ApplicantName)
                && (string.IsNullOrWhiteSpace(filters.Gender) ||
                    string.Equals(fields.Gender, filters.Gender.Trim(), StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(fields.GenderName, filters.Gender.Trim(), StringComparison.OrdinalIgnoreCase))
                && (!filters.DistrictID.HasValue || fields.DistrictID == filters.DistrictID)
                && Contains(fields.DistrictName, filters.DistrictName)
                && (!filters.DateOfBirthFrom.HasValue || fields.DateOfBirth >= filters.DateOfBirthFrom.Value.Date)
                && (!filters.DateOfBirthTo.HasValue || fields.DateOfBirth <= filters.DateOfBirthTo.Value.Date)
                && Contains(fields.ContactNumber, filters.ContactNumber);
        }

        private sealed record FieldMapping(string Name, string Gender, string? GenderMasterCode,
            string District, string DateOfBirth, string ContactNumber);

        private static async Task<Func<ApplicationListCandidate, ApplicationListFields>> LoadResolverAsync(
            ApplicationDbContext db, IConfiguration configuration)
        {
            var defaults = new FieldMapping("name", "gender", null, "district", "dateOfBirth", "contactNumber");
            var mappings = configuration.GetSection("ApplicationList:Forms").GetChildren().ToDictionary(
                form => form.Key,
                form => new FieldMapping(form["NameField"] ?? defaults.Name, form["GenderField"] ?? defaults.Gender,
                    form["GenderMasterCode"], form["DistrictField"] ?? defaults.District,
                    form["DateOfBirthField"] ?? defaults.DateOfBirth, form["ContactNumberField"] ?? defaults.ContactNumber),
                StringComparer.OrdinalIgnoreCase);

            var districts = await db.utblMstDistricts.AsNoTracking()
                .ToDictionaryAsync(x => x.DistrictID, x => x.DistrictName);
            var codes = mappings.Values.Select(x => x.GenderMasterCode)
                .OfType<string>().Where(x => !string.IsNullOrWhiteSpace(x)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            var genderLabels = new Dictionary<string, Dictionary<long, string>>(StringComparer.OrdinalIgnoreCase);
            if (codes.Length > 0)
            {
                var labels = await (from list in db.utblMstLists.AsNoTracking()
                                    join item in db.utblMstListItems.AsNoTracking() on list.ListID equals item.ListID
                                    where codes.Contains(list.Code)
                                    select new { list.Code, item.ItemID, item.Name }).ToListAsync();
                genderLabels = labels.GroupBy(x => x.Code, StringComparer.OrdinalIgnoreCase)
                    .ToDictionary(g => g.Key, g => g.ToDictionary(x => x.ItemID, x => x.Name), StringComparer.OrdinalIgnoreCase);
            }

            return candidate =>
            {
                var map = mappings.TryGetValue(candidate.FormDefinitionId, out var configured) ? configured : defaults;
                string? name = null, gender = null, district = null, dob = null, contact = null;
                if (!string.IsNullOrWhiteSpace(candidate.DataJson))
                {
                    try
                    {
                        using var json = JsonDocument.Parse(candidate.DataJson);
                        var answers = json.RootElement;
                        if (answers.ValueKind == JsonValueKind.Object)
                        {
                            name = ReadAnswer(answers, map.Name);
                            gender = ReadAnswer(answers, map.Gender);
                            district = ReadAnswer(answers, map.District);
                            dob = ReadAnswer(answers, map.DateOfBirth);
                            contact = ReadAnswer(answers, map.ContactNumber);
                        }
                    }
                    catch (JsonException)
                    {
                        // Older/malformed submissions still have their application-level fallback fields.
                    }
                }

                gender ??= candidate.Gender;
                var districtId = long.TryParse(district, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsedDistrict)
                    ? parsedDistrict : candidate.DistrictID;
                var genderName = gender;
                if (map.GenderMasterCode != null && genderLabels.TryGetValue(map.GenderMasterCode, out var labels)
                    && long.TryParse(gender, NumberStyles.Integer, CultureInfo.InvariantCulture, out var genderId)
                    && labels.TryGetValue(genderId, out var label))
                    genderName = label;

                return new ApplicationListFields
                {
                    ApplicationId = candidate.ApplicationId,
                    FormDefinitionId = candidate.FormDefinitionId,
                    FormName = candidate.FormName,
                    ApplicationNumber = candidate.ApplicationNumber,
                    ApplicantName = name ?? candidate.ApplicantName,
                    Gender = gender,
                    GenderName = genderName,
                    DistrictID = districtId,
                    DistrictName = districtId.HasValue && districts.TryGetValue(districtId.Value, out var districtName) ? districtName : null,
                    DateOfBirth = DateTime.TryParseExact(dob, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date : null,
                    ContactNumber = contact
                };
            };
        }

        private static string? ReadAnswer(JsonElement answers, string key)
        {
            if (!answers.TryGetProperty(key, out var value))
                return null;
            var text = value.ValueKind switch
            {
                JsonValueKind.String => value.GetString(),
                JsonValueKind.Number => value.GetRawText(),
                _ => null
            };
            return string.IsNullOrWhiteSpace(text) ? null : text.Trim();
        }
    }
}
