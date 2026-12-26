using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Platform.Api.Controllers;
using Platform.Application.DTOs;
using Platform.Application.Interfaces;
using Platform.Domain.Entities;
using Platform.Infrastructure.Data;
using Platform.Infrastructure.Services;
using Platform.Shared.Models;
using Platform.Workflow.Data;
using Platform.Workflow.Models.Entities;
using System.Reflection;
using System.Security.Claims;
using System.Text.Json;

namespace Platform.Infrastructure.Tests;

public class ApplicationListTests
{
    public class ApplicationServiceStub : DispatchProxy
    {
        public string? UserId { get; private set; }
        public ApplicationListRequest? Request { get; private set; }
        public bool DenyDashboardCategory { get; set; }

        protected override object? Invoke(MethodInfo? method, object?[]? args)
        {
            if (method?.Name != nameof(IApplicationService.GetApplicationsListByUserAsync))
                throw new NotSupportedException(method?.Name);
            UserId = (string)args![0]!;
            Request = (ApplicationListRequest)args[1]!;
            if (DenyDashboardCategory)
                return Task.FromException<Result<PaginatedResult<ApplicationListItemDto>>>(
                    new DashboardCategoryAccessDeniedException());
            return Task.FromResult(Result<PaginatedResult<ApplicationListItemDto>>.Succeed(
                PaginatedResult<ApplicationListItemDto>.Create(Array.Empty<ApplicationListItemDto>(), 0, Request.PageNumber, Request.PageSize)));
        }
    }

    private static (ApplicationsController Controller, ApplicationServiceStub Stub) Controller(string? userId)
    {
        var service = DispatchProxy.Create<IApplicationService, ApplicationServiceStub>();
        var claims = userId == null ? Array.Empty<Claim>() : new[] { new Claim("sub", userId) };
        return (new ApplicationsController(service, NullLogger<ApplicationsController>.Instance)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal(new ClaimsIdentity(claims, userId == null ? null : "test"))
                }
            }
        }, (ApplicationServiceStub)(object)service);
    }

    [Fact]
    public async Task Caller_cannot_use_another_users_id_for_drill_down()
    {
        var (controller, stub) = Controller("officer-1");
        var result = await controller.GetApplicationsListByUser("officer-2", new ApplicationListRequest());
        Assert.IsType<ForbidResult>(result.Result);
        Assert.Null(stub.Request);
    }

    [Fact]
    public async Task Unauthenticated_request_does_not_reach_application_service()
    {
        var (controller, stub) = Controller(null);
        var result = await controller.GetApplicationsListByUser("officer-1", new ApplicationListRequest());
        Assert.IsType<UnauthorizedResult>(result.Result);
        Assert.Null(stub.Request);
    }

    [Fact]
    public async Task Drill_down_ids_and_standard_filters_reach_service_together_including_empty_selection()
    {
        var (controller, stub) = Controller("officer-1");
        var request = new ApplicationListRequest
        {
            ApplicationIds = new List<string>(), FormDefinitionId = "guide", Gender = "Female",
            PageNumber = 2, PageSize = 10
        };
        var result = await controller.GetApplicationsListByUser("officer-1", request);
        Assert.IsType<OkObjectResult>(result.Result);
        Assert.Equal("officer-1", stub.UserId);
        Assert.Same(request, stub.Request);
        Assert.Empty(stub.Request!.ApplicationIds!);
    }

    [Fact]
    public void Empty_selection_is_not_the_same_as_an_omitted_selection()
    {
        var omitted = JsonSerializer.Deserialize<ApplicationListRequest>("{}");
        var empty = JsonSerializer.Deserialize<ApplicationListRequest>("""{"ApplicationIds":[]}""");
        Assert.Null(omitted!.ApplicationIds);
        Assert.Empty(empty!.ApplicationIds!);
    }

    [Fact]
    public void Candidate_query_translates_to_sql_server_with_filters_and_paging()
    {
        using var db = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer("Server=localhost;Database=ListTranslationOnly;Integrated Security=true;TrustServerCertificate=true")
            .Options);

        var sql = ApplicationListFields.Query(db, db.utblFormBuilderApplications.Where(a => a.CreatedById == "officer"))
            .Where(x => x.FormDefinitionId == "guide")
            .OrderByDescending(x => x.CreatedOn).ThenByDescending(x => x.ApplicationId)
            .Skip(10).Take(10).ToQueryString();

        Assert.Contains("utblFormBuilderFormSubmissions", sql);
        Assert.Contains("CreatedById", sql);
        Assert.Contains("FormDefinitionId", sql);
        Assert.Contains("OFFSET", sql);
    }

    [Theory]
    [InlineData("TO_NEW_APPLICATION", "ATOGRegistration TO", "NEW_APPLICATION")]
    [InlineData("TO_RETURNED_BY_DTO", "ATOGRegistration TO", "RETURNED_BY_DTO")]
    [InlineData("TO_INSPECTION_REPORT", "ATOGRegistration TO", "INSPECTION_REPORT")]
    [InlineData("TO_RESUBMITTED_BY_CITIZEN", "ATOGRegistration TO", "RESUBMITTED_BY_CITIZEN")]
    [InlineData("IA_NEW_INSPECTION", "ATOGRegistration IA", "NEW_INSPECTION")]
    [InlineData("IA_RE_INSPECTION", "ATOGRegistration IA", "RE_INSPECTION")]
    [InlineData("DTO_RECEIVED_FROM_TO", "ATOGRegistration DTO", "RECEIVED_FROM_TO")]
    [InlineData("DTO_PAYMENT_VERIFICATION", "ATOGRegistration DTO", "PAYMENT_VERIFICATION")]
    [InlineData("DTO_RESUBMITTED_BY_APPLICANT", "ATOGRegistration DTO", "RESUBMITTED_BY_APPLICANT")]
    public void Dashboard_category_resolves_to_required_role_and_classification(string key, string role, string category)
    {
        var resolved = OfficerDashboardCategory.Resolve(key.ToLowerInvariant());
        Assert.NotNull(resolved);
        Assert.Equal(role, resolved.OfficerRole);
        Assert.Equal(category, resolved.Category);
    }

    [Theory]
    [InlineData("")]
    [InlineData("OTHER")]
    [InlineData("ATOGRegistration DTO")]
    [InlineData("NEW_APPLICATION")]
    public void Unknown_or_ambiguous_dashboard_category_is_rejected(string key)
        => Assert.Null(OfficerDashboardCategory.Resolve(key));

    [Fact]
    public async Task Wrong_dashboard_role_returns_forbidden()
    {
        var (controller, stub) = Controller("officer-1");
        stub.DenyDashboardCategory = true;
        var result = await controller.GetApplicationsListByUser("officer-1",
            new ApplicationListRequest { DashboardCategory = "DTO_PAYMENT_VERIFICATION" });
        Assert.IsType<ForbidResult>(result.Result);
    }

    [Fact]
    public async Task Dashboard_membership_requires_an_active_user_and_active_matching_role()
    {
        using var db = new WorkflowDbContext(new DbContextOptionsBuilder<WorkflowDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        db.utblWfUsers.Add(new utblWfUser { Id = "officer-1", DisplayName = "Officer" });
        db.utblWfRoles.AddRange(
            new utblWfRole { Id = 1, Name = "ATOGRegistration TO" },
            new utblWfRole { Id = 2, Name = "ATOGRegistration DTO", IsActive = false });
        db.utblWfUserRoles.AddRange(
            new utblWfUserRole { UserId = "officer-1", RoleId = 1 },
            new utblWfUserRole { UserId = "officer-1", RoleId = 2 });
        await db.SaveChangesAsync();

        Assert.True(await OfficerDashboardAccess.HasRoleAsync(db, "officer-1", "ATOGRegistration TO"));
        Assert.False(await OfficerDashboardAccess.HasRoleAsync(db, "officer-1", "ATOGRegistration IA"));
        Assert.False(await OfficerDashboardAccess.HasRoleAsync(db, "officer-1", "ATOGRegistration DTO"));
        Assert.False(await OfficerDashboardAccess.HasRoleAsync(db, "other", "ATOGRegistration TO"));
        (await db.utblWfUsers.SingleAsync()).IsActive = false;
        await db.SaveChangesAsync();
        Assert.False(await OfficerDashboardAccess.HasRoleAsync(db, "officer-1", "ATOGRegistration TO"));
    }

    [Fact]
    public void Dashboard_category_composes_with_visibility_and_paging_in_sql_server()
    {
        using var db = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer("Server=localhost;Database=ListTranslationOnly;Integrated Security=true;TrustServerCertificate=true")
            .Options);
        var role = "ATOGRegistration TO";
        var category = "NEW_APPLICATION";
        var userId = "officer-1";
        var ids = db.DashboardOfficerApplications(userId)
            .Where(x => x.OfficerRole == role && x.DashboardCategory == category)
            .Select(x => x.ApplicationId);
        var visible = db.utblFormBuilderApplications.Where(a => a.CreatedById == userId && ids.Contains(a.Id));
        var sql = ApplicationListFields.Query(db, visible).OrderBy(x => x.ApplicationId)
            .Skip(10).Take(10).ToQueryString();
        Assert.Contains("[dbo].[udfDashboardOfficerApplications]", sql);
        Assert.Contains("OfficerRole", sql);
        Assert.Contains("DashboardCategory", sql);
        Assert.Contains("CreatedById", sql);
        Assert.Contains("OFFSET", sql);
    }

    private static IConfiguration Configuration() => new ConfigurationBuilder()
        .AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ApplicationList:Forms:guide:NameField"] = "name-of-the-applicant",
            ["ApplicationList:Forms:guide:DistrictField"] = "district-of-application",
            ["ApplicationList:Forms:guide:DateOfBirthField"] = "date-of-birth",
            ["ApplicationList:Forms:guide:ContactNumberField"] = "contact-number",
            ["ApplicationList:Forms:guide:GenderMasterCode"] = "gender"
        }).Build();

    private static async Task<ApplicationDbContext> SeedAsync()
    {
        var db = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        db.utblFormBuilderFormDefinitions.Add(new utblFormBuilderFormDefinition { Id = "guide", Name = "Guide registration" });
        db.utblMstDistricts.Add(new utblMstDistrict { DistrictID = 1, DistrictName = "Gangtok" });
        db.utblMstLists.Add(new utblMstList { ListID = 1, Code = "gender", Name = "Gender" });
        db.utblMstListItems.Add(new utblMstListItem { ListID = 1, ItemID = 4, Name = "Female" });
        void Add(string id, string owner, int day, string answers, string fallback = "")
        {
            db.utblFormBuilderApplications.Add(new utblFormBuilderApplication
            {
                Id = id, ApplicationNumber = id, CreatedById = owner, Name = fallback,
                CreatedOn = new DateTime(2026, 12, day)
            });
            db.utblFormBuilderFormSubmissions.Add(new utblFormBuilderFormSubmission
            {
                Id = id + "-latest", ApplicationId = id, FormDefinitionId = "guide",
                SubmittedOn = new DateTime(2026, 12, day), DataJson = answers, SubmittedById = owner
            });
        }
        Add("a", "citizen", 20, """{"name-of-the-applicant":"Zara","gender":4,"district-of-application":1,"date-of-birth":"2000-05-06","contact-number":"9800000001"}""");
        Add("b", "citizen", 19, """{"name-of-the-applicant":"Asha","gender":4,"district-of-application":1,"date-of-birth":"2001-01-01","contact-number":"9800000002"}""");
        Add("c", "citizen", 21, "invalid json", "Legacy name");
        Add("d", "other", 22, """{"name-of-the-applicant":"Hidden","gender":4,"district-of-application":1}""");
        db.utblFormBuilderFormSubmissions.Add(new utblFormBuilderFormSubmission
        {
            Id = "a-older", ApplicationId = "a", FormDefinitionId = "guide",
            SubmittedOn = new DateTime(2026, 12, 18), DataJson = """{"name-of-the-applicant":"Old name"}""", SubmittedById = "citizen"
        });
        await db.SaveChangesAsync();
        return db;
    }

    [Fact]
    public async Task Normal_page_uses_latest_submission_and_legacy_fallback_for_invalid_json()
    {
        using var db = await SeedAsync();
        var visible = db.utblFormBuilderApplications.Where(a => a.CreatedById == "citizen");
        var (items, count) = await ApplicationListFields.GetPageAsync(db, visible, Configuration(),
            new ApplicationListRequest(), 1, 2);

        Assert.Equal(3, count);
        Assert.Equal(new[] { "c", "a" }, items.Select(x => x.ApplicationId));
        Assert.Equal("Legacy name", items[0].ApplicantName);
        Assert.Equal("Zara", items[1].ApplicantName);
        Assert.Equal("Female", items[1].GenderName);
        Assert.Equal("Gangtok", items[1].DistrictName);
        Assert.Equal(new DateTime(2000, 5, 6), items[1].DateOfBirth);
        Assert.Equal("9800000001", items[1].ContactNumber);
    }

    [Fact]
    public async Task Dynamic_filters_count_all_matches_before_paging_and_sort_only_visible_applications()
    {
        using var db = await SeedAsync();
        var visible = db.utblFormBuilderApplications.Where(a => a.CreatedById == "citizen");
        var filters = new ApplicationListRequest
        {
            FormDefinitionId = "guide", Gender = "Female", DistrictID = 1, SortBy = "applicantName"
        };

        var (first, total) = await ApplicationListFields.GetPageAsync(db, visible, Configuration(), filters, 1, 1);
        var (second, secondTotal) = await ApplicationListFields.GetPageAsync(db, visible, Configuration(), filters, 2, 1);
        Assert.Equal(2, total);
        Assert.Equal(2, secondTotal);
        Assert.Equal("b", Assert.Single(first).ApplicationId);
        Assert.Equal("a", Assert.Single(second).ApplicationId);

        // Default newest-first order, dynamic filters still precede pagination.
        filters.SortBy = "";
        var (newest, matchingCount) = await ApplicationListFields.GetPageAsync(db, visible, Configuration(), filters, 1, 1);
        Assert.Equal(2, matchingCount);
        Assert.Equal("a", Assert.Single(newest).ApplicationId);
        filters.DateOfBirthFrom = new DateTime(2001, 1, 1);
        var (dobFiltered, dobCount) = await ApplicationListFields.GetPageAsync(db, visible, Configuration(), filters, 1, 1);
        Assert.Equal(1, dobCount);
        Assert.Equal("b", Assert.Single(dobFiltered).ApplicationId);
    }
}
