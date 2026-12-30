using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using ATOGRegistration.Workflow.Data;
using ATOGRegistration.Workflow.Interfaces;
using ATOGRegistration.Workflow.Interfaces.Adapters;
using ATOGRegistration.Workflow.Models.Enums;
using ATOGRegistration.Workflow.Services;
using ATOGRegistration.Workflow.Services.Background;
using ATOGRegistration.Workflow.Services.Directory;
using ATOGRegistration.Workflow.Services.Handlers;
using ATOGRegistration.Workflow.Services.SubjectFields;

namespace ATOGRegistration.Workflow
{
    public static class DependencyInjection
    {
        /// <summary>
        /// Registers the workflow module. The host must also register its implementations of
        /// IWorkflowSubjectProvider and IWorkflowFormCatalog, and either its own IWorkflowDirectory or one of the
        /// built-in directories (AddWorkflowLocalDirectory for single sign-on, AddWorkflowIdentityDirectory for
        /// ASP.NET Identity). Optional: IWorkflowMigrationSource (move existing records onto workflows),
        /// IWorkflowNotifier (deliver notifications), IWorkflowContacts (reach people the directory does not hold) and IWorkflowZoneCatalog (name districts/blocks/GPUs).
        /// Connection string: "Workflow" if present, otherwise "DefaultConnection" (same database as the host).
        /// </summary>
        public static IServiceCollection AddWorkflow(this IServiceCollection services, IConfiguration configuration)
        {
            services.Configure<WorkflowOrganisationOptions>(configuration.GetSection(WorkflowOrganisationOptions.SectionName));
            return services.AddWorkflow(options => options.UseSqlServer(ConnectionString(configuration)));
        }

        private static string ConnectionString(IConfiguration configuration) =>
            configuration.GetConnectionString("Workflow")
            ?? configuration.GetConnectionString("DefaultConnection")
            ?? throw new InvalidOperationException("Neither Workflow nor DefaultConnection connection string was found.");

        /// <summary>Registers the workflow module with a custom database configuration (e.g. tests).</summary>
        public static IServiceCollection AddWorkflow(this IServiceCollection services, Action<DbContextOptionsBuilder> configureDatabase)
        {
            services.AddDbContext<WorkflowDbContext>(configureDatabase);
            services.AddMemoryCache();

            // Built-in step types
            services.AddWorkflowNodeHandler<ApplicationSubmittedHandler>();
            services.AddWorkflowNodeHandler<ReviewHandler>();
            services.AddWorkflowNodeHandler<ApplicantActionHandler>();
            services.AddWorkflowNodeHandler<WaitForEventHandler>();
            services.AddWorkflowNodeHandler<WaitPeriodHandler>();
            services.AddWorkflowNodeHandler<GenerateDocumentHandler>();
            services.AddWorkflowNodeHandler<ConditionHandler>();
            services.AddWorkflowNodeHandler<NotifyHandler>();
            services.AddWorkflowNodeHandler<UpdateFieldsHandler>();
            services.AddWorkflowNodeHandler<EndHandler>();

            services.AddSingleton<WorkflowNodeHandlerRegistry>();
            services.AddSingleton<WorkflowDefinitionValidator>();
            services.AddSingleton<WorkflowActionCatalog>();

            services.AddScoped<WorkflowDefinitionCache>();
            services.AddScoped<IWorkflowEngine, WorkflowEngine>();
            services.AddScoped<IWorkflowQueryService, WorkflowQueryService>();
            services.AddScoped<IWorkflowDefinitionService, WorkflowDefinitionService>();
            services.AddScoped<IWorkflowServiceCatalog, WorkflowServiceCatalog>();
            services.AddScoped<IWorkflowMigrationService, WorkflowMigrationService>();
            services.AddScoped<IWorkflowReportService, WorkflowReportService>();
            services.AddScoped<IWorkflowStatusCatalog, WorkflowStatusCatalog>();

            // Users and roles screen; the host's own IWorkflowDirectory unless a built-in directory is added
            services.TryAddSingleton(new WorkflowDirectorySettings());
            services.AddScoped<IWorkflowDirectoryAdmin, WorkflowDirectoryAdmin>();

            // Departments/sections, designations and postings, applied on top of whichever directory is registered
            services.AddScoped<WorkflowPostings>();
            services.AddScoped<WorkflowJurisdictionAccess>();
            services.TryAddSingleton<WorkflowJurisdictionSyncThrottle>();
            services.AddScoped(sp => new PostingAwareDirectory(sp.GetRequiredService<IWorkflowDirectory>(),
                sp.GetRequiredService<WorkflowPostings>(), sp.GetRequiredService<WorkflowJurisdictionAccess>()));
            services.AddScoped<WorkflowPeople>();
            services.AddOptions<WorkflowOrganisationOptions>();
            services.AddScoped<IWorkflowOrganisation, WorkflowOrganisation>();
            services.AddScoped<IWorkflowJurisdictions, WorkflowJurisdictions>();

            // Event processing (run by the background worker, or on demand)
            services.AddOptions<WorkflowWorkerOptions>();
            services.AddScoped<WorkflowOutboxProcessor>();
            services.AddScoped<WorkflowSlaMonitor>();
            services.AddWorkflowEventHandler<WorkflowNotificationHandler>();

            return services;
        }

        /// <summary>
        /// Runs notifications/event handlers and overdue reminders in the background. Register in one host process
        /// (e.g. the API, not the Web front end). Settings: configuration section "Workflow:Worker".
        /// </summary>
        public static IServiceCollection AddWorkflowBackgroundWorker(this IServiceCollection services, IConfiguration configuration)
        {
            services.Configure<WorkflowWorkerOptions>(configuration.GetSection(WorkflowWorkerOptions.SectionName));
            services.AddHostedService<WorkflowBackgroundWorker>();
            return services;
        }

        /// <summary>
        /// Users and roles from the workflow's own tables (utblWfUsers/Roles/UserRoles/UserZones), for hosts whose users
        /// sign in through a single sign-on server and are not in the host database. When "Workflow:Directory:Sso" is
        /// configured, users and roles are copied from the sign-on server (scheduled by the background worker, on
        /// "Sync now" and on each sign-in via IWorkflowDirectorySync.SignInAsync); administrators can add their own too.
        /// </summary>
        public static IServiceCollection AddWorkflowLocalDirectory(this IServiceCollection services, IConfiguration configuration)
        {
            services.Configure<SsoDirectoryOptions>(configuration.GetSection(SsoDirectoryOptions.SectionName));
            return services.AddWorkflowLocalDirectory();
        }

        /// <summary>Built-in directory with sign-on options set in code (e.g. tests).</summary>
        public static IServiceCollection AddWorkflowLocalDirectory(this IServiceCollection services, Action<SsoDirectoryOptions> configureSso)
        {
            services.Configure(configureSso);
            return services.AddWorkflowLocalDirectory();
        }

        private static IServiceCollection AddWorkflowLocalDirectory(this IServiceCollection services)
        {
            services.Replace(ServiceDescriptor.Singleton(new WorkflowDirectorySettings { Mode = WfDirectoryMode.Local }));
            services.AddScoped<LocalWorkflowDirectory>();
            services.AddScoped<WorkflowDirectoryBase>(sp => sp.GetRequiredService<LocalWorkflowDirectory>());
            services.Replace(ServiceDescriptor.Scoped<IWorkflowDirectory>(sp => sp.GetRequiredService<LocalWorkflowDirectory>()));

            services.AddHttpClient<SsoDirectoryClient>();
            services.AddScoped<IWorkflowDirectorySync, WorkflowDirectorySync>();
            return services;
        }

        /// <summary>
        /// Users and roles read straight from the host's ASP.NET Identity tables (configuration section
        /// "Workflow:Directory:Identity" names the tables and the optional display-name/active columns). Districts,
        /// blocks and GPUs per user are kept in utblWfUserZones.
        /// </summary>
        public static IServiceCollection AddWorkflowIdentityDirectory(this IServiceCollection services, IConfiguration configuration)
        {
            services.Configure<WorkflowIdentityDirectoryOptions>(configuration.GetSection(WorkflowIdentityDirectoryOptions.SectionName));
            return services.AddWorkflowIdentityDirectory(options => options.UseSqlServer(ConnectionString(configuration)));
        }

        /// <summary>Identity directory with a custom database configuration (e.g. tests).</summary>
        public static IServiceCollection AddWorkflowIdentityDirectory(this IServiceCollection services, Action<DbContextOptionsBuilder> configureDatabase,
            Action<WorkflowIdentityDirectoryOptions>? configureOptions = null)
        {
            if (configureOptions != null)
                services.Configure(configureOptions);

            services.AddDbContext<WorkflowIdentityDbContext>(options =>
            {
                configureDatabase(options);
                options.ReplaceService<IModelCacheKeyFactory, WorkflowIdentityModelCacheKeyFactory>();
            });
            services.Replace(ServiceDescriptor.Singleton(new WorkflowDirectorySettings { Mode = WfDirectoryMode.Identity }));
            services.AddScoped<IdentityWorkflowDirectory>();
            services.AddScoped<WorkflowDirectoryBase>(sp => sp.GetRequiredService<IdentityWorkflowDirectory>());
            services.Replace(ServiceDescriptor.Scoped<IWorkflowDirectory>(sp => sp.GetRequiredService<IdentityWorkflowDirectory>()));
            return services;
        }

        /// <summary>
        /// Lets steps and actions set columns of the host's application table (configuration section
        /// "Workflow:SubjectTable": Table, KeyColumn, Locked, Labels, Choices). SQL Server; columns are read from the
        /// database, auto-generated and locked ones cannot be set.
        /// </summary>
        public static IServiceCollection AddWorkflowSubjectTable(this IServiceCollection services, IConfiguration configuration)
        {
            services.Configure<SubjectTableOptions>(configuration.GetSection(SubjectTableOptions.SectionName));
            services.AddScoped<IWorkflowSubjectFields, SqlTableSubjectFields>();
            return services;
        }

        /// <summary>Application table set in code.</summary>
        public static IServiceCollection AddWorkflowSubjectTable(this IServiceCollection services, Action<SubjectTableOptions> configure)
        {
            services.Configure(configure);
            services.AddScoped<IWorkflowSubjectFields, SqlTableSubjectFields>();
            return services;
        }

        /// <summary>Adds a handler for queued workflow events (e.g. a webhook or integration).</summary>
        public static IServiceCollection AddWorkflowEventHandler<THandler>(this IServiceCollection services)
            where THandler : class, IWorkflowEventHandler
        {
            services.AddScoped<IWorkflowEventHandler, THandler>();
            return services;
        }

        /// <summary>Adds a step type. A handler with the same NodeType as a built-in replaces it.</summary>
        public static IServiceCollection AddWorkflowNodeHandler<THandler>(this IServiceCollection services)
            where THandler : class, IWorkflowNodeHandler
        {
            services.AddSingleton<IWorkflowNodeHandler, THandler>();
            return services;
        }
    }
}
