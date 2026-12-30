using System.Net;
using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ATOGRegistration.Api.Controllers.CMS;
using ATOGRegistration.Application.Helpers;
using ATOGRegistration.CMS.Interfaces;
using ATOGRegistration.CMS.Models;
using ATOGRegistration.Infrastructure.Permissions;

namespace ATOGRegistration.Infrastructure.Tests
{
    public class LandingSectionsAuthorizationTests
    {
        [Fact]
        public async Task Published_read_is_public_and_drafts_require_super_admin_through_permission_convention()
        {
            var builder = WebApplication.CreateBuilder(new WebApplicationOptions { ApplicationName = typeof(LandingSectionsController).Assembly.FullName });
            builder.WebHost.UseUrls("http://127.0.0.1:0");
            var registry = new EndpointPolicyRegistry();
            builder.Services.AddControllers(options => options.Conventions.Add(new DynamicPermissionConvention(registry, builder.Configuration)));
            builder.Services.AddSingleton<ILandingSectionService, StubSections>();
            builder.Services.AddAuthentication("Test").AddScheme<AuthenticationSchemeOptions, TestAuthenticationHandler>("Test", _ => { });
            builder.Services.AddAuthorization();
            builder.Services.AddSingleton<IAuthorizationPolicyProvider, DynamicPermissionPolicyProvider>();
            builder.Services.AddSingleton<IAuthorizationHandler>(new PermissionHandler(null!));
            await using var app = builder.Build();
            app.UseAuthentication();
            app.UseAuthorization();
            app.MapControllers();
            await app.StartAsync();
            try
            {
                var address = Assert.Single(app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses);
                using var client = new HttpClient { BaseAddress = new Uri(address) };
                Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("api/landing-sections/published")).StatusCode);
                Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("api/landing-sections")).StatusCode);
                client.DefaultRequestHeaders.Add("X-Test-Role", "Citizen");
                Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("api/landing-sections")).StatusCode);
                client.DefaultRequestHeaders.Remove("X-Test-Role");
                client.DefaultRequestHeaders.Add("X-Test-Role", AppRoles.SuperAdmin);
                Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("api/landing-sections")).StatusCode);
            }
            finally { await app.StopAsync(); }
        }

        private sealed class TestAuthenticationHandler : AuthenticationHandler<AuthenticationSchemeOptions>
        {
            public TestAuthenticationHandler(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
                : base(options, logger, encoder) { }

            protected override Task<AuthenticateResult> HandleAuthenticateAsync()
            {
                var role = Request.Headers["X-Test-Role"].ToString();
                if (string.IsNullOrEmpty(role)) return Task.FromResult(AuthenticateResult.NoResult());
                var identity = new ClaimsIdentity(new[] { new Claim(ClaimTypes.Role, role) }, Scheme.Name);
                return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), Scheme.Name)));
            }
        }

        private sealed class StubSections : ILandingSectionService
        {
            public Task<IReadOnlyList<PublishedLandingSectionDto>> GetPublishedAsync(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<PublishedLandingSectionDto>>(Array.Empty<PublishedLandingSectionDto>());
            public Task<IReadOnlyList<LandingSectionDto>> GetAllAsync(string actor, CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<LandingSectionDto>>(Array.Empty<LandingSectionDto>());
            public Task<LandingSectionDto?> GetDraftAsync(string key, CancellationToken cancellationToken) => throw new NotSupportedException();
            public Task<LandingSectionDto> CreateAsync(SaveLandingSectionRequest request, string actor, CancellationToken cancellationToken) => throw new NotSupportedException();
            public Task<LandingSectionDto> SaveAsync(string key, SaveLandingSectionRequest request, string actor, CancellationToken cancellationToken) => throw new NotSupportedException();
            public Task PublishAsync(string key, string version, string actor, CancellationToken cancellationToken) => throw new NotSupportedException();
            public Task DeleteAsync(string key, string version, CancellationToken cancellationToken) => throw new NotSupportedException();
        }
    }
}
