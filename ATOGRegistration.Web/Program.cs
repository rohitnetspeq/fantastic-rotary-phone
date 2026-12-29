using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.StaticFiles;
using ATOGRegistration.DynamicDashboard.UI.Extensions;
using ATOGRegistration.Http.Abstractions;
using ATOGRegistration.Web.Configuration;
using ATOGRegistration.Web.Middleware;
using ATOGRegistration.Web.Services;
using ATOGRegistration.Web.Services.CMS;
using ATOGRegistration.Web.Services.Menu;
using ATOGRegistration.Web.Services.Permission;
using Rotativa.AspNetCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services.Configure<GovernmentPortalTheme>(
    builder.Configuration.GetSection(GovernmentPortalTheme.SectionName));

builder.Services.AddControllersWithViews();
builder.Services.AddHttpContextAccessor();

builder.Services.AddMemoryCache();
builder.Services.AddScoped<IUserPermissions, UserPermissions>();
builder.Services.AddScoped<IMenuProvider,MenuProvider>();
builder.Services.AddScoped<WebsitePolicyClient>();
builder.Services.AddScoped<LandingSectionClient>();
builder.Services.AddScoped<ATOGRegistration.Web.Services.Branding.IBrandingProvider, ATOGRegistration.Web.Services.Branding.BrandingProvider>();

builder.Services.AddHttpClient<IHttpService, HttpService>(client =>
{
    client.BaseAddress = new Uri(builder.Configuration["ApiBaseUrl"] ?? "https://localhost:7001/");
});
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.LoginPath = "/Account/signin/sso";
        // This site's own idle timeout (Sso:SessionIdleMinutes, default 30), sliding; Sikkim GO's tokens are renewed meanwhile
        options.ExpireTimeSpan = TimeSpan.FromMinutes(Math.Max(5, builder.Configuration.GetValue<int?>("Sso:SessionIdleMinutes") ?? 30));
        options.SlidingExpiration = true;
        options.Cookie.Name = "authcookie";

        options.Events.OnRedirectToAccessDenied = context =>
        {
            context.Response.Redirect("/Home/AccessDenied");
            return Task.CompletedTask;
        };

        options.Events.OnRedirectToLogin = context =>
        {
            context.Response.Redirect("/Account/signin/sso");
            return Task.CompletedTask;
        };
    })
    // Sign-in with the single sign-on (Sikkim GO, section "Sso"): OpenID Connect; its access token is sent to the API
    .AddSsoSignIn(builder.Services, builder.Configuration);


builder.Services.AddScoped<IWorkflowActionDialog, WorkflowActionDialog>();
builder.Services.AddScoped<ATOGRegistration.Web.Services.PrintedForms.IPrintedFormBuilder, ATOGRegistration.Web.Services.PrintedForms.PrintedFormBuilder>();
// Your own code tells the workflow and payments what it did (docs/custom_code.md); server-to-server calls carry Integrations:Key
builder.Services.AddHttpClient(WorkflowTrigger.HttpClientName, client =>
{
    client.BaseAddress = new Uri(builder.Configuration["ApiBaseUrl"] ?? "https://localhost:7001/");
    client.Timeout = TimeSpan.FromSeconds(30);
});
builder.Services.AddScoped<IWorkflowTrigger, WorkflowTrigger>();

builder.Services.AddMemoryCache();

// Dynamic Dashboard
builder.Services.AddDynamicDashboardUi(builder.Configuration);


var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
}

app.UseStaticFiles(new StaticFileOptions
{
    ContentTypeProvider = new FileExtensionContentTypeProvider
    {
        Mappings = { [".mjs"] = "application/javascript" }
    }
});
// Licence / certificate PDFs (CertificatesController): wkhtmltopdf.exe goes in wwwroot/Rotativa (see docs/licensing_module.md)
//app.UseRotativa();

app.UseRouting();
app.UseAuthentication();
app.UseAuthorization();

//app.MapControllerRoute(
//    name: "dashboard",
//    pattern: "",
//    defaults: new
//    {
//        area = "Dashboard",
//        controller = "Dashboard",
//        action = "Index"
//    });

app.MapControllerRoute(
    name: "areas",
    pattern: "{area:exists}/{controller=Admin}/{action=Index}/{id?}");

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}");

app.UseMiddleware<AuthorizationExceptionMiddleware>();

app.Run();