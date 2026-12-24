using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Platform.Api.Controllers;
using Platform.Application.DTOs;
using Platform.Application.Interfaces;
using Platform.Infrastructure.Data;
using Platform.Infrastructure.Services;
using Platform.Shared.Models;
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

        protected override object? Invoke(MethodInfo? method, object?[]? args)
        {
            if (method?.Name != nameof(IApplicationService.GetApplicationsListByUserAsync))
                throw new NotSupportedException(method?.Name);
            UserId = (string)args![0]!;
            Request = (ApplicationListRequest)args[1]!;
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
    public void Configured_form_fields_can_be_composed_with_sql_server_filters()
    {
        // ToQueryString checks translation without depending on a live SQL Server.
        using var db = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer("Server=localhost;Database=ListTranslationOnly;Integrated Security=true;TrustServerCertificate=true")
            .Options);
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ApplicationList:Forms:guide:NameField"] = "name-of-the-applicant",
            ["ApplicationList:Forms:guide:DistrictField"] = "district-of-application",
            ["ApplicationList:Forms:guide:DateOfBirthField"] = "date-of-birth"
        }).Build();

        var sql = (from a in db.utblFormBuilderApplications
                   join field in ApplicationListFields.Query(db, configuration) on a.Id equals field.ApplicationId
                   where field.DistrictID == 1 && field.DateOfBirth >= new DateTime(2000, 1, 1)
                   orderby a.CreatedOn descending, a.Id descending
                   select new { a.Id, field.ApplicantName, field.ContactNumber })
            .Take(10).ToQueryString();
        Assert.Contains("OPENJSON", sql);
        Assert.Contains("name-of-the-applicant", sql);
        Assert.Contains("DistrictID", sql);
        Assert.Contains("DateOfBirth", sql);
    }
}
