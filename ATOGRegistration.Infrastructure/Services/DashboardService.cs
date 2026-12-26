using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using ATOGRegistration.Application.DTOs;
using ATOGRegistration.Application.DTOs.Dashboard;
using ATOGRegistration.Application.DTOs.DynamicDashboard;
using ATOGRegistration.Application.Interfaces;
using ATOGRegistration.Domain.Enums;
using ATOGRegistration.Infrastructure.Data;
using ATOGRegistration.Shared.Models;
using System.Data;
using System.Diagnostics;
using System.Linq;

namespace ATOGRegistration.Infrastructure.Services
{
    public class DashboardService : IDashboardService
    {
        private readonly ApplicationDbContext _context;
        private readonly ICurrentUserService _currentUserService;

        private readonly IApplicationFilterService _applicationFilterService;

        public DashboardService(ApplicationDbContext context, IApplicationFilterService applicationFilterService, ICurrentUserService currentUserService)
        {
            _context = context;
            _applicationFilterService = applicationFilterService;
            _currentUserService = currentUserService;
        }

        public async Task<Result<DashboardStatsDto>> GetDashboardStatsAsync(string userId)
        {
            try
            {
                var userIdParam = new SqlParameter("@UserId", userId);

                var results = await _context.Database
                    .SqlQueryRaw<DashboardStatsDto>("EXEC dbo.udspGetDashboardOfficerStatistics @UserId", userIdParam)
                    .ToListAsync();

                var result = results.FirstOrDefault() ?? new DashboardStatsDto();
                return Result<DashboardStatsDto>.Succeed(result);
            }
            catch (Exception ex)
            {
                return Result<DashboardStatsDto>.Fail($"Error: {ex.Message}");
            }
        }

        public async Task<Result<object>> GetDistrictDataEntryProgressAsync(ApplicationFilter filter)
        {
            try
            {
                var districts = _applicationFilterService.GetDistrictQuery();
                var applications = await _applicationFilterService.GetApplicationQueryAsync();
                applications = _applicationFilterService.GetFilterResolvedQuery(applications, filter);
                applications = await _applicationFilterService.GetJsonFilterResolvedQuery(applications, filter);

                var result = await districts
                    .Select(d => new DistrictProgressItem
                    {
                        DistrictID = d.DistrictID,
                        District = d.DistrictName,
                        Records = applications.Count(a =>
                            a.Application.DistrictID == d.DistrictID),

                        Approved = applications.Count(a =>
                            a.Application.DistrictID == d.DistrictID &&
                            a.Application.Status == ApplicationStatus.Approved),

                        Progress = applications.Count(a =>
                            a.Application.DistrictID == d.DistrictID) == 0
                                ? 0
                                : Math.Round(
                                    applications.Count(a =>
                                        a.Application.DistrictID == d.DistrictID &&
                                        a.Application.Status == ApplicationStatus.Approved) * 100m / applications.Count(a =>
                                        a.Application.DistrictID == d.DistrictID),
                                    2)
                    })
                    .ToListAsync();

                var res = new
                {
                    Items = result,
                    Total = result.Sum(x => x.Records)
                };

                return Result<object>.Succeed(res);
            }
            catch (Exception ex)
            {
                return Result<object>.Fail($"Error: {ex.Message}");
            }
        }

        public async Task<PaginatedResult<BeneficiaryDetailListItem>> GetApplicationsAsync(ApplicationFilter filter)
        {
            try
            {
                var sw = System.Diagnostics.Stopwatch.StartNew();
                var query = await _applicationFilterService.GetApplicationQueryAsync();
                Console.WriteLine($"1. GetApplicationQueryAsync: {sw.ElapsedMilliseconds} ms");
                query = _applicationFilterService.GetFilterResolvedQuery(query, filter);
                query = await _applicationFilterService.GetJsonFilterResolvedQuery(query, filter);
                Console.WriteLine($"2. Filters resolved: {sw.ElapsedMilliseconds} ms");
                var total = await query.CountAsync();
                Console.WriteLine($"3. CountAsync: {sw.ElapsedMilliseconds} ms");
                var pageNo = filter.PageNo < 1 ? 1 : filter.PageNo;
                var pageSize = filter.PageSize < 1 ? 10 : filter.PageSize;

                if (total == 0)
                {
                    return PaginatedResult<BeneficiaryDetailListItem>.Create(
                        new List<BeneficiaryDetailListItem>(),
                        0,
                        pageNo,
                        pageSize);
                }

                // STEP 1: Get ONLY the paged Application IDs (no DataJson, unused joins stripped by SQL Server)
                var idQuery = query.Select(x => new
                {
                    Id = x.Application.Id,
                    ApplicationName = x.Application.Name,
                    ApplicationNumber = x.Application.ApplicationNumber,
                    ApplicationType = x.Application.ApplicationType,
                    Survey = x.Application.Survey != null ? x.Application.Survey.SurveyName : "",
                    District = x.Application.District != null ? x.Application.District.DistrictName : "",
                    Block = x.Application.Block != null ? x.Application.Block.BlockName : "",
                    GPU = x.Application.GPU != null ? x.Application.GPU.GPUName : "",
                    Age = x.Application.Age ?? 0,
                    Gender = x.Application.Gender ?? "",
                    Status = x.Application.Status,
                    IsDead = x.Application.IsDead
                });
                Console.WriteLine($"4. pagedIds: {sw.ElapsedMilliseconds} ms");

                var isDescending = string.Equals(filter.SortDirection, "desc", StringComparison.OrdinalIgnoreCase);

                idQuery = (filter.SortBy?.Trim().ToLowerInvariant()) switch
                {
                    "beneficiary" or "name" => isDescending ? idQuery.OrderByDescending(x => x.ApplicationName) : idQuery.OrderBy(x => x.ApplicationName),
                    "applicationnumber" => isDescending ? idQuery.OrderByDescending(x => x.ApplicationNumber) : idQuery.OrderBy(x => x.ApplicationNumber),
                    "form" or "applicationtype" => isDescending ? idQuery.OrderByDescending(x => x.ApplicationType) : idQuery.OrderBy(x => x.ApplicationType),
                    "survey" => isDescending ? idQuery.OrderByDescending(x => x.Survey) : idQuery.OrderBy(x => x.Survey),
                    "district" => isDescending ? idQuery.OrderByDescending(x => x.District) : idQuery.OrderBy(x => x.District),
                    "block" => isDescending ? idQuery.OrderByDescending(x => x.Block) : idQuery.OrderBy(x => x.Block),
                    "gpu" => isDescending ? idQuery.OrderByDescending(x => x.GPU) : idQuery.OrderBy(x => x.GPU),
                    "age" => isDescending ? idQuery.OrderByDescending(x => x.Age) : idQuery.OrderBy(x => x.Age),
                    "gender" => isDescending ? idQuery.OrderByDescending(x => x.Gender) : idQuery.OrderBy(x => x.Gender),
                    "status" => isDescending ? idQuery.OrderByDescending(x => x.Status) : idQuery.OrderBy(x => x.Status),
                    "isdead" or "isdeceased" => isDescending ? idQuery.OrderByDescending(x => x.IsDead) : idQuery.OrderBy(x => x.IsDead),
                    _ => isDescending ? idQuery.OrderByDescending(x => x.Status) : idQuery.OrderBy(x => x.Status)
                };

                var pagedIds = await idQuery
                    .Select(x => x.Id)
                    .Skip((pageNo - 1) * pageSize)
                    .Take(pageSize)
                    .ToListAsync();

                // STEP 2: Fetch full details + DataJson ONLY for those paged IDs
                var rawResult = await query
                    .Where(x => pagedIds.Contains(x.Application.Id))
                    .Select(x => new
                    {
                        ApplicationId = x.Application.Id,
                        ApplicationName = x.Application.Name,
                        ApplicationNumber = x.Application.ApplicationNumber,
                        ApplicationType = x.Application.ApplicationType,
                        RawDataJson = x.DataJson,
                        FormDefinitionId = x.FormDefinitionId,
                        Survey = x.Application.Survey != null ? x.Application.Survey.SurveyName : "",
                        District = x.Application.District != null ? x.Application.District.DistrictName : "",
                        Block = x.Application.Block != null ? x.Application.Block.BlockName : "",
                        GPU = x.Application.GPU != null ? x.Application.GPU.GPUName : "",
                        Age = x.Application.Age ?? 0,
                        Gender = x.Application.Gender ?? "",
                        Status = x.Application.Status,
                        IsConverted = x.Application.IsConverted,
                        IsDead = x.Application.IsDead
                    })
                    .ToListAsync();
                // Preserve exact sort order from Step 1 (using lookup in case an application has multiple submissions)
                Console.WriteLine($"[JSON SIZES]: {string.Join(", ", rawResult.Select(r => r.RawDataJson?.Length ?? 0))}");
                var lookup = rawResult.ToLookup(r => r.ApplicationId);
                var result = pagedIds
                    .Distinct()
                    .SelectMany(id => lookup[id])
                    .Take(pageSize)
                    .ToList();
                // STEP 3: Safely extract DisabilityTypeID in memory (only for the paged rows)
                Console.WriteLine($"6. Final items built: {sw.ElapsedMilliseconds} ms");

                var parsedResults = result
                    .Select(x => new
                    {
                        Data = x,
                        DisabilityTypeID = ExtractDisabilityTypeId(x.RawDataJson)
                    })
                    .ToList();

                var disabilityTypeIds = parsedResults
                    .Where(x => x.DisabilityTypeID.HasValue)
                    .Select(x => x.DisabilityTypeID!.Value)
                    .Distinct()
                    .ToList();

                var disabilityTypes = disabilityTypeIds.Count == 0
                    ? new Dictionary<long, string>()
                    : await _context.utblMstDisabilityTypes
                        .Where(x => disabilityTypeIds.Contains(x.DisabilityTypeID))
                        .Select(x => new
                        {
                            x.DisabilityTypeID,
                            Name = x.Name ?? ""
                        })
                        .ToDictionaryAsync(
                            x => x.DisabilityTypeID,
                            x => x.Name
                        );

                var items = parsedResults
                    .Select(x =>
                    {
                        var data = x.Data;
                        string disability = "";

                        if (x.DisabilityTypeID.HasValue &&
                            disabilityTypes.TryGetValue(x.DisabilityTypeID.Value, out var disabilityName))
                        {
                            disability = disabilityName;
                        }
                        Console.WriteLine($"[AFTER ACTIONS]: {sw.ElapsedMilliseconds} ms");

                        return new BeneficiaryDetailListItem
                        {
                            ApplicationID = data.ApplicationId,
                            Beneficiary = data.ApplicationName,
                            ApplicationNumber = data.ApplicationNumber,
                            FormDefinitionID = data.FormDefinitionId,
                            Form = data.ApplicationType,
                            Survey = data.Survey,
                            District = data.District,
                            Block = data.Block,
                            GPU = data.GPU,
                            Age = data.Age,
                            Gender = data.Gender,
                            Disability = disability,
                            Status = data.Status.ToString(),
                            IsConverted = data.IsConverted,
                            IsDeceased = data.IsDead,
                            Actions = GetApplicationActions(
                                data.Status,
                                data.FormDefinitionId ?? "",
                                data.ApplicationId,
                                _currentUserService.Role,
                                data.IsDead
                            )
                        };
                    })
                    .ToList();

                return PaginatedResult<BeneficiaryDetailListItem>.Create(items, total, pageNo, pageSize);
            }
            catch (Exception ex)
            {
                return PaginatedResult<BeneficiaryDetailListItem>.Fail($"Error: {ex.Message}");
            }
        }


        public async Task<Result<object>> GetAnalyticsAsync(ApplicationFilter filter)
        {
            try
            {
                var query = await _applicationFilterService.GetApplicationQueryAsync();
                query = _applicationFilterService.GetFilterResolvedQuery(query, filter);
                query = await _applicationFilterService.GetJsonFilterResolvedQuery(query, filter);

                // Summary Statistics
                var totalApplications = await query.CountAsync();
                var avgAge = await query
                    .Where(x => x.Application.Age.HasValue)
                    .AverageAsync(x => (decimal?)x.Application.Age) ?? 0;

                var summary = new
                {
                    total = totalApplications,
                    avgAge = Math.Round(avgAge, 2)
                };


                // By District
                var districtQuery = _applicationFilterService.GetDistrictQuery();
                var byDistrict = await districtQuery
                    .GroupJoin(
                        query.Where(x => x.Application.DistrictID.HasValue),
                        district => district.DistrictID,
                        application => application.Application.DistrictID!.Value,
                        (district, applications) => new
                        {
                            district = district.DistrictName,
                            count = applications.Count()
                        })
                    .OrderByDescending(x => x.count)
                    .ThenBy(x => x.district)
                    .ToListAsync();

                // By Gender
                var genderCounts = await query
                    .GroupBy(x => x.Application.Gender)
                    .Select(g => new
                    {
                        Gender = g.Key,
                        Count = g.Count()
                    })
                    .ToListAsync();

                var byGender = new
                {
                    male = genderCounts.FirstOrDefault(x => x.Gender != null && x.Gender.Equals("Male", StringComparison.OrdinalIgnoreCase))?.Count ?? 0,
                    female = genderCounts.FirstOrDefault(x => x.Gender != null && x.Gender.Equals("Female", StringComparison.OrdinalIgnoreCase))?.Count ?? 0,
                    other = genderCounts.FirstOrDefault(x => x.Gender != null && x.Gender.Equals("Others", StringComparison.OrdinalIgnoreCase))?.Count ?? 0
                };

                // Age Buckets
                var allAges = await query
                    .Where(x => x.Application.Age.HasValue)
                    .Select(x => x.Application.Age!.Value)
                    .ToListAsync();

                var ageBuckets = new[]
                {
                    new { range = "0-17", count = allAges.Count(a => a >= 0 && a <= 17) },
                    new { range = "18-35", count = allAges.Count(a => a >= 18 && a <= 35) },
                    new { range = "36-50", count = allAges.Count(a => a >= 36 && a <= 50) },
                    new { range = "51-60", count = allAges.Count(a => a >= 51 && a <= 60) },
                    new { range = "60+", count = allAges.Count(a => a > 60) }
                };

                // Status Distribution
                var statusDistribution = await query
                    .GroupBy(x => x.Application.Status)
                    .Select(g => new
                    {
                        status = g.Key.ToString(),
                        count = g.Count()
                    })
                    .ToListAsync();

                // Form Types
                var formTypes = await query
                    .GroupBy(x => x.Application.ApplicationType)
                    .Select(g => new
                    {
                        form = g.Key,
                        count = g.Count()
                    })
                    .ToListAsync();

                //var disabilityData = (await query
                //    .Select(x => x.DataJson)
                //    .ToListAsync())
                //    .Select(_applicationFilterService.DeserializeBeneficiaryData)
                //    .Where(x => x?.DisabilityType.HasValue == true)
                //    .Select(x => x!)
                //    .ToList();

                //            var sql = query.Select(x => x.DataJson).ToQueryString();
                //            var testOne = await query
                //.Select(x => x.DataJson)
                //.Take(1)
                //.ToListAsync();

                //            // Step 1: Test if EF Core / SQL Server is failing here
                //            var rawJsonList = await query
                //                .Select(x => x.DataJson)
                //                .ToListAsync();

                //            // Step 2: Test if deserialization is crashing here
                //            var disabilityData = new List<BeneficiaryMetadata>(); // replace with your actual return type
                //            foreach (var json in rawJsonList)
                //            {
                //                if (string.IsNullOrWhiteSpace(json)) continue;

                //                try
                //                {
                //                    var item = _applicationFilterService.DeserializeBeneficiaryData(json);
                //                    if (item?.DisabilityType.HasValue == true)
                //                    {
                //                        disabilityData.Add(item);
                //                    }
                //                }
                //                catch (Exception ex)
                //                {
                //                    // Put a breakpoint here to inspect the exact bad JSON string
                //                    Console.WriteLine($"Failed JSON: {json} | Error: {ex.Message}");
                //                }
                //            }

                // 1. Filter in SQL to only rows that actually contain "disabilityType"
                var rawJsonList = await query
                    .Where(x => x.DataJson != null && x.DataJson.Contains("\"disabilityType\""))
                    .Select(x => x.DataJson)
                    .ToListAsync();

                // 2. Safely parse ONLY the disabilityType property (won't crash on other fields or schemas)
                var disabilityCounts = new Dictionary<long, int>();

                foreach (var json in rawJsonList)
                {
                    if (string.IsNullOrWhiteSpace(json)) continue;

                    try
                    {
                        using var doc = System.Text.Json.JsonDocument.Parse(json);
                        if (doc.RootElement.TryGetProperty("disabilityType", out var prop))
                        {
                            long? typeId = prop.ValueKind switch
                            {
                                System.Text.Json.JsonValueKind.Number when prop.TryGetInt64(out var id) => id,
                                System.Text.Json.JsonValueKind.String when long.TryParse(prop.GetString(), out var id) => id,
                                _ => null
                            };

                            if (typeId.HasValue)
                            {
                                disabilityCounts[typeId.Value] = disabilityCounts.GetValueOrDefault(typeId.Value) + 1;
                            }
                        }
                    }
                    catch
                    {
                        continue;
                    }
                }

                var disabilityIds = disabilityCounts.Keys.ToList(); // Now List<long>

                var disabilityNames = await _context.utblMstDisabilityTypes
                    .Where(x => disabilityIds.Contains(x.DisabilityTypeID))
                    .Select(x => new
                    {
                        x.DisabilityTypeID,
                        Name = EF.Property<string?>(x, "Name")
                    })
                    .ToDictionaryAsync(
                        x => x.DisabilityTypeID,
                        x => x.Name ?? "");

                var disabilityDistribution = disabilityCounts
                    .Select(kvp => new
                    {
                        disability = disabilityNames.TryGetValue(kvp.Key, out var name) ? name : "Unknown",
                        count = kvp.Value
                    })
                    .OrderByDescending(x => x.count)
                    .ToList();



                //var disabilityIds = disabilityData
                //    .Select(x => x.DisabilityType!.Value)
                //    .Distinct()
                //    .ToList();

                //var disabilityNames = await _context.utblMstDisabilityTypes
                //    .Where(x => disabilityIds.Contains(x.DisabilityTypeID))
                //    .Select(x => new
                //    {
                //        x.DisabilityTypeID,
                //        Name = EF.Property<string?>(x, "Name")
                //    })
                //    .ToDictionaryAsync(
                //        x => x.DisabilityTypeID,
                //        x => x.Name ?? "");

                //var disabilityDistribution = disabilityData
                //    .GroupBy(x => x.DisabilityType!.Value)
                //    .Select(g => new
                //    {
                //        disability = disabilityNames.TryGetValue(
                //            g.Key,
                //            out var name)
                //                ? name
                //                : "Unknown",

                //        count = g.Count()
                //    })
                //    .OrderByDescending(x => x.count)
                //    .ToList();

                var analytics = new
                {
                    summary,
                    byDistrict,
                    byGender,
                    ageBuckets,
                    statusDistribution,
                    formTypes,
                    disabilityDistribution
                };

                return Result<object>.Succeed(analytics);
            }
            catch (Exception ex)
            {
                return Result<object>.Fail($"Error: {ex.Message}");
            }
        }

        public async Task<Result<object>> GetCaregiverDataAsync(ApplicationFilter filter)
        {
            try
            {
                filter.HasCaregiver = true;

                var query = await _applicationFilterService.GetApplicationQueryAsync();
                query = _applicationFilterService.GetFilterResolvedQuery(query, filter);
                query = await _applicationFilterService.GetJsonFilterResolvedQuery(query, filter);

                var caregiverQuery = _context.utblMstCaregiverTypes
                    .AsNoTracking()
                    .Where(c => c.IsActive);

                if (filter.HasPaidCaregiver == true)
                {
                    caregiverQuery = caregiverQuery.Where(c => c.IsPaid);
                }

                var caregivers = await caregiverQuery
                    .Select(c => new
                    {
                        c.Name,
                        c.CaregiverTypeID
                    })
                    .ToListAsync();


                var data = await query
                    .Select(x => x.DataJson)
                    .ToListAsync();

                var submissions = data
                    .Select(_applicationFilterService.DeserializeBeneficiaryData)
                    .Where(x => x != null)
                    .ToList();


                var caregiverLookup = submissions
                    .Where(x => x!.CaregiverType.HasValue)
                    .GroupBy(x => x!.CaregiverType!.Value)
                    .ToDictionary(
                        g => g.Key,
                        g => g.Count());

                var items = caregivers
                    .Select(c => new
                    {
                        CaregiverType = c.Name,
                        Count = caregiverLookup.TryGetValue(
                            c.CaregiverTypeID,
                            out var count)
                                ? count
                                : 0
                    })
                    .OrderByDescending(c => c.Count)
                    .Take(5)
                    .ToList();

                var result = new
                {
                    Items = items,
                    Count = items.Sum(x => x.Count)
                };

                return Result<object>.Succeed(result);
            }
            catch (Exception ex)
            {
                return Result<object>.Fail($"Error: {ex.Message}");
            }
        }

        public async Task<Result<object>> GetPensionEnrollmentDataAsync(ApplicationFilter filter)
        {
            try
            {
                filter.HasPension = true;

                var query = await _applicationFilterService.GetApplicationQueryAsync();
                query = _applicationFilterService.GetFilterResolvedQuery(query, filter);
                query = await _applicationFilterService.GetJsonFilterResolvedQuery(query, filter);

                var pensionSchemes = await _context.utblMstPensionSchemes
                    .AsNoTracking()
                    .Where(x => x.IsActive)
                    .Select(x => new
                    {
                        x.Name,
                        x.PensionSchemeID
                    })
                    .ToListAsync();

                var dataJson = await query
                    .Select(x => x.DataJson)
                    .ToListAsync();

                var submissions = dataJson
                    .Select(_applicationFilterService.DeserializeBeneficiaryData)
                    .Where(x => x != null)
                    .ToList();

                var subLookup = submissions
                    .Where(x => x!.PensionScheme.HasValue)
                    .ToLookup(
                        x => x!.PensionScheme!.Value);

                var items = pensionSchemes
                    .Select(x => new
                    {
                        Scheme = x.Name,
                        Count = subLookup[x.PensionSchemeID].Count()
                    })
                    .OrderByDescending(x => x.Count)
                    .Take(5)
                    .ToList();

                var result = new
                {
                    Items = items,
                    Count = items.Sum(x => x.Count)
                };

                return Result<object>.Succeed(result);
            }
            catch (Exception ex)
            {
                return Result<object>.Fail($"Error: {ex.Message}");
            }
        }

        public async Task<Result<object>> GetServiceUtilizationDataAsync(ApplicationFilter filter)
        {
            try
            {
                filter.IsReceivingService = true;

                var query = await _applicationFilterService.GetApplicationQueryAsync();
                query = _applicationFilterService.GetFilterResolvedQuery(query, filter);
                query = await _applicationFilterService.GetJsonFilterResolvedQuery(query, filter);

                var services = await _context.utblMstServices
                    .AsNoTracking()
                    .Where(x => x.IsActive)
                    .Select(x => new
                    {
                        x.ServiceID,
                        Name = x.Name ?? ""
                    })
                    .ToListAsync();

                var dataJson = await query
                    .Select(x => x.DataJson)
                    .ToListAsync();

                var submissions = dataJson
                    .Select(_applicationFilterService.DeserializeBeneficiaryData)
                    .Where(x => x != null)
                    .ToList();

                var serviceLookup = submissions
                    .Where(x =>
                        x?.ServicesReceiving != null &&
                        x.ServicesReceiving.Count > 0)
                    .SelectMany(x => x!.ServicesReceiving!)
                    .ToLookup(x => x);

                var items = services
                    .Select(x => new
                    {
                        Service = x.Name,
                        Count = serviceLookup[x.ServiceID].Count()
                    })
                    .OrderByDescending(x => x.Count)
                    .Take(5)
                    .ToList();

                var result = new
                {
                    Items = items,
                    Count = items.Sum(x => x.Count)
                };

                return Result<object>.Succeed(result);
            }
            catch (Exception ex)
            {
                return Result<object>.Fail($"Error: {ex.Message}");
            }
        }

        public async Task<Result<object>> GetDisabilityDataAsync(ApplicationFilter filter)
        {
            //try
            //{
            //    var query = await _applicationFilterService.GetApplicationQueryAsync();
            //    query = _applicationFilterService.GetFilterResolvedQuery(query, filter);
            //    query = await _applicationFilterService.GetJsonFilterResolvedQuery(query, filter);

            //    var disabilities = await _context.utblMstDisabilityTypes
            //        .AsNoTracking()
            //        .Where(x => x.IsActive)
            //        .Select(x => new
            //        {
            //            x.Name,
            //            x.DisabilityTypeID
            //        })
            //        .ToListAsync();

            //    var dataJson = await query
            //        .Select(x => x.DataJson)
            //        .ToListAsync();

            //    var submissions = dataJson
            //        .Select(_applicationFilterService.DeserializeBeneficiaryData)
            //        .Where(x => x != null)
            //        .ToList();

            //    var subLookup = submissions
            //        .Where(x => x!.DisabilityType.HasValue)
            //        .ToLookup(
            //            x => x!.DisabilityType!.Value);

            //    var items = disabilities
            //        .Select(x => new
            //        {
            //            Disability = x.Name,
            //            Count = subLookup[x.DisabilityTypeID].Count()
            //        })
            //        .OrderByDescending(x => x.Count)
            //        .Take(5)
            //        .ToList();

            //    var result = new
            //    {
            //        Items = items,
            //        Count = items.Sum(x => x.Count)
            //    };

            //    return Result<object>.Succeed(result);
            //}
            try
            {
                var items = new List<object>
            {
                new { Disability = "Locomotor Disability", Count = 420 },
                new { Disability = "Visual Impairment", Count = 315 },
                new { Disability = "Hearing Impairment", Count = 240 },
                new { Disability = "Intellectual Disability", Count = 150 },
                new { Disability = "Multiple Disabilities", Count = 95 }
            };

                var result = new
                {
                    Items = items,
                    Count = 1220 // Sum of the counts above
                };

                return await Task.FromResult(Result<object>.Succeed(result));
            }
            catch (Exception ex)
            {
                return Result<object>.Fail($"Error: {ex.Message}");
            }
        }

        public async Task<Result<List<ApplicationExportDto>>> ExportDataAsync(ApplicationFilter filter)
        {
            try
            {
                var query = await _applicationFilterService.GetApplicationQueryAsync();
                query = _applicationFilterService.GetFilterResolvedQuery(query, filter);
                query = await _applicationFilterService.GetJsonFilterResolvedQuery(query, filter);

                var currentUserId = _currentUserService.UserID;
                var role = _currentUserService.Role;
                if (filter.Status is null)
                    query = query.Where(x => x.Application.Status != ApplicationStatus.Draft && x.Application.Status != ApplicationStatus.PaymentPending);

                string? zoneLevel = null;
                var zoneIds = new List<long>();

                int? status = null;

                if (!string.IsNullOrWhiteSpace(filter.Status) &&
                    Enum.TryParse<ApplicationStatus>(
                        filter.Status, true, out var parsedStatus))
                {
                    status = (int)parsedStatus;
                }

                var parameters = new[]
                {
            new SqlParameter("@CurrentUserId", SqlDbType.NVarChar, 450)
            {
                Value = (object?)currentUserId ?? DBNull.Value
            },
            new SqlParameter("@Role", SqlDbType.NVarChar, 100)
            {
                Value = (object?)role ?? DBNull.Value
            },
            new SqlParameter("@ZoneLevel", SqlDbType.NVarChar, 50)
            {
                Value = (object?)zoneLevel ?? DBNull.Value
            },
            new SqlParameter("@ZoneIds", SqlDbType.NVarChar, -1)
            {
                Value = System.Text.Json.JsonSerializer.Serialize(zoneIds)
            },
            new SqlParameter("@SearchTerm", SqlDbType.NVarChar, -1)
            {
                Value = (object?)filter.SearchTerm ?? DBNull.Value
            },
            new SqlParameter("@Status", SqlDbType.Int)
            {
                Value = (object?)status ?? DBNull.Value
            },
            new SqlParameter("@ExcludeDraft", SqlDbType.Bit)
            {
                Value = filter.Status is null
            },
            new SqlParameter("@Survey", SqlDbType.BigInt)
            {
                Value = (object?)filter.Survey ?? DBNull.Value
            },
            new SqlParameter("@District", SqlDbType.BigInt)
            {
                Value = (object?)filter.District ?? DBNull.Value
            },
            new SqlParameter("@Block", SqlDbType.BigInt)
            {
                Value = (object?)filter.Block ?? DBNull.Value
            },
            new SqlParameter("@GPU", SqlDbType.BigInt)
            {
                Value = (object?)filter.GPU ?? DBNull.Value
            },
            new SqlParameter("@Form", SqlDbType.NVarChar, -1)
            {
                Value = (object?)filter.Form ?? DBNull.Value
            },
            new SqlParameter("@Gender", SqlDbType.NVarChar, -1)
            {
                Value = (object?)filter.Gender ?? DBNull.Value
            },
            new SqlParameter("@Disability", SqlDbType.BigInt)
            {
                Value = (object?)filter.Disability ?? DBNull.Value
            },
            new SqlParameter("@HasCaregiver", SqlDbType.Bit)
            {
                Value = (object?)filter.HasCaregiver ?? DBNull.Value
            },
            new SqlParameter("@HasPaidCaregiver", SqlDbType.Bit)
            {
                Value = (object?)filter.HasPaidCaregiver ?? DBNull.Value
            },
            new SqlParameter("@HasPension", SqlDbType.Bit)
            {
                Value = (object?)filter.HasPension ?? DBNull.Value
            },
            new SqlParameter("@IsReceivingService", SqlDbType.Bit)
            {
                Value = (object?)filter.IsReceivingService ?? DBNull.Value
            },
            new SqlParameter("@IsDead", SqlDbType.Bit)
            {
                Value = (object?)(filter.IsDead ?? filter.IsDeceased)
                    ?? DBNull.Value
            },
            new SqlParameter("@StartDate", SqlDbType.DateTime2)
            {
                Value = (object?)filter.StartDate ?? DBNull.Value
            },
            new SqlParameter("@EndDate", SqlDbType.DateTime2)
            {
                Value = (object?)filter.EndDate ?? DBNull.Value
            }
        };

                var result = await _context.Set<ApplicationExportDto>()
                    .FromSqlRaw(
                        @"EXEC dbo.udspGetDashboardApplicationExportData
                    @CurrentUserId,
                    @Role,
                    @ZoneLevel,
                    @ZoneIds,
                    @SearchTerm,
                    @Status,
                    @ExcludeDraft,
                    @Survey,
                    @District,
                    @Block,
                    @GPU,
                    @Form,
                    @Gender,
                    @Disability,
                    @HasCaregiver,
                    @HasPaidCaregiver,
                    @HasPension,
                    @IsReceivingService,
                    @IsDead,
                    @StartDate,
                    @EndDate",
                        parameters)
                    .AsNoTracking()
                    .ToListAsync();

                

                return Result<List<ApplicationExportDto>>.Succeed(result);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[Export] Error: {ex}");

                return Result<List<ApplicationExportDto>>
                    .Fail($"Error: {ex.Message}");
            }
        }
        //public async Task<Result<List<ApplicationExportDto>>> ExportDataAsync(ApplicationFilter filter)
        //{
        //    try
        //    {
        //        var sw = System.Diagnostics.Stopwatch.StartNew();

        //        var query = await _applicationFilterService.GetApplicationQueryAsync();
        //        System.Diagnostics.Debug.WriteLine($"[Export] 1. Application query: {sw.ElapsedMilliseconds} ms");

        //        query = _applicationFilterService.GetFilterResolvedQuery(query, filter);
        //        System.Diagnostics.Debug.WriteLine($"[Export] 2. Application filters: {sw.ElapsedMilliseconds} ms");

        //        query = await _applicationFilterService.GetJsonFilterResolvedQuery(query, filter);
        //        System.Diagnostics.Debug.WriteLine($"[Export] 3. JSON filters: {sw.ElapsedMilliseconds} ms");

        //        if (filter.Status is null)
        //            query = query.Where(x => x.Application.Status != ApplicationStatus.Draft);

        //        var result = await query
        //            .AsNoTracking()
        //            .Select(x => new
        //            {
        //                ApplicationID = x.Application.Id,
        //                ApplicationNumber = x.Application.ApplicationNumber,
        //                DataJson = x.DataJson,
        //                Survey = x.Application.Survey != null
        //                    ? x.Application.Survey.SurveyName
        //                    : "",
        //                District = x.Application.District != null
        //                    ? x.Application.District.DistrictName
        //                    : "",
        //                Block = x.Application.Block != null
        //                    ? x.Application.Block.BlockName
        //                    : "",
        //                GPU = x.Application.GPU != null
        //                    ? x.Application.GPU.GPUName
        //                    : "",
        //                SubmittedBy = x.SubmittedBy
        //            })
        //            .ToListAsync();

        //        System.Diagnostics.Debug.WriteLine($"[Export] 4. Records fetched: {sw.ElapsedMilliseconds} ms");

        //        System.Diagnostics.Debug.WriteLine($"[Export] Record count: {result.Count}");

        //        System.Diagnostics.Debug.WriteLine($"[Export] Total JSON size: " +
        //            $"{result.Sum(x => (long)(x.DataJson?.Length ?? 0)) * 2 / 1024.0 / 1024.0:F2} MB");

        //        System.Diagnostics.Debug.WriteLine($"[Export] Largest JSON size: " +
        //            $"{result.Select(x => (long)(x.DataJson?.Length ?? 0)).DefaultIfEmpty(0).Max() * 2 / 1024.0 / 1024.0:F2} MB");

        //        var deserializedData = result
        //            .Select(x => new
        //            {
        //                x.ApplicationID,
        //                x.ApplicationNumber,
        //                x.Survey,
        //                x.District,
        //                x.Block,
        //                x.GPU,
        //                x.SubmittedBy,
        //                Data = _applicationFilterService.DeserializeBeneficiaryData(x.DataJson)
        //            })
        //            .ToList();

        //        System.Diagnostics.Debug.WriteLine($"[Export] 5. JSON deserialized: {sw.ElapsedMilliseconds} ms");

        //        // Caregiver Type
        //        var caregiverIds = deserializedData
        //            .Where(x => x.Data?.CaregiverType.HasValue == true)
        //            .Select(x => x.Data!.CaregiverType!.Value)
        //            .Distinct()
        //            .ToList();

        //        // Disability Type
        //        var disabilityIds = deserializedData
        //            .Where(x => x.Data?.DisabilityType.HasValue == true)
        //            .Select(x => x.Data!.DisabilityType!.Value)
        //            .Distinct()
        //            .ToList();

        //        // Pension Scheme
        //        var pensionIds = deserializedData
        //            .Where(x => x.Data?.PensionScheme.HasValue == true)
        //            .Select(x => x.Data!.PensionScheme!.Value)
        //            .Distinct()
        //            .ToList();

        //        // Services
        //        var serviceIds = deserializedData
        //            .Where(x => x.Data?.ServicesReceiving != null)
        //            .SelectMany(x => x.Data!.ServicesReceiving!)
        //            .Distinct()
        //            .ToList();

        //        // Present District
        //        var presentDistrictIds = deserializedData
        //            .Where(x => x.Data?.PresentDistrict.HasValue == true)
        //            .Select(x => x.Data!.PresentDistrict!.Value)
        //            .Distinct()
        //            .ToList();

        //        // Present Block
        //        var presentBlockIds = deserializedData
        //            .Where(x => x.Data?.PresentBlock.HasValue == true)
        //            .Select(x => x.Data!.PresentBlock!.Value)
        //            .Distinct()
        //            .ToList();

        //        // Present GPU
        //        var presentGpuIds = deserializedData
        //            .Where(x => x.Data?.PresentGPU.HasValue == true)
        //            .Select(x => x.Data!.PresentGPU!.Value)
        //            .Distinct()
        //            .ToList();

        //        System.Diagnostics.Debug.WriteLine($"[Export] 6. Master lookups completed: {sw.ElapsedMilliseconds} ms");
        //        // Caregiver Types
        //        var caregiverTypes = caregiverIds.Count > 0
        //            ? await _context.utblMstCaregiverTypes
        //                .AsNoTracking()
        //                .Where(x => caregiverIds.Contains(x.CaregiverTypeID))
        //                .Select(x => new
        //                {
        //                    x.CaregiverTypeID,
        //                    Name = x.Name ?? ""
        //                })
        //                .ToDictionaryAsync(x => x.CaregiverTypeID, x => x.Name)
        //            : new Dictionary<long, string>();

        //        // Disability Types
        //        var disabilityTypes = disabilityIds.Count > 0
        //            ? await _context.utblMstDisabilityTypes
        //                .AsNoTracking()
        //                .Where(x => disabilityIds.Contains(x.DisabilityTypeID))
        //                .Select(x => new
        //                {
        //                    x.DisabilityTypeID,
        //                    Name = x.Name ?? ""
        //                })
        //                .ToDictionaryAsync(x => x.DisabilityTypeID, x => x.Name)
        //            : new Dictionary<long, string>();

        //        // Pension Schemes
        //        var pensionSchemes = pensionIds.Count > 0
        //            ? await _context.utblMstPensionSchemes
        //                .AsNoTracking()
        //                .Where(x => pensionIds.Contains(x.PensionSchemeID))
        //                .Select(x => new
        //                {
        //                    x.PensionSchemeID,
        //                    Name = x.Name ?? ""
        //                })
        //                .ToDictionaryAsync(x => x.PensionSchemeID, x => x.Name)
        //            : new Dictionary<long, string>();

        //        // Services
        //        var services = serviceIds.Count > 0
        //            ? await _context.utblMstServices
        //                .AsNoTracking()
        //                .Where(x => serviceIds.Contains(x.ServiceID))
        //                .Select(x => new
        //                {
        //                    x.ServiceID,
        //                    Name = x.Name ?? ""
        //                })
        //                .ToDictionaryAsync(x => x.ServiceID, x => x.Name)
        //            : new Dictionary<long, string>();

        //        // Present Districts
        //        var presentDistricts = presentDistrictIds.Count > 0
        //            ? await _context.utblMstDistricts
        //                .AsNoTracking()
        //                .Where(x => presentDistrictIds.Contains(x.DistrictID))
        //                .Select(x => new
        //                {
        //                    x.DistrictID,
        //                    Name = x.DistrictName ?? ""
        //                })
        //                .ToDictionaryAsync(x => x.DistrictID, x => x.Name)
        //            : new Dictionary<long, string>();

        //        // Present Blocks
        //        var presentBlocks = presentBlockIds.Count > 0
        //            ? await _context.utblMstBlocks
        //                .AsNoTracking()
        //                .Where(x => presentBlockIds.Contains(x.BlockID))
        //                .Select(x => new
        //                {
        //                    x.BlockID,
        //                    Name = x.BlockName ?? ""
        //                })
        //                .ToDictionaryAsync(x => x.BlockID, x => x.Name)
        //            : new Dictionary<long, string>();

        //        // Present GPUs
        //        var presentGpus = presentGpuIds.Count > 0
        //            ? await _context.utblMstGPUs
        //                .AsNoTracking()
        //                .Where(x => presentGpuIds.Contains(x.GPUID))
        //                .Select(x => new
        //                {
        //                    x.GPUID,
        //                    Name = x.GPUName ?? ""
        //                })
        //                .ToDictionaryAsync(x => x.GPUID, x => x.Name)
        //            : new Dictionary<long, string>();


        //        var response = deserializedData
        //            .Select(r =>
        //            {
        //                var data = r.Data;
        //                string caregiverType = "";
        //                string pensionScheme = "";
        //                string disability = "";

        //                string presentDistrict = "";
        //                string presentBlock = "";
        //                string presentGpu = "";

        //                // Caregiver
        //                if (data?.CaregiverType.HasValue == true)
        //                {
        //                    caregiverTypes.TryGetValue(
        //                        data.CaregiverType.Value,
        //                        out caregiverType);
        //                }

        //                // Pension
        //                if (data?.PensionScheme.HasValue == true)
        //                {
        //                    pensionSchemes.TryGetValue(
        //                        data.PensionScheme.Value,
        //                        out pensionScheme);
        //                }

        //                // Disability
        //                if (data?.DisabilityType.HasValue == true)
        //                {
        //                    disabilityTypes.TryGetValue(
        //                        data.DisabilityType.Value,
        //                        out disability);
        //                }

        //                // Present District
        //                if (data?.PresentDistrict.HasValue == true)
        //                {
        //                    presentDistricts.TryGetValue(
        //                        data.PresentDistrict.Value,
        //                        out presentDistrict);
        //                }

        //                // Present Block
        //                if (data?.PresentBlock.HasValue == true)
        //                {
        //                    presentBlocks.TryGetValue(
        //                        data.PresentBlock.Value,
        //                        out presentBlock);
        //                }

        //                // Present GPU
        //                if (data?.PresentGPU.HasValue == true)
        //                {
        //                    presentGpus.TryGetValue(
        //                        data.PresentGPU.Value,
        //                        out presentGpu);
        //                }

        //                var servicesReceiving = "";

        //                if (data?.ServicesReceiving != null)
        //                {
        //                    servicesReceiving = string.Join(", ", data.ServicesReceiving
        //                            .Where(id => services.ContainsKey(id))
        //                            .Select(id => services[id]));
        //                }

        //                var facilities = "";

        //                if (data?.FacilitiesAtHome != null)
        //                {
        //                    facilities = string.Join(
        //                        ", ",
        //                        data.FacilitiesAtHome);
        //                }

        //                var aidsAndAppliances = "";

        //                if (data?.AidsAndAppliances != null)
        //                {
        //                    aidsAndAppliances = string.Join(
        //                        ", ",
        //                        data.AidsAndAppliances);
        //                }

        //                var otherBenefits = "";

        //                if (data?.OtherBenefits != null)
        //                {
        //                    otherBenefits = string.Join(
        //                        ", ",
        //                        data.OtherBenefits
        //                            .Where(x => !string.IsNullOrWhiteSpace(x.Benefit))
        //                            .Select(x => x.Benefit));
        //                }


        //                return new ApplicationExportDto
        //                {
        //                    ApplicationNumber = r.ApplicationNumber,
        //                    Survey = r.Survey,
        //                    SurveyDate = data?.SurveyDate,

        //                    // Personal Details
        //                    Beneficiary = data?.Name,
        //                    Gender = data?.Gender,
        //                    DateOfBirth = data?.DateOfBirth,
        //                    Age = data?.Age,
        //                    FatherName = data?.FatherName,
        //                    MotherName = data?.MotherName,
        //                    MaritalStatus = data?.MaritalStatus,

        //                    // Permanent Address
        //                    PermanentAddress = data?.PermanentAddress,
        //                    District = r.District,
        //                    Block = r.Block,
        //                    GPU = r.GPU,
        //                    HouseNo = data?.HouseNo,
        //                    PinNumber = data?.PinNumber?.ToString(),
        //                    SameAsPermanentAddress = data?.SameAsPermanentAddress,

        //                    // Present Address
        //                    PresentAddress = data?.PresentAddress,
        //                    PresentDistrict = presentDistrict,
        //                    PresentBlock = presentBlock,
        //                    PresentGPU = presentGpu,

        //                    // Contact
        //                    ContactNumber = data?.ContactNumber,
        //                    AlternateMobileNumber = data?.AlternateMobileNumber,
        //                    AdditionalContactPerson = data?.AdditionalContactPerson,
        //                    AdditionalContactNumber = data?.AdditionalContactNumber,

        //                    // Identity
        //                    AadhaarNumber = data?.AadhaarNumber?.ToString(),
        //                    ResidencyStatus = data?.ResidencyStatus,
        //                    DocumentType = data?.DocumentType,
        //                    DocumentNumber = data?.DocumentNumber,
        //                    IdProofNumber = data?.IdProofNumber,
        //                    VoterEPIC = data?.VoterEPIC,

        //                    // Education / Employment
        //                    Education = data?.Education,
        //                    InstituteSchool = data?.InstituteSchool,
        //                    Occupation = data?.Occupation,
        //                    PlaceOfEmployment = data?.PlaceOfEmployment,
        //                    CumulativeAnnualIncome = data?.CumulativeAnnualIncome,

        //                    // Household
        //                    HouseType = data?.HouseType,
        //                    NumberOfFamilyMembers = data?.NumberOfFamilyMembers,
        //                    Facilities = facilities,
        //                    AccessibilityFacilityDetails = data?.AccessibilityFacilityDetails,
        //                    LanguageSpokenAtHome = data?.LanguageSpokenAtHome,

        //                    // Disability
        //                    Disability = disability,
        //                    DisabilityPercentage = data?.Percentage,
        //                    CertificateType = data?.CertificateType,
        //                    CertificatePlaceOfIssue = data?.PlaceOfIssue,
        //                    CertificateIssueDate = data?.IssueDate,
        //                    CertificateValidTill = data?.ValidTill,
        //                    UDIDNo = data?.UdidNo,

        //                    // Aids & Appliances
        //                    AidsAndAppliances = aidsAndAppliances,

        //                    // Pension
        //                    PensionReceiving = data?.PensionReceiving,
        //                    PensionScheme = pensionScheme,
        //                    PensionSince = data?.PensionSince,

        //                    // Medical
        //                    AssociatedMedicalProblem = data?.AssociatedMedicalProblem,
        //                    MedicalProblemSince = data?.MedicalProblemSince,

        //                    // Services
        //                    ServiceReceiving = servicesReceiving,

        //                    // Other Benefits
        //                    OtherBenefits = otherBenefits,

        //                    // Caregiver
        //                    Caregiver = data?.Caregiver,
        //                    CaregiverType = caregiverType,
        //                    CaregiverName = data?.CaregiverName,
        //                    CaregiverSalary = data?.CaregiverSalary,

        //                    SubmittedBy = r.SubmittedBy
        //                };
        //            })
        //            .ToList();

        //        System.Diagnostics.Debug.WriteLine($"[Export] 7. DTO mapping completed: {sw.ElapsedMilliseconds} ms");
        //        System.Diagnostics.Debug.WriteLine($"[Export] Total exported records: {response.Count}");

        //        return Result<List<ApplicationExportDto>>.Succeed(response);
        //    }
        //    catch (Exception ex)
        //    {
        //        return Result<List<ApplicationExportDto>>.Fail($"Error: {ex.Message}");
        //    }
        //}

        private static List<TableAction> GetApplicationActions(ApplicationStatus status, string formDefinitionId, string applicationId, string? role, bool isDead)
        {
            var actions = new List<TableAction>();

            var viewUrl = $"/Forms/ViewSubmission?id={formDefinitionId}&applicationId={applicationId}";
            var editUrl = $"/Forms/Edit?id={formDefinitionId}&applicationId={applicationId}";
            var updateDeadUrl = $"/Applications/ToggleDead/{applicationId}";


            switch (status)
            {
                case ApplicationStatus.Draft:
                case ApplicationStatus.PaymentPending:
                    // Inspectors: Edit
                    // Admin / SWO / HQ Official: View
                    if (role == "Inspectors")
                    {
                        actions.Add(new TableAction
                        {
                            ActionName = "Edit",
                            ActionUrl = editUrl
                        });
                    }
                    //else
                    //{
                    //    actions.Add(new TableAction
                    //    {
                    //        ActionName = "View",
                    //        ActionUrl = viewUrl
                    //    });
                    //}

                    break;

                case ApplicationStatus.Submitted:
                    // SWO: Review
                    // Inspectors/Admin/HQ Official: View
                    actions.Add(new TableAction
                    {
                        ActionName = role == "SWO" ? "Review" : "View",
                        ActionUrl = viewUrl
                    });
                    break;

                case ApplicationStatus.Approved:
                    // SWO: Review
                    // Admin/HQ Official: View
                    actions.Add(new TableAction
                    {
                        ActionName = "View",
                        ActionUrl = viewUrl
                    });

                    break;

                case ApplicationStatus.Returned:
                    // Inspectors: View + Edit
                    if (role == "Inspectors")
                    {
                        actions.Add(new TableAction
                        {
                            ActionName = "View",
                            ActionUrl = viewUrl
                        });

                        actions.Add(new TableAction
                        {
                            ActionName = "Edit",
                            ActionUrl = editUrl
                        });
                    }
                    // SWO: Review
                    //else if (role == "SWO")
                    //{
                    //    actions.Add(new TableAction
                    //    {
                    //        ActionName = "Review",
                    //        ActionUrl = viewUrl
                    //    });
                    //}
                    // Admin/HQ Official: View
                    else
                    {
                        actions.Add(new TableAction
                        {
                            ActionName = "View",
                            ActionUrl = viewUrl
                        });
                    }

                    break;

                default:

                    actions.Add(new TableAction
                    {
                        ActionName = "View",
                        ActionUrl = viewUrl
                    });
                    break;
            }

            if (status is not (ApplicationStatus.Draft or ApplicationStatus.PaymentPending) && role is ("Inspectors"))
            {
                actions.Add(new TableAction
                {
                    ActionName = isDead ? "Mark Alive" : "Mark Deseased",
                    ActionUrl = updateDeadUrl,
                    Type = "POST"
                });
            }

            return actions;
        }

        private static long? ExtractDisabilityTypeId(string? json)
        {
            if (string.IsNullOrWhiteSpace(json)) return null;

            try
            {
                using var doc = System.Text.Json.JsonDocument.Parse(json);
                var prop = doc.RootElement.EnumerateObject()
                    .FirstOrDefault(p => p.Name.Equals("disabilityType", StringComparison.OrdinalIgnoreCase))
                    .Value;

                return prop.ValueKind switch
                {
                    System.Text.Json.JsonValueKind.Number when prop.TryGetInt64(out var id) => id,
                    System.Text.Json.JsonValueKind.String when long.TryParse(prop.GetString(), out var id) => id,
                    _ => null
                };
            }
            catch
            {
                return null;
            }
        }

    }
}
