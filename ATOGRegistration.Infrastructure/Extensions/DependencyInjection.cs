using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ATOGRegistration.Application.Interfaces;
using ATOGRegistration.Application.Interfaces.Permission;
using ATOGRegistration.CMS;
using ATOGRegistration.DynamicDashboard.Configurations;
using ATOGRegistration.DynamicDashboard.Extensions;
using ATOGRegistration.DynamicDashboard.Services.Interfaces;
using ATOGRegistration.Infrastructure.Data;
using ATOGRegistration.Infrastructure.Extensions;
using ATOGRegistration.Infrastructure.Permissions;
using ATOGRegistration.Infrastructure.Services;
using ATOGRegistration.Infrastructure.Services.DynamicDashboard;
using ATOGRegistration.Infrastructure.Services.Permission;
using ATOGRegistration.Licensing.Data;
using ATOGRegistration.Payment.Data;
using ATOGRegistration.Workflow.Data;

namespace ATOGRegistration.Infrastructure
{

    public static class DependencyInjection
    {
        public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
        {
            services.AddPersistence(configuration);
            services.AddJwtAuthentication(configuration);
            services.AddApplicationServices();
            services.AddEmailService(configuration);
            services.AddWorkflowModule(configuration);
            services.AddPaymentModule(configuration);
            services.AddLicensingModule(configuration);
            services.AddCms(configuration);
            services.AddFileSecurity(configuration);

            services.AddScoped<EndpointDiscoveryService>();

            // Dynamic Permission
            services.AddSingleton<IAuthorizationPolicyProvider, DynamicPermissionPolicyProvider>();
            services.AddScoped<IAuthorizationHandler, PermissionHandler>();

            // A refused call says which permission is missing (JSON) instead of an empty 403
            services.AddSingleton<IAuthorizationMiddlewareResultHandler, PermissionDeniedResultHandler>();
            services.AddScoped<IMenuService, MenuService>();

            // Roles of people other than the signed-in one (permission screens): the directory synced from Sikkim GO.
            // The signed-in person's roles always come from Sikkim GO's claims (JwtAuthenticationExtensions).
            services.AddScoped<IUserRoleProvider, WorkflowUserRoleProvider>();

            services.AddHttpContextAccessor();
            services.AddScoped<ICurrentUserService, CurrentUserService>();

			// Dynamic Dashboard and Report
			services.AddDynamicDashboard(
				configuration,
				dashboard =>
				{
					dashboard
						.AddDbContext<ApplicationDbContext>(modulePrefix: "App", moduleDisplayName: "APP", maxNavigationDepth: 0)
						.AddDbContext<WorkflowDbContext>(modulePrefix: "Wf", moduleDisplayName: "Workflow", maxNavigationDepth: 0)
						.AddDbContext<PaymentDbContext>(modulePrefix: "Pay", moduleDisplayName: "Payment", maxNavigationDepth: 0)
						.AddDbContext<LicensingDbContext>(modulePrefix: "Lic", moduleDisplayName: "Licensing", maxNavigationDepth: 0);
				}
			)
			.Configure<DynamicDashboardScopeOptions>(configuration.GetSection("DynamicDashboard:Scope"))
			.AddScoped<InfrastructureDynamicDashboardScopePolicy>()
			.AddScoped<IDynamicDashboardScopePolicy>(sp => sp.GetRequiredService<InfrastructureDynamicDashboardScopePolicy>());

			return services;
        }
    }
}
	

