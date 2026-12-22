using Microsoft.AspNetCore.RateLimiting;
using Microsoft.OpenApi.Models;
using ATOGRegistration.Api.Middlewares;
using ATOGRegistration.Infrastructure;
using ATOGRegistration.Infrastructure.Data;
using ATOGRegistration.Infrastructure.Data.Permission;
using ATOGRegistration.Infrastructure.Permissions;
using ATOGRegistration.Licensing;
using ATOGRegistration.Csc;
using ATOGRegistration.Payment;
using ATOGRegistration.SsoServices;
using ATOGRegistration.Workflow;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddHttpContextAccessor(); // Add this for IHttpContextAccessor support
builder.Services.AddInfrastructure(builder.Configuration); // internally calls AddPersistence, AddJwtAuthentication (Sikkim GO tokens only), AddApplicationServices
builder.Services.Configure<ATOGRegistration.Api.Integration.IntegrationOptions>(builder.Configuration.GetSection(ATOGRegistration.Api.Integration.IntegrationOptions.Section)); // keys of the services' own code (api/integration)
builder.Services.AddWorkflowBackgroundWorker(builder.Configuration); // workflow notifications and overdue reminders (section Workflow:Worker)
builder.Services.AddPaymentReconciliationWorker(); // checks unfinished payments with the gateways (section Payment:Worker)
builder.Services.AddLicenceReminderWorker(); // licence renewal reminders (Admin → Licences → Rules), sent through the workflow notifications
builder.Services.AddCscReconciliationWorker(); // asks CSC Bridge about VLE wallet payments left pending (section Csc:Worker)
builder.Services.AddSsoServicesWorkers(); // notifications and application statistics to the sign-on server (section SsoServices)
//builder.Services.AddDynamicDashboard(builder.Configuration); // Dynamic dashboard

// 1. Register EndpointPolicyRegistry as Singleton
var policyRegistry = new EndpointPolicyRegistry();
builder.Services.AddSingleton<IEndpointPolicyRegistry>(policyRegistry);

// 2. Build a temporary ServiceProvider to load database policies at startup
var intermediateServiceProvider = builder.Services.BuildServiceProvider();
using (var scope = intermediateServiceProvider.CreateScope())
{
    var dbContext = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

    // Load endpoint-to-policy mappings from DB
    // Assuming DB table columns: EndpointKey ("Exams.Approve") and PolicyName ("CanApproveExams")
    // Keys without an endpoint (PlatformPermissionKeys.WithoutEndpoint) have no route
    var dbMappings = dbContext.utblAppPermissions.Where(e => e.RoutePath != null).ToDictionary(e => e.RoutePath!, e => e.PermissionKey);

    policyRegistry.SetMappings(dbMappings!);
}

// 3. Register Controllers with the Dynamic Convention using the loaded policies
builder.Services.AddControllers(options =>
{
    options.Conventions.Add(new DynamicPermissionConvention(policyRegistry, builder.Configuration));
});

///builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
//builder.Services.AddSwaggerGen();
builder.Services.AddSwaggerGen(options =>
{
    // 1. Create the configuration for the Authorize button modal
    options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Description = "JWT Authorization header using the Bearer scheme. Enter your token below.",
        Name = "Authorization",
        In = ParameterLocation.Header,
        Type = SecuritySchemeType.Http,
        Scheme = "bearer"
    });

    // 2. Apply the scheme globally so the button appears on the UI
    options.AddSecurityRequirement(new OpenApiSecurityRequirement
    {
        {
            new OpenApiSecurityScheme
            {
                Reference = new OpenApiReference { Type = ReferenceType.SecurityScheme, Id = "Bearer" }
            },
            new string[] {}
        }
    });
});


builder.Services.AddRateLimiter(options =>
{
    options.AddFixedWindowLimiter("api", limiter =>
    {
        limiter.PermitLimit = 100;
        limiter.Window = TimeSpan.FromMinutes(1);
        limiter.QueueLimit = 0;
    });
});


var app = builder.Build();

// Gateway secrets: this machine's earlier Data Protection keys go to the shared database store (before any request)
await ATOGRegistration.Infrastructure.Services.Payment.DataProtectionKeyImport.ImportAsync(app.Services, app.Configuration);

// Configure the HTTP request pipeline.
app.UseMiddleware<BlockLandingDocumentsMiddleware>();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseHttpsRedirection(); // Redirect HTTP requests to HTTPS.
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();
app.UseMiddleware<GlobalExceptionMiddleware>();

app.MapControllers().RequireRateLimiting("api"); // removed the redundant second MapControllers() call

// Seed permissions when the application finishes starting up
app.Lifetime.ApplicationStarted.Register(async () =>
{
    using var scope = app.Services.CreateScope();
    await SeedPermissions.InitializeAsync(scope.ServiceProvider);
    await WorkflowSeed.InitializeAsync(scope.ServiceProvider);
    await SeedMenuItems.InitializeAsync(scope.ServiceProvider);
});

app.Run();