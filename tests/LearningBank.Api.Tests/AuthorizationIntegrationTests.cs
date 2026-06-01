using System.Net;
using System.Security.Claims;
using System.Text.Encodings.Web;
using FluentAssertions;
using LearningBank.Api.Auth;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace LearningBank.Api.Tests;

public sealed class AuthorizationIntegrationTests
{
    [Fact]
    public async Task PlatformAdminWithParentBaseRole_CanAccessParentAndAdminEndpoints()
    {
        await using var factory = new TestApiFactory();
        using var client = factory.CreateClient();

        var parentEndpoint = await client.GetAsync("/api/v1/children");
        var adminEndpoint = await client.GetAsync("/api/v1/admin/health");

        parentEndpoint.StatusCode.Should().Be(HttpStatusCode.OK);
        adminEndpoint.StatusCode.Should().Be(HttpStatusCode.OK);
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

    }

    private sealed class PassThroughClaimsTransformation : IClaimsTransformation
    {
        public Task<ClaimsPrincipal> TransformAsync(ClaimsPrincipal principal)
            => Task.FromResult(principal);
    }

    private sealed class TestAuthHandler : AuthenticationHandler<AuthenticationSchemeOptions>
    {
        public const string SchemeName = "TestAuth";

        public TestAuthHandler(
            IOptionsMonitor<AuthenticationSchemeOptions> options,
            ILoggerFactory logger,
            UrlEncoder encoder)
            : base(options, logger, encoder)
        {
        }

        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            var userId = Guid.Parse("11111111-1111-1111-1111-111111111111");
            var claims = new[]
            {
                new Claim(ClaimTypes.NameIdentifier, userId.ToString()),
                new Claim(AuthHelpers.InternalUserIdClaim, userId.ToString()),
                new Claim(AuthHelpers.BaseRoleClaim, "Parent"),
                new Claim(ClaimTypes.Role, "Parent"),
                new Claim(ClaimTypes.Role, "PlatformAdmin"),
                new Claim(ClaimTypes.Email, "admin.parent@example.com"),
                new Claim(ClaimTypes.Name, "Admin Parent")
            };

            var identity = new ClaimsIdentity(claims, SchemeName);
            var principal = new ClaimsPrincipal(identity);
            var ticket = new AuthenticationTicket(principal, SchemeName);
            return Task.FromResult(AuthenticateResult.Success(ticket));
        }
    }
}
