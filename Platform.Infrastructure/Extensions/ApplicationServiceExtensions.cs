using Microsoft.Extensions.DependencyInjection;
using Platform.Application.Interfaces;
using Platform.Application.Interfaces.Master;
using Platform.Application.Interfaces.Permission;
using Platform.Infrastructure.Services;
using Platform.Infrastructure.Services.Master;
using Platform.Infrastructure.Services.Permission;

namespace Platform.Infrastructure.Extensions;

/// <summary>
/// Registers the application services (implementations of the Platform.Application interfaces). Per the framework there
/// are no repositories and no unit of work: services use the DbContext directly.
/// </summary>
public static class ApplicationServiceExtensions
{
    public static IServiceCollection AddApplicationServices(this IServiceCollection services)
    {
        // The single sign-on (Sikkim GO, section "Sso"): the only identity provider; its access tokens are accepted
        // (JwtAuthenticationExtensions) and the people and roles come from it alone
        services.AddOptions<SsoOptions>().BindConfiguration(SsoOptions.Section);
        services.AddHttpClient(SsoUserInfo.HttpClientName, client => client.Timeout = TimeSpan.FromSeconds(20));
        services.AddScoped<SsoUserInfo>();
        services.AddScoped<SsoRoleFilter>();
        services.AddScoped<ISsoSessionService, SsoSessionService>();
        services.AddScoped<IAccountService, SsoAccountService>();
        services.AddScoped<UserProfiles>();
        services.AddScoped<IPermissionService, PermissionService>();
        services.AddScoped<IDesignationService, DesignationService>();
        services.AddScoped<IEmployeeService, EmployeeService>();
        services.AddScoped<IOpenInfoService, OpenInfoService>();
        services.AddScoped<ISiteBrandingService, SiteBrandingService>();

        // Forms and applications
        services.AddScoped<IFormBuilderService, FormBuilderService>();
        services.AddScoped<IFormSubmissionService, FormSubmissionService>();
        services.AddScoped<IFormAutosaveService, FormAutosaveService>();
        services.AddScoped<IApplicationService, ApplicationService>();
        // Who sees which applications (section "ApplicationVisibility"; others: their Jurisdictions mappings)
        services.AddOptions<ApplicationVisibilityOptions>().BindConfiguration(ApplicationVisibilityOptions.Section);
        services.AddScoped<IApplicationFilterService, ApplicationFilterService>();

        // Masters
        services.AddScoped<IMasterListService, MasterListService>();
        services.AddScoped<IMasterJurisdictionSource, Platform.Infrastructure.Services.Workflow.MasterJurisdictionSource>();
        services.AddScoped<IFormDocumentChecklist, FormDocumentChecklist>();
        services.AddScoped<ISurveyService, SurveyService>();

        // Files
        services.AddScoped<IFileStorageService, FileStorageService>();
        services.AddScoped<IFileAttachmentService, FileAttachmentService>();
        services.AddScoped<IJsonBase64ImageProcessor, JsonBase64ImageProcessor>();
        services.AddScoped<IIPAddressService, IPAddressService>();


        services.AddScoped<IDashboardService, DashboardService>();
        return services;
    }
}
