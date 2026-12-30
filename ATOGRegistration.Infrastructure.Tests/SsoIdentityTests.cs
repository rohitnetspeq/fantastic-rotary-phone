using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using ATOGRegistration.Application.Helpers;
using ATOGRegistration.Domain.Entities;
using ATOGRegistration.Infrastructure.Data;
using ATOGRegistration.Infrastructure.Services;
using ATOGRegistration.Workflow.Data;
using ATOGRegistration.Workflow.Models.Entities;
using System.Security.Claims;

namespace ATOGRegistration.Infrastructure.Tests
{
    /// <summary>
    /// The API's identity of a Sikkim GO token: the token's claims kept, profile from the user info, sub as the user id,
    /// and only this application's roles among Sikkim GO's (which span every application). No local account is involved.
    /// </summary>
    public class SsoIdentityTests
    {
        private static readonly Claim[] CitizenToken =
        {
            new("sub", "c-123"), new("client_id", "ATOGRegistration-services"), new("scope", "sharedaccessapi"),
            new("sid", "s-9"), new("iss", "https://sso.example.org")
        };

        private static Dictionary<string, string[]> UserInfo(params string[] roles) => new()
        {
            ["sub"] = new[] { "c-123" },
            ["name"] = new[] { "Asha Rai" },
            ["preferred_username"] = new[] { "asha" },
            ["email"] = new[] { "asha@example.org" },
            ["phone_number"] = new[] { "9800000000" },
            ["role"] = roles
        };

        [Fact]
        public void Citizen_without_local_account_gets_sso_identity_and_role()
        {
            var options = new SsoOptions { ClaimRoles = { "Citizen", "VLE" } };
            var identity = SsoPrincipal.Build(CitizenToken, UserInfo("Citizen", "Other App Admin"), r => options.AcceptsRole(r));
            var user = new ClaimsPrincipal(identity);

            Assert.Equal("c-123", SsoClaims.UserId(user));
            Assert.Equal("c-123", user.FindFirstValue(ClaimTypes.NameIdentifier));
            Assert.Equal("Asha Rai", user.Identity!.Name);
            Assert.Equal("asha@example.org", user.FindFirstValue("email"));
            Assert.Equal("9800000000", user.FindFirstValue("phone_number"));
            Assert.Equal("s-9", user.FindFirstValue("sid"));
            Assert.Equal("https://sso.example.org", user.FindFirstValue("iss"));
            Assert.True(user.IsInRole("Citizen"));
            Assert.False(user.IsInRole("Other App Admin"));
            Assert.Equal(new[] { "Citizen" }, UserRoleClaims.GetRoles(user));
        }

        [Fact]
        public void Vle_role_is_accepted()
        {
            var options = new SsoOptions { ClaimRoles = { "Citizen", "VLE" } };
            var user = new ClaimsPrincipal(SsoPrincipal.Build(CitizenToken, UserInfo("VLE"), r => options.AcceptsRole(r)));
            Assert.True(user.IsInRole("VLE"));
        }

        [Fact]
        public void Staff_roles_come_from_the_directory_filter_whatever_their_names()
        {
            var options = new SsoOptions { ClaimRoles = { "Citizen" }, DirectoryRoles = true };
            var directory = new[] { "ATOGRegistration DC", "Range Officer (RO)", "Super Admin" };
            var user = new ClaimsPrincipal(SsoPrincipal.Build(CitizenToken,
                UserInfo("ATOGRegistration DC", "Range Officer (RO)", "Super Admin", "TPS Super Admin"), r => options.AcceptsRole(r, directory)));

            Assert.Equal(new[] { "ATOGRegistration DC", "Range Officer (RO)", "Super Admin" }, UserRoleClaims.GetRoles(user).OrderBy(r => r));
        }

        [Fact]
        public void Without_a_filter_every_sso_role_is_kept_once()
        {
            var options = new SsoOptions();
            var token = CitizenToken.Append(new Claim("role", "Citizen")).ToArray();
            var user = new ClaimsPrincipal(SsoPrincipal.Build(token, UserInfo("Citizen", "Department Head"), r => options.AcceptsRole(r)));

            Assert.Equal(new[] { "Citizen", "Department Head" }, UserRoleClaims.GetRoles(user).OrderBy(r => r));
            Assert.Equal(2, user.FindAll("role").Count());
        }

        [Fact]
        public void Token_claims_win_over_user_info_and_name_falls_back()
        {
            var options = new SsoOptions();
            var token = new[] { new Claim("sub", "x-1"), new Claim("email", "token@example.org") };
            var info = new Dictionary<string, string[]> { ["email"] = new[] { "info@example.org" }, ["preferred_username"] = new[] { "xuser" } };
            var user = new ClaimsPrincipal(SsoPrincipal.Build(token, info, r => options.AcceptsRole(r)));

            Assert.Equal("token@example.org", user.FindFirstValue("email"));
            Assert.Single(user.FindAll("email"));
            Assert.Equal("xuser", user.Identity!.Name);
        }

        [Fact]
        public void No_user_info_keeps_the_token_identity()
        {
            var options = new SsoOptions { ClaimRoles = { "Citizen" } };
            var user = new ClaimsPrincipal(SsoPrincipal.Build(CitizenToken, null, r => options.AcceptsRole(r)));

            Assert.Equal("c-123", SsoClaims.UserId(user));
            Assert.Equal("c-123", user.Identity!.Name);
            Assert.Empty(UserRoleClaims.GetRoles(user));
        }

        [Fact]
        public async Task Profiles_come_from_the_signed_in_claims_then_saved_profiles_then_the_directory()
        {
            var db = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
            var directory = new WorkflowDbContext(new DbContextOptionsBuilder<WorkflowDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
            db.utblUserProfiles.Add(new utblUserProfile { UserId = "citizen-2", Name = "Saved Citizen", PhoneNumber = "9811111111" });
            db.SaveChanges();
            directory.utblWfUsers.Add(new utblWfUser { Id = "officer-1", DisplayName = "Range Officer", Mobile = "9822222222" });
            directory.SaveChanges();

            var options = new SsoOptions();
            var me = new ClaimsPrincipal(SsoPrincipal.Build(CitizenToken, UserInfo("Citizen"), r => options.AcceptsRole(r)));
            var profiles = new UserProfiles(new HttpContextAccessor { HttpContext = new DefaultHttpContext { User = me } }, db, directory);

            var found = await profiles.GetManyAsync(new[] { "c-123", "citizen-2", "officer-1", "nobody" });

            Assert.Equal(("Asha Rai", "9800000000"), (found["c-123"].Name, found["c-123"].Phone));
            Assert.Equal(("Saved Citizen", "9811111111"), (found["citizen-2"].Name, found["citizen-2"].Phone));
            Assert.Equal(("Range Officer", "9822222222"), (found["officer-1"].Name, found["officer-1"].Phone));
            Assert.False(found.ContainsKey("nobody"));

            // The workflow's notifications reach a citizen through the same saved profile
            var contact = await new ATOGRegistration.Infrastructure.Services.Workflow.WorkflowContacts(profiles).GetAsync("citizen-2");
            Assert.Equal(("citizen-2", "Saved Citizen", (string?)null), (contact!.UserId, contact.DisplayName, contact.Phone));
        }

        [Fact]
        public void Configured_super_admin_role_needs_no_directory_and_becomes_the_built_in_super_admin()
        {
            var options = new SsoOptions { ClaimRoles = { "Citizen", "VLE" }, DirectoryRoles = true, SuperAdminRoles = { "ATOGRegistration Super Administrator" } };
            var directory = Array.Empty<string>();
            var user = new ClaimsPrincipal(SsoPrincipal.Build(CitizenToken, UserInfo("ATOGRegistration Super Administrator"),
                r => options.AcceptsRole(r, directory), options.IsSuperAdminRole));

            Assert.True(user.IsInRole("ATOGRegistration Super Administrator"));
            Assert.True(user.IsInRole(AppRoles.SuperAdmin));
            Assert.Equal(2, user.FindAll("role").Count());
        }

        [Fact]
        public void A_role_named_like_the_built_in_super_admin_is_not_it_when_another_name_is_configured()
        {
            var options = new SsoOptions { ClaimRoles = { "Citizen", "VLE" }, DirectoryRoles = true, SuperAdminRoles = { "ATOGRegistration Super Administrator" } };
            var directory = new[] { AppRoles.SuperAdmin };
            var user = new ClaimsPrincipal(SsoPrincipal.Build(CitizenToken, UserInfo(AppRoles.SuperAdmin),
                r => options.AcceptsRole(r, directory), options.IsSuperAdminRole));

            Assert.False(user.IsInRole(AppRoles.SuperAdmin));
        }

        [Fact]
        public void Public_roles_are_accepted_without_the_directory()
        {
            var options = new SsoOptions { ClaimRoles = { "Citizen", "VLE" }, DirectoryRoles = true };
            var user = new ClaimsPrincipal(SsoPrincipal.Build(CitizenToken, UserInfo("Citizen", "VLE", "Unknown Role"),
                r => options.AcceptsRole(r, Array.Empty<string>()), options.IsSuperAdminRole));

            Assert.Equal(new[] { "Citizen", "VLE" }, UserRoleClaims.GetRoles(user).OrderBy(r => r));
            Assert.True(options.IsPublicRole("citizen"));
            Assert.False(user.IsInRole(AppRoles.SuperAdmin));
        }
    }
}
