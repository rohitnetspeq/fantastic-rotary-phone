using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ATOGRegistration.Workflow.Data;
using ATOGRegistration.Workflow.Interfaces;
using ATOGRegistration.Workflow.Interfaces.Adapters;
using ATOGRegistration.Workflow.Models.Dtos.Adapters;
using ATOGRegistration.Workflow.Models.Dtos.Directory;
using ATOGRegistration.Workflow.Models.Enums;
using ATOGRegistration.Workflow.Services.Directory;
using ATOGRegistration.Workflow.Tests.Infrastructure;
using System.Net;
using System.Text;
using System.Text.Json;
using static ATOGRegistration.Workflow.Tests.Infrastructure.TestWorkflows;

namespace ATOGRegistration.Workflow.Tests
{
    /// <summary>The built-in directories: the workflow's own tables (with sign-on sync) and the host's Identity tables.</summary>
    public class WorkflowDirectoryTests
    {
        private static readonly ZoneRef Block1 = new() { DistrictID = 10, BlockID = 1 };
        private static readonly AssignmentRule InspectorsInBlock = new() { Roles = new[] { "Inspectors" }, ZoneLevel = WfZoneLevel.Block };

        // ------------------------------------------------------------------ built-in tables

        [Fact]
        public async Task Administrators_add_roles_users_and_zones_and_steps_assign_by_them()
        {
            using var host = new WorkflowTestHost(configure: (services, _) => services.AddWorkflowLocalDirectory(_ => { }));

            using (var scope = host.Scope())
            {
                var admin = host.Get<IWorkflowDirectoryAdmin>(scope);
                var info = await admin.GetInfoAsync();
                Assert.Equal((WfDirectoryMode.Local, true, false), (info.Mode, info.CanEditLocal, info.SyncConfigured));

                Assert.True((await admin.SaveRoleAsync(new SaveDirectoryRoleRequest { Name = "Inspectors" })).Success);
                foreach (var id in new[] { "u1", "u2" })
                {
                    Assert.True((await admin.SaveUserAsync(new SaveDirectoryUserRequest { UserId = id, DisplayName = "User " + id })).Success);
                    Assert.True((await admin.SetUserRolesAsync(id, new SetUserRolesRequest { Roles = { "Inspectors" } })).Success);
                }
                // Only u1 works in block 1
                await AddZoneAsync(host, scope, "u1", WfZoneLevel.Block, 10, 1);
                var db = host.Get<WorkflowDbContext>(scope);
                db.utblWfUserJurisdictions.Add(new Models.Entities.utblWfUserJurisdiction { UserId = "u1" }); // mapped on Jurisdictions
                await db.SaveChangesAsync();
                Assert.Equal(Models.Dtos.WorkflowErrorCode.Validation, (await admin.SetUserRolesAsync("u1", new SetUserRolesRequest { Roles = { "Nope" } })).ErrorCode);

                var page = await admin.ListUsersAsync(new DirectoryUserQuery { Role = "Inspectors" });
                Assert.Equal(2, page.Data!.TotalCount);
                Assert.Equal(1, page.Data.Items.Single(u => u.UserId == "u1").JurisdictionCount);
            }

            using (var scope = host.Scope())
            {
                var directory = host.Get<IWorkflowDirectory>(scope);
                Assert.IsType<LocalWorkflowDirectory>(directory);
                Assert.True(await directory.CanActAsync("u1", InspectorsInBlock, Block1));
                Assert.False(await directory.CanActAsync("u2", InspectorsInBlock, Block1));
                Assert.Equal(new[] { "u1" }, (await directory.FindEligibleUsersAsync(InspectorsInBlock, Block1)).Select(u => u.UserId));

                // No permission keys in the built-in directory
                Assert.False(await directory.CanActAsync("u1", new AssignmentRule { PermissionKey = "Workflow.Task.Act" }, Block1));
            }

            // End to end: the pool task at Block Verification goes to u1 only
            host.Subjects.Add("app-1", Applicant, blockId: 1);
            var service = await host.PublishServiceAsync(ThreeLevelLicence);
            using (var scope = host.Scope())
                Assert.True((await host.Get<IWorkflowEngine>(scope).StartAsync(service, "app-1", WorkflowTestHost.Actor(Applicant))).Success);
            using (var scope = host.Scope())
            {
                var queries = host.Get<IWorkflowQueryService>(scope);
                Assert.NotNull((await queries.GetActionableTaskAsync("app-1", "u1")).Data);
                Assert.Null((await queries.GetActionableTaskAsync("app-1", "u2")).Data);
            }

            // A role a workflow uses cannot be deleted
            using (var scope = host.Scope())
            {
                var admin = host.Get<IWorkflowDirectoryAdmin>(scope);
                var role = (await admin.ListRolesAsync()).Data!.Single(r => r.Name == "Inspectors");
                Assert.Equal(Models.Dtos.WorkflowErrorCode.Validation, (await admin.DeleteRoleAsync(role.Id!.Value)).ErrorCode);
            }
        }

        // ------------------------------------------------------------------ sign-on sync

        [Fact]
        public async Task Sync_copies_roles_and_users_and_keeps_entries_added_here()
        {
            var sso = new FakeSsoServer();
            sso.Roles.AddRange(new[] { "Inspectors", "SWO" });
            sso.Users.Add(new FakeSsoServer.User("s1", "Sita Inspector", "Inspectors"));
            sso.Users.Add(new FakeSsoServer.User("s2", "Ram SWO", "SWO") { IsActive = false });
            // Local roles beside the server's are allowed only with AllowLocalEdits
            using var host = SsoHost(sso, allowLocalEdits: true);

            using (var scope = host.Scope())
            {
                var result = await host.Get<IWorkflowDirectorySync>(scope).SyncAllAsync("admin");
                Assert.True(result.Success, result.Message);
                Assert.Equal((2, 2, 0), (result.Data!.Roles, result.Data.Users, result.Data.RolesRemoved));
            }

            using (var scope = host.Scope())
            {
                var admin = host.Get<IWorkflowDirectoryAdmin>(scope);
                // Sign-on roles are read-only here; an administrator's own role and assignment are kept by later syncs
                var inspectors = (await admin.ListRolesAsync()).Data!.Single(r => r.Name == "Inspectors");
                Assert.Equal(WfDirectorySource.Sso, inspectors.Source);
                Assert.False((await admin.SaveRoleAsync(new SaveDirectoryRoleRequest { Id = inspectors.Id, Name = "Renamed" })).Success);
                Assert.True((await admin.SaveRoleAsync(new SaveDirectoryRoleRequest { Name = "Helpdesk" })).Success);
                Assert.True((await admin.SetUserRolesAsync("s1", new SetUserRolesRequest { Roles = { "Helpdesk" } })).Success);

                var directory = host.Get<IWorkflowDirectory>(scope);
                Assert.Equal(new[] { "Helpdesk", "Inspectors" }, (await directory.GetUserAccessAsync("s1")).Roles.OrderBy(r => r));
                // Blocked on the sign-on server: not eligible
                Assert.False(await directory.CanActAsync("s2", new AssignmentRule { Roles = new[] { "SWO" } }, new ZoneRef()));
            }

            // s1 loses their sign-on role: the sign-on assignment goes, the local one stays
            sso.Users.RemoveAll(u => u.UserId == "s1");
            using (var scope = host.Scope())
            {
                var result = await host.Get<IWorkflowDirectorySync>(scope).SyncAllAsync(null);
                Assert.True(result.Success, result.Message);
                Assert.Equal(1, result.Data!.RolesRemoved);
                Assert.Equal(new[] { "Helpdesk" }, (await host.Get<IWorkflowDirectory>(scope).GetUserAccessAsync("s1")).Roles);
            }

            // An empty answer is treated as a misconfiguration: nothing changes
            sso.Users.Clear();
            using (var scope = host.Scope())
            {
                var result = await host.Get<IWorkflowDirectorySync>(scope).SyncAllAsync(null);
                Assert.False(result.Success);
                Assert.Contains("returned no users", result.Message);
                Assert.Equal(new[] { "SWO" }, (await host.Get<IWorkflowDirectory>(scope).GetUserAccessAsync("s2")).Roles);
                Assert.False((await host.Get<IWorkflowDirectoryAdmin>(scope).GetInfoAsync()).LastSync!.Success);
            }
        }

        [Fact]
        public async Task Sign_in_adds_the_user_and_refreshes_their_roles()
        {
            var sso = new FakeSsoServer();
            sso.Users.Add(new FakeSsoServer.User("s9", "New Officer", "Verifier"));
            using var host = SsoHost(sso);

            using (var scope = host.Scope())
                await host.Get<IWorkflowDirectorySync>(scope).SignInAsync(new DirectorySignIn { UserId = "s9", DisplayName = "From token", Email = "s9@example.org" });

            using (var scope = host.Scope())
            {
                var user = (await host.Get<IWorkflowDirectoryAdmin>(scope).GetUserAsync("s9")).Data!;
                Assert.Equal(("New Officer", WfDirectorySource.Sso), (user.DisplayName, user.Source));
                Assert.NotNull(user.LastSignInOn);
                Assert.Equal(new[] { "Verifier" }, user.Roles.Select(r => r.Name));
                Assert.Contains(await host.Get<IWorkflowDirectory>(scope).GetRolesAsync(), r => r.Value == "Verifier");
            }

            // The server stops answering: sign-in still works with what is known
            sso.Down = true;
            using (var scope = host.Scope())
                await host.Get<IWorkflowDirectorySync>(scope).SignInAsync(new DirectorySignIn { UserId = "s9" });
            using (var scope = host.Scope())
                Assert.Equal(new[] { "Verifier" }, (await host.Get<IWorkflowDirectory>(scope).GetUserAccessAsync("s9")).Roles);
        }

        /// <param name="allowLocalEdits">Workflow:Directory:Sso:AllowLocalEdits: roles and assignments of this ATOGRegistration's own
        /// beside the sign-on server's (off by default: the server owns them all).</param>
        private static WorkflowTestHost SsoHost(FakeSsoServer sso, string clientId = "sdmis", string auth = "ClientCredentials", bool allowLocalEdits = false) => new(configure: (services, _) =>
        {
            services.AddWorkflowLocalDirectory(o =>
            {
                o.Authority = "https://sso.test";
                o.ClientId = clientId;
                o.ClientSecret = "secret";
                o.Auth = auth;
                o.PageSize = 10;
                o.AllowLocalEdits = allowLocalEdits;
            });
            services.AddHttpClient<SsoDirectoryClient>().ConfigurePrimaryHttpMessageHandler(() => sso);
        });

        // ------------------------------------------------------------------ host Identity tables

        [Fact]
        public async Task Identity_directory_reads_the_hosts_users_and_roles()
        {
            SqliteConnection? database = null;
            using var host = new WorkflowTestHost(configure: (services, connection) =>
            {
                database = connection;
                services.AddWorkflowIdentityDirectory(o => o.UseSqlite(connection), o =>
                {
                    o.Schema = string.Empty;
                    o.DisplayNameColumn = "ProfileName";
                    o.IsActiveColumn = "IsActive";
                    o.RespectLockout = false;
                });
            });
            // After the workflow tables exist (EnsureCreated skips a database that already has tables)
            CreateIdentityTables(database!);

            using (var scope = host.Scope())
            {
                var admin = host.Get<IWorkflowDirectoryAdmin>(scope);
                var info = await admin.GetInfoAsync();
                Assert.Equal((WfDirectoryMode.Identity, false, true), (info.Mode, info.CanEditLocal, info.CanBrowse));
                await AddZoneAsync(host, scope, "i1", WfZoneLevel.Block, null, 1);
                Assert.False((await admin.SaveRoleAsync(new SaveDirectoryRoleRequest { Name = "x" })).Success);
            }

            using (var scope = host.Scope())
            {
                var directory = host.Get<IWorkflowDirectory>(scope);
                Assert.IsType<IdentityWorkflowDirectory>(directory);
                Assert.Equal(new[] { "Inspectors", "SWO" }, (await directory.GetRolesAsync()).Select(r => r.Value));

                // i2 is an inactive inspector, i3 has no zone
                var eligible = await directory.FindEligibleUsersAsync(InspectorsInBlock, Block1);
                Assert.Equal(new[] { ("i1", "Inspector One") }, eligible.Select(u => (u.UserId, u.DisplayName)));
                Assert.Equal(new[] { "i1", "i3" }, (await directory.FindEligibleUsersAsync(new AssignmentRule { Roles = new[] { "Inspectors" } }, new ZoneRef())).Select(u => u.UserId).OrderBy(i => i));
                Assert.Equal("Inspector One", (await directory.GetUserAsync("i1"))!.DisplayName);
            }
        }

        /// <summary>A zone kept before the jurisdiction mappings: the built-in directories still honour it.</summary>
        private static async Task AddZoneAsync(WorkflowTestHost host, IServiceScope scope, string userId, WfZoneLevel level, long? districtId, long? blockId)
        {
            var db = host.Get<WorkflowDbContext>(scope);
            db.utblWfUserZones.Add(new Models.Entities.utblWfUserZone { UserId = userId, ZoneLevel = level, DistrictID = districtId, BlockID = blockId });
            await db.SaveChangesAsync();
        }

        private static void CreateIdentityTables(SqliteConnection connection)
        {
            using var command = connection.CreateCommand();
            command.CommandText = """
                CREATE TABLE AspNetUsers (Id TEXT PRIMARY KEY, UserName TEXT, Email TEXT, PhoneNumber TEXT, ProfileName TEXT, IsActive INTEGER, LockoutEnd TEXT);
                CREATE TABLE AspNetRoles (Id TEXT PRIMARY KEY, Name TEXT);
                CREATE TABLE AspNetUserRoles (UserId TEXT, RoleId TEXT, PRIMARY KEY (UserId, RoleId));
                INSERT INTO AspNetUsers VALUES ('i1', 'insp1', 'i1@example.org', NULL, 'Inspector One', 1, NULL);
                INSERT INTO AspNetUsers VALUES ('i2', 'insp2', NULL, NULL, 'Inspector Two', 0, NULL);
                INSERT INTO AspNetUsers VALUES ('i3', 'insp3', NULL, NULL, NULL, 1, NULL);
                INSERT INTO AspNetRoles VALUES ('r1', 'Inspectors');
                INSERT INTO AspNetRoles VALUES ('r2', 'SWO');
                INSERT INTO AspNetUserRoles VALUES ('i1', 'r1');
                INSERT INTO AspNetUserRoles VALUES ('i2', 'r1');
                INSERT INTO AspNetUserRoles VALUES ('i3', 'r1');
                """;
            command.ExecuteNonQuery();
        }

        [Fact]
        public async Task Directory_calls_reuse_a_client_credentials_token_and_renew_it_when_refused()
        {
            // Its own client id, so no other test's cached token is reused
            var sso = new FakeSsoServer("token-test");
            sso.Roles.Add("Verifier");
            sso.Users.Add(new FakeSsoServer.User("t1", "Token User", "Verifier"));
            using var host = SsoHost(sso, "token-test");

            using (var scope = host.Scope())
                Assert.True((await host.Get<IWorkflowDirectorySync>(scope).SyncAllAsync(null)).Success);
            Assert.Equal(1, sso.TokensIssued);
            Assert.Contains("sso.directory", sso.LastScope);

            // The server stops accepting the token: one new token, and the call succeeds
            sso.RevokeTokens();
            using (var scope = host.Scope())
                Assert.True((await host.Get<IWorkflowDirectorySync>(scope).SyncAllAsync(null)).Success);
            Assert.Equal(2, sso.TokensIssued);

            // Basic: the client id and secret on every call, no token
            var basic = new FakeSsoServer("basic-test") { AcceptBasic = true };
            basic.Users.Add(new FakeSsoServer.User("b1", "Basic User", "Verifier"));
            using var basicHost = SsoHost(basic, "basic-test", auth: "Basic");
            using (var scope = basicHost.Scope())
                Assert.True((await basicHost.Get<IWorkflowDirectorySync>(scope).SyncAllAsync(null)).Success);
            Assert.Equal(0, basic.TokensIssued);
        }

        /// <summary>
        /// The sign-on server (Sikkim GO): a client_credentials token from /connect/token (client id and secret as HTTP
        /// Basic), then the directory API with that Bearer token, answering from in-memory lists.
        /// </summary>
        private sealed class FakeSsoServer : HttpMessageHandler
        {
            public sealed record User(string UserId, string FullName, params string[] Roles)
            {
                public bool IsActive { get; init; } = true;
            }

            private readonly string _clientId;
            private int _generation;

            public FakeSsoServer(string clientId = "sdmis") => _clientId = clientId;

            public List<string> Roles { get; } = new();
            public List<User> Users { get; } = new();
            public bool Down { get; set; }

            /// <summary>Directory calls with HTTP Basic instead of a token (the server's legacy mode).</summary>
            public bool AcceptBasic { get; set; }
            public int TokensIssued { get; private set; }
            public string? LastScope { get; private set; }

            public void RevokeTokens() => _generation++;

            private string ValidToken => $"token-{_clientId}-{_generation}";

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                if (Down)
                    throw new HttpRequestException("Connection refused");

                var path = request.RequestUri!.AbsolutePath;
                var basic = Convert.ToBase64String(Encoding.UTF8.GetBytes(_clientId + ":secret"));
                var isBasic = request.Headers.Authorization?.Scheme == "Basic" && request.Headers.Authorization.Parameter == basic;

                if (path == "/connect/token")
                {
                    if (!isBasic)
                        return new HttpResponseMessage(HttpStatusCode.BadRequest) { Content = new StringContent("{\"error\":\"invalid_client\"}") };
                    var form = System.Web.HttpUtility.ParseQueryString(await request.Content!.ReadAsStringAsync(cancellationToken));
                    if (form["grant_type"] != "client_credentials")
                        return new HttpResponseMessage(HttpStatusCode.BadRequest) { Content = new StringContent("{\"error\":\"unsupported_grant_type\"}") };
                    TokensIssued++;
                    LastScope = form["scope"];
                    return await Json(new { access_token = ValidToken, expires_in = 3600, token_type = "Bearer" });
                }

                var bearer = request.Headers.Authorization?.Scheme == "Bearer" && request.Headers.Authorization.Parameter == ValidToken;
                if (!bearer && !(AcceptBasic && isBasic))
                    return new HttpResponseMessage(HttpStatusCode.Unauthorized);

                return await DirectoryAsync(request, path);
            }

            private Task<HttpResponseMessage> DirectoryAsync(HttpRequestMessage request, string path)
            {

                if (path == "/api/v1/directory/roles")
                    return Envelope(Roles.Select(r => new { roleId = "id-" + r, name = r, isActive = true }));

                if (path == "/api/v1/directory/users")
                {
                    var query = System.Web.HttpUtility.ParseQueryString(request.RequestUri!.Query);
                    var page = int.Parse(query["page"]!);
                    var size = int.Parse(query["pageSize"]!);
                    return Envelope(new
                    {
                        items = Users.Skip((page - 1) * size).Take(size).Select(ToJson),
                        page,
                        pageSize = size,
                        totalCount = Users.Count
                    });
                }

                if (path.StartsWith("/api/v1/directory/users/"))
                {
                    var user = Users.FirstOrDefault(u => u.UserId == Uri.UnescapeDataString(path["/api/v1/directory/users/".Length..]));
                    return user == null ? Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound)) : Envelope(ToJson(user));
                }

                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
            }

            private static object ToJson(User u) => new { userId = u.UserId, fullName = u.FullName, isActive = u.IsActive, roles = u.Roles };

            private static Task<HttpResponseMessage> Envelope(object data) =>
                Json(new { success = true, data, error = (object?)null, meta = new { correlationId = "test" } });

            private static Task<HttpResponseMessage> Json(object body) =>
                Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json")
                });
        }
    }
}
