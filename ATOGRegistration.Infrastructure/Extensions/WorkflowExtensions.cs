using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ATOGRegistration.Application.Interfaces;
using ATOGRegistration.Infrastructure.Services;
using ATOGRegistration.Infrastructure.Services.Payment;
using ATOGRegistration.Infrastructure.Services.Workflow;
using ATOGRegistration.Infrastructure.Services.Workflow.Otp;
using ATOGRegistration.Workflow;
using ATOGRegistration.Workflow.Interfaces.Adapters;

namespace ATOGRegistration.Infrastructure.Extensions;

public static class WorkflowExtensions
{
    /// <summary>
    /// One-time codes for workflow buttons ("Otp" section, <see cref="OtpOptions"/>): the built-in providers in the
    /// order of Otp:Channels (the first is the default), a fixed test code first when Otp:FixedCode is set. Register
    /// your own IWorkflowOtpProvider after this call to offer another channel.
    /// </summary>
    public static IServiceCollection AddOtpProviders(this IServiceCollection services, IConfiguration configuration)
    {
        var section = configuration.GetSection(OtpOptions.Section);
        services.Configure<OtpOptions>(section);
        services.AddHttpClient(SmsOtpProvider.HttpClientName, client => client.Timeout = TimeSpan.FromSeconds(20));
        // Any SMS through the same gateway (workflow notifications)
        services.AddScoped<SmsGateway>();

        var options = section.Get<OtpOptions>() ?? new OtpOptions();
        if (!string.IsNullOrWhiteSpace(options.FixedCode))
            services.AddScoped<IWorkflowOtpProvider, FixedCodeOtpProvider>();
        foreach (var channel in options.Channels.Select(c => c.Trim().ToLowerInvariant()).Distinct())
        {
            switch (channel)
            {
                case OtpChannels.Sms: services.AddScoped<IWorkflowOtpProvider, SmsOtpProvider>(); break;
                case OtpChannels.Email: services.AddScoped<IWorkflowOtpProvider, EmailOtpProvider>(); break;
                case OtpChannels.Log: services.AddScoped<IWorkflowOtpProvider, LogOtpProvider>(); break;
            }
        }
        return services;
    }

    /// <summary>
    /// Registers the ATOGRegistration.Workflow module and the SDMIS implementations of its host adapters.
    /// "Workflow:Directory:Mode" picks where users and roles come from:
    ///   Custom (default) – SDMIS Identity roles and permission matrix (WorkflowDirectory); jurisdiction from the
    ///                      Jurisdictions mappings (utblWfUserJurisdictions)
    ///   Identity         – SDMIS Identity users/roles read by the workflow, zones kept in utblWfUserZones
    ///   Local            – the workflow's own tables, optionally synced from a sign-on server ("Workflow:Directory:Sso")
    /// </summary>
    public static IServiceCollection AddWorkflowModule(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddWorkflow(configuration);

        services.AddScoped<IWorkflowSubjectProvider, WorkflowSubjectProvider>();
        services.AddScoped<IWorkflowFormCatalog, WorkflowFormCatalog>();
        services.AddScoped<IWorkflowMigrationSource, WorkflowMigrationSource>();
        services.AddScoped<IWorkflowNotifier, WorkflowNotifier>();
        services.AddScoped<IWorkflowZoneCatalog, WorkflowZoneCatalog>();
        services.AddScoped<IWorkflowMasterCatalog, WorkflowMasterCatalog>();
        services.AddScoped<IApplicationWorkflowBridge, ApplicationWorkflowBridge>();
        services.AddScoped<IApplicationStatusService, ApplicationStatusService>();
        services.AddScoped<IReportFormService, ReportFormService>();

        // Sample: your own code behind a workflow button (docs/workflow_custom_actions.md, samples 10, 13 and 14)
        services.AddScoped<ILandRecordsService, LandRecordsService>();
        services.AddWorkflowEventHandler<LandRecordsWorkflowHandler>();

        // Steps that verify fees paid offline: approving accepts the bank receipt, returning / rejecting rejects it
        services.AddWorkflowEventHandler<OfflinePaymentWorkflowHandler>();

        // Buttons that need the fees settled (e.g. approve while a bank receipt awaits verification)
        services.AddScoped<IWorkflowActionGuard, PaymentFeeGuard>();
        // Checks with outside systems a button may run (section "ExternalChecks"; keys by environment variable)
        services.Configure<ExternalChecksOptions>(configuration.GetSection(ExternalChecksOptions.Section));
        services.AddHttpClient(ConfiguredExternalChecks.HttpClientName);
        services.AddScoped<IWorkflowExternalChecks, ConfiguredExternalChecks>();
        // Suggested answers of officer forms (formulas over the answers, reports, the earlier licence, renewal lateness)
        services.AddScoped<IWorkflowFieldSuggestions, WorkflowFieldSuggestions>();

        services.AddOtpProviders(configuration);

        // Answers of the application form ("data.<question>") that workflow steps and actions may set
        services.AddScoped<IWorkflowSubjectAnswers, WorkflowSubjectAnswers>();

        // Columns of the application record that workflow steps and actions may set (End step, actions, Update Fields)
        services.AddWorkflowSubjectTable(options =>
        {
            options.Table = "dbo.utblFormBuilderApplications";
            options.KeyColumn = "Id";
            options.Locked["Status"] = "set by the workflow status";
            options.Locked["StatusDetailID"] = "set by the workflow status";
            options.Locked["ApplicationNumber"] = "auto-generated application number";
            options.Locked["CreatedById"] = "set when the application is created";
            options.Locked["CreatedOn"] = "set when the application is created";
            options.Locked["SubmittedOn"] = "set when the application is first submitted";
            options.Locked["LastModifiedById"] = "updated automatically on every change";
            options.Locked["LastModifiedOn"] = "updated automatically on every change";
            options.Locked["Metadata"] = "internal data of the application";
            options.Locked["MetadataJson"] = "internal data of the application";
            options.Labels["IsConverted"] = "Converted (Form B → Form A)";
            options.Labels["IsDead"] = "Deceased";
            options.Labels["ApplicationType"] = "Application type (form name)";
            options.Labels["DistrictID"] = "District (id)";
            options.Labels["BlockID"] = "Block (id)";
            options.Labels["GPUID"] = "GPU (id)";
            options.Labels["SurveyID"] = "Survey (id)";
            options.Labels["DisabilityTypeID"] = "Disability type (id)";
        });

        switch (configuration["Workflow:Directory:Mode"]?.Trim().ToLowerInvariant())
        {
            case "local":
                services.AddWorkflowLocalDirectory(configuration);
                break;
            case "identity":
                services.AddWorkflowIdentityDirectory(configuration);
                break;
            default:
                services.AddScoped<IWorkflowDirectory, WorkflowDirectory>();
                break;
        }

        return services;
    }
}
