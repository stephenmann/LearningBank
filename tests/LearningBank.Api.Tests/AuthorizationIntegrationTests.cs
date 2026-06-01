using System.Net;
using System.Net.Http.Json;
using System.Reflection;
using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Text.Json;
using FluentAssertions;
using LearningBank.Api.Auth;
using LearningBank.Domain.Entities;
using LearningBank.Infrastructure.Data;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.EntityFrameworkCore;

namespace LearningBank.Api.Tests;

public sealed class AuthorizationIntegrationTests
{
    private static readonly Guid AdminUserId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid ParentOnlyUserId = Guid.Parse("22222222-2222-2222-2222-222222222222");

    [Fact]
    public async Task AdminEndpoint_RequiresAuthentication()
    {
        await using var factory = new TestApiFactory();
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/api/v1/admin/health");

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task AdminEndpoint_RejectsNonPlatformAdmin()
    {
        await using var factory = new TestApiFactory();
        using var client = factory.CreateAuthenticatedClient(TestPrincipalType.ParentOnly);

        var response = await client.GetAsync("/api/v1/admin/health");

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task PlatformAdminWithParentBaseRole_CanAccessParentAndAdminEndpoints()
    {
        await using var factory = new TestApiFactory();
        using var client = factory.CreateAuthenticatedClient(TestPrincipalType.AdminParent);

        var parentEndpoint = await client.GetAsync("/api/v1/children");
        var adminEndpoint = await client.GetAsync("/api/v1/admin/health");

        parentEndpoint.StatusCode.Should().Be(HttpStatusCode.OK);
        adminEndpoint.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task GetAdminUsers_ReturnsGroupedAndStandaloneUsers()
    {
        await using var factory = new TestApiFactory();
        await factory.SeedAsync(db =>
        {
            var parentA = User.Create("ext-parent-a", "Microsoft", "a.parent@example.com", "Alpha Parent", UserRole.Parent);
            var parentB = User.Create("ext-parent-b", "Microsoft", "b.parent@example.com", "Beta Parent", UserRole.Parent);
            var child = User.Create("ext-child-1", "Microsoft", "child.one@example.com", "Child One", UserRole.Child);
            var standalone = User.Create("ext-child-2", "Microsoft", "child.two@example.com", "Child Two", UserRole.Child);

            db.Users.AddRange(parentA, parentB, child, standalone);
            db.ChildLinks.AddRange(
                ChildLink.Create(parentA.Id, child.Id),
                ChildLink.Create(parentB.Id, child.Id));

            return Task.CompletedTask;
        });

        using var client = factory.CreateAuthenticatedClient(TestPrincipalType.AdminParent);
        var response = await client.GetAsync("/api/v1/admin/users");

        response.StatusCode.Should().Be(HttpStatusCode.OK);

        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = json.RootElement;
        root.GetProperty("groups").GetArrayLength().Should().Be(1);
        root.GetProperty("standaloneUsers").EnumerateArray()
            .Any(u => u.GetProperty("email").GetString() == "child.two@example.com")
            .Should().BeTrue();

        var group = root.GetProperty("groups")[0];
        group.GetProperty("children").EnumerateArray()
            .Any(c => c.GetProperty("email").GetString() == "child.one@example.com")
            .Should().BeTrue();
        group.GetProperty("linkedParents").GetArrayLength().Should().Be(1);
    }

    [Fact]
    public async Task GetAdminUsers_QueryIncludesLinkedRecords()
    {
        await using var factory = new TestApiFactory();
        await factory.SeedAsync(db =>
        {
            var parent = User.Create("ext-query-parent", "Microsoft", "parent@example.com", "Parent", UserRole.Parent);
            var child = User.Create("ext-child", "Microsoft", "needle.child@example.com", "Needle Child", UserRole.Child);
            db.Users.AddRange(parent, child);
            db.ChildLinks.Add(ChildLink.Create(parent.Id, child.Id));
            return Task.CompletedTask;
        });

        using var client = factory.CreateAuthenticatedClient(TestPrincipalType.AdminParent);
        var response = await client.GetAsync("/api/v1/admin/users?q=needle.child@example.com");

        response.StatusCode.Should().Be(HttpStatusCode.OK);

        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var group = json.RootElement.GetProperty("groups")[0];
        group.GetProperty("primaryParent").GetProperty("email").GetString().Should().Be("parent@example.com");
    }

    [Fact]
    public async Task UpdateAdminUser_TogglesActivation_WhenUserExists()
    {
        await using var factory = new TestApiFactory();
        var targetId = Guid.NewGuid();
        await factory.SeedAsync(db =>
        {
            var target = User.Create("ext-target", "Microsoft", "target@example.com", "Target User", UserRole.Parent);
            target.Deactivate();
            typeof(User).GetProperty(nameof(User.Id))!.SetValue(target, targetId);
            db.Users.Add(target);
            return Task.CompletedTask;
        });

        using var client = factory.CreateAuthenticatedClient(TestPrincipalType.AdminParent);
        var response = await client.PatchAsJsonAsync($"/api/v1/admin/users/{targetId}", new { isActive = true });

        response.StatusCode.Should().Be(HttpStatusCode.OK);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LearningBankDbContext>();
        var updated = await db.Users.FindAsync(targetId);
        updated.Should().NotBeNull();
        updated!.IsActive.Should().BeTrue();
    }

    [Fact]
    public async Task UpdateAdminUser_ReturnsNotFound_WhenMissing()
    {
        await using var factory = new TestApiFactory();
        using var client = factory.CreateAuthenticatedClient(TestPrincipalType.AdminParent);

        var response = await client.PatchAsJsonAsync($"/api/v1/admin/users/{Guid.NewGuid()}", new { isActive = false });

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task UpdateAdminUser_Deactivates_WhenUserExists()
    {
        await using var factory = new TestApiFactory();
        var targetId = Guid.NewGuid();
        await factory.SeedAsync(db =>
        {
            var target = User.Create("ext-target-deactivate", "Microsoft", "target.deactivate@example.com", "Target Deactivate", UserRole.Parent);
            typeof(User).GetProperty(nameof(User.Id))!.SetValue(target, targetId);
            db.Users.Add(target);
            return Task.CompletedTask;
        });

        using var client = factory.CreateAuthenticatedClient(TestPrincipalType.AdminParent);
        var response = await client.PatchAsJsonAsync($"/api/v1/admin/users/{targetId}", new { isActive = false });

        response.StatusCode.Should().Be(HttpStatusCode.OK);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LearningBankDbContext>();
        var updated = await db.Users.FindAsync(targetId);
        updated.Should().NotBeNull();
        updated!.IsActive.Should().BeFalse();
    }

    [Fact]
    public async Task DeleteAdminUser_ReturnsConflict_WhenDeletionDisabled()
    {
        await using var factory = new TestApiFactory();
        var targetId = Guid.NewGuid();
        await factory.SeedAsync(db =>
        {
            db.Users.Add(User.Create("ext-target", "Microsoft", "delete.disabled@example.com", "Delete Disabled", UserRole.Parent));
            return Task.CompletedTask;
        });

        using var client = factory.CreateAuthenticatedClient(TestPrincipalType.AdminParent);
        var response = await client.DeleteAsync($"/api/v1/admin/users/{targetId}");

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task DeleteAdminUser_ReturnsConflict_WhenDeletingSelf()
    {
        await using var factory = new TestApiFactory();
        using var client = factory.CreateAuthenticatedClient(TestPrincipalType.AdminParent);

        var enableDeletion = await client.PutAsJsonAsync("/api/v1/admin/settings", new
        {
            maintenanceBannerEnabled = false,
            maintenanceBannerMessage = "",
            allowParentCoAdmins = true,
            allowUserDeletion = true,
        });
        enableDeletion.StatusCode.Should().Be(HttpStatusCode.OK);

        var response = await client.DeleteAsync($"/api/v1/admin/users/{AdminUserId}");

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task DeleteAdminUser_ReturnsNotFound_WhenMissingAndDeletionEnabled()
    {
        await using var factory = new TestApiFactory();
        using var client = factory.CreateAuthenticatedClient(TestPrincipalType.AdminParent);

        await client.PutAsJsonAsync("/api/v1/admin/settings", new
        {
            maintenanceBannerEnabled = false,
            maintenanceBannerMessage = "",
            allowParentCoAdmins = true,
            allowUserDeletion = true,
        });

        var response = await client.DeleteAsync($"/api/v1/admin/users/{Guid.NewGuid()}");

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task DeleteAdminUser_RemovesUserAndOutgoingLinks_WhenEnabled()
    {
        await using var factory = new TestApiFactory();
        var targetParentId = Guid.NewGuid();
        var childId = Guid.NewGuid();

        await factory.SeedAsync(db =>
        {
            var targetParent = User.Create("ext-delete-parent", "Microsoft", "delete.parent@example.com", "Delete Parent", UserRole.Parent);
            typeof(User).GetProperty(nameof(User.Id))!.SetValue(targetParent, targetParentId);

            var child = User.Create("ext-delete-child", "Microsoft", "delete.child@example.com", "Delete Child", UserRole.Child);
            typeof(User).GetProperty(nameof(User.Id))!.SetValue(child, childId);

            db.Users.AddRange(targetParent, child);
            db.ChildLinks.Add(ChildLink.Create(targetParentId, childId));
            return Task.CompletedTask;
        });

        using var client = factory.CreateAuthenticatedClient(TestPrincipalType.AdminParent);
        var enableDeletion = await client.PutAsJsonAsync("/api/v1/admin/settings", new
        {
            maintenanceBannerEnabled = false,
            maintenanceBannerMessage = "",
            allowParentCoAdmins = true,
            allowUserDeletion = true,
        });
        enableDeletion.StatusCode.Should().Be(HttpStatusCode.OK);

        var response = await client.DeleteAsync($"/api/v1/admin/users/{targetParentId}");
        response.StatusCode.Should().Be(HttpStatusCode.NoContent);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LearningBankDbContext>();
        var deletedUser = await db.Users.FindAsync(targetParentId);
        deletedUser.Should().BeNull();
        db.ChildLinks.Any(l => l.ParentId == targetParentId).Should().BeFalse();
    }

    [Fact]
    public async Task GetAndUpdateSettings_ReturnCurrentAndTrimmedValues()
    {
        await using var factory = new TestApiFactory();
        using var client = factory.CreateAuthenticatedClient(TestPrincipalType.AdminParent);

        var before = await client.GetAsync("/api/v1/admin/settings");
        before.StatusCode.Should().Be(HttpStatusCode.OK);

        var update = await client.PutAsJsonAsync("/api/v1/admin/settings", new
        {
            maintenanceBannerEnabled = true,
            maintenanceBannerMessage = "   Planned maintenance tonight   ",
            allowParentCoAdmins = false,
            allowUserDeletion = true,
        });
        update.StatusCode.Should().Be(HttpStatusCode.OK);

        using var updatedJson = JsonDocument.Parse(await update.Content.ReadAsStringAsync());
        updatedJson.RootElement.GetProperty("maintenanceBannerEnabled").GetBoolean().Should().BeTrue();
        updatedJson.RootElement.GetProperty("maintenanceBannerMessage").GetString().Should().Be("Planned maintenance tonight");
        updatedJson.RootElement.GetProperty("allowParentCoAdmins").GetBoolean().Should().BeFalse();
        updatedJson.RootElement.GetProperty("allowUserDeletion").GetBoolean().Should().BeTrue();
    }

    [Fact]
    public void BuildGroups_LinksParentsThroughSharedChildren()
    {
        var parentA = User.Create("ext-build-parent-a", "Microsoft", "build.parent.a@example.com", "Build Parent A", UserRole.Parent);
        var parentB = User.Create("ext-build-parent-b", "Microsoft", "build.parent.b@example.com", "Build Parent B", UserRole.Parent);
        var child = User.Create("ext-build-child", "Microsoft", "build.child@example.com", "Build Child", UserRole.Child);

        var users = new List<User> { parentA, parentB, child };
        var links = new List<ChildLink>
        {
            ChildLink.Create(parentB.Id, child.Id),
            ChildLink.Create(parentA.Id, child.Id),
        };

        var method = typeof(LearningBank.Api.Endpoints.AdminEndpoints)
            .GetMethod("BuildGroups", BindingFlags.NonPublic | BindingFlags.Static)!;

        var groups = (List<LearningBank.Api.Endpoints.AdminUserGroupDto>)method.Invoke(null, new object[] { users, links })!;

        groups.Should().HaveCount(1);
        groups[0].Children.Should().ContainSingle(c => c.Id == child.Id);
        groups[0].LinkedParents.Should().ContainSingle(p => p.Id == parentB.Id || p.Id == parentA.Id);
    }

    private sealed class TestApiFactory : WebApplicationFactory<Program>
    {
        private readonly string _dbPath = Path.Combine(
            Path.GetTempPath(),
            "learningbank-tests",
            $"learningbank-api-tests-{Guid.NewGuid():N}.db");

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Development");

            Directory.CreateDirectory(Path.GetDirectoryName(_dbPath)!);

            builder.ConfigureAppConfiguration((_, config) =>
            {
                config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Database:Provider"] = "Sqlite",
                    ["ConnectionStrings:Sqlite"] = $"Data Source={_dbPath}"
                });
            });

            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IClaimsTransformation>();
                services.AddSingleton<IClaimsTransformation, PassThroughClaimsTransformation>();

                services.AddAuthentication(options =>
                    {
                        options.DefaultAuthenticateScheme = TestAuthHandler.SchemeName;
                        options.DefaultChallengeScheme = TestAuthHandler.SchemeName;
                    })
                    .AddScheme<AuthenticationSchemeOptions, TestAuthHandler>(
                        TestAuthHandler.SchemeName,
                        _ => { });
            });
        }

        public HttpClient CreateAuthenticatedClient(TestPrincipalType principalType)
        {
            var client = CreateClient();
            client.DefaultRequestHeaders.Add(TestAuthHandler.PrincipalHeaderName, principalType.ToString());
            return client;
        }

        public async Task SeedAsync(Func<LearningBankDbContext, Task> seed)
        {
            using var scope = Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<LearningBankDbContext>();

            if (!await db.Users.AnyAsync(u => u.Id == AdminUserId))
            {
                var admin = User.Create("ext-admin", "Microsoft", "admin.parent@example.com", "Admin Parent", UserRole.Parent);
                typeof(User).GetProperty(nameof(User.Id))!.SetValue(admin, AdminUserId);
                db.Users.Add(admin);
            }

            if (!await db.Users.AnyAsync(u => u.Id == ParentOnlyUserId))
            {
                var parentOnly = User.Create("ext-parent", "Microsoft", "parent.only@example.com", "Parent Only", UserRole.Parent);
                typeof(User).GetProperty(nameof(User.Id))!.SetValue(parentOnly, ParentOnlyUserId);
                db.Users.Add(parentOnly);
            }

            await seed(db);
            await db.SaveChangesAsync();
        }
    }

    private sealed class PassThroughClaimsTransformation : IClaimsTransformation
    {
        public Task<ClaimsPrincipal> TransformAsync(ClaimsPrincipal principal)
            => Task.FromResult(principal);
    }

    private enum TestPrincipalType
    {
        AdminParent,
        ParentOnly,
    }

    private sealed class TestAuthHandler : AuthenticationHandler<AuthenticationSchemeOptions>
    {
        public const string SchemeName = "TestAuth";
        public const string PrincipalHeaderName = "X-Test-Principal";

        public TestAuthHandler(
            IOptionsMonitor<AuthenticationSchemeOptions> options,
            ILoggerFactory logger,
            UrlEncoder encoder)
            : base(options, logger, encoder)
        {
        }

        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            if (!Request.Headers.TryGetValue(PrincipalHeaderName, out var principalTypeRaw))
                return Task.FromResult(AuthenticateResult.NoResult());

            if (!Enum.TryParse<TestPrincipalType>(principalTypeRaw.ToString(), out var principalType))
                return Task.FromResult(AuthenticateResult.Fail("Unknown test principal type."));

            var (userId, roles, name, email) = principalType switch
            {
                TestPrincipalType.AdminParent => (AdminUserId, new[] { "Parent", "PlatformAdmin" }, "Admin Parent", "admin.parent@example.com"),
                TestPrincipalType.ParentOnly => (ParentOnlyUserId, new[] { "Parent" }, "Parent Only", "parent.only@example.com"),
                _ => throw new InvalidOperationException("Unsupported principal type.")
            };

            var claims = new List<Claim>
            {
                new(ClaimTypes.NameIdentifier, userId.ToString()),
                new(AuthHelpers.InternalUserIdClaim, userId.ToString()),
                new(AuthHelpers.BaseRoleClaim, "Parent"),
                new(ClaimTypes.Email, email),
                new(ClaimTypes.Name, name),
            };
            claims.AddRange(roles.Select(r => new Claim(ClaimTypes.Role, r)));

            var identity = new ClaimsIdentity(claims, SchemeName);
            var principal = new ClaimsPrincipal(identity);
            var ticket = new AuthenticationTicket(principal, SchemeName);
            return Task.FromResult(AuthenticateResult.Success(ticket));
        }
    }
}
