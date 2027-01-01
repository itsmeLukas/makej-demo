using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Makej.Api.Shared.Security;
using Makej.Api.Models;
using Makej.Api.Tests.Infrastructure;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Microsoft.Net.Http.Headers;

namespace Makej.Api.Tests.Features.Auth;

public class AuthenticationEndpointTests : IClassFixture<PostgreSqlFixture>, IDisposable
{
    private readonly PostgreSqlFixture _fixture;
    private readonly MakejWebApplicationFactory _factory;

    public AuthenticationEndpointTests(PostgreSqlFixture fixture)
    {
        _fixture = fixture;
        _factory = new MakejWebApplicationFactory(fixture.ConnectionString);
    }

    public void Dispose() => _factory.Dispose();

    [Fact]
    public async Task LoginAndLogout_WithValidCredentials_ReturnExpectedIdentityAndRevokeAllSessions()
    {
        var user = await TestAuthentication.CreateUserAsync(_factory);
        using var first = TestAuthentication.CreateClient(_factory);
        using var second = TestAuthentication.CreateClient(_factory);

        using var anonymous = await first.GetAsync("/api/auth/me");
        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);

        await TestAuthentication.RefreshCsrfTokenAsync(first);
        using var login = await LoginAsync(first, user.UserName, user.Password);
        Assert.Equal(HttpStatusCode.NoContent, login.StatusCode);
        var cookie = ReadAuthCookie(login);
        Assert.True(cookie.HttpOnly);
        Assert.True(cookie.Secure);
        Assert.Equal(Microsoft.Net.Http.Headers.SameSiteMode.Lax, cookie.SameSite);
        Assert.Null(cookie.Expires);
        Assert.Null(cookie.MaxAge);

        using var currentUser = await first.GetAsync("/api/auth/me");
        Assert.Equal(HttpStatusCode.OK, currentUser.StatusCode);
        var identity = await currentUser.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(user.Id, identity.GetProperty("id").GetGuid());
        Assert.Equal(user.UserName, identity.GetProperty("userName").GetString());

        await TestAuthentication.SignInAsync(second, user);
        using var otherSession = await second.GetAsync("/api/auth/me");
        Assert.Equal(HttpStatusCode.OK, otherSession.StatusCode);

        // A token issued to the anonymous identity must not authorize logout.
        using var staleTokenLogout = await first.PostAsync("/api/auth/logout", null);
        Assert.Equal(HttpStatusCode.BadRequest, staleTokenLogout.StatusCode);
        await TestAuthentication.RefreshCsrfTokenAsync(first);
        using var logout = await first.PostAsync("/api/auth/logout", null);
        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);

        using var signedOut = await first.GetAsync("/api/auth/me");
        Assert.Equal(HttpStatusCode.Unauthorized, signedOut.StatusCode);
        using var secondRevoked = await second.GetAsync("/api/auth/me");
        Assert.Equal(HttpStatusCode.Unauthorized, secondRevoked.StatusCode);

        // Replay the original cookie outside the cookie jar, after all-session logout.
        using var replayClient = CreateCookieReplayClient(_factory);
        using var replay = await GetWithCookieAsync(replayClient, cookie.Name.ToString(), cookie.Value.ToString());
        Assert.Equal(HttpStatusCode.Unauthorized, replay.StatusCode);
    }

    [Fact]
    public async Task CsrfEndpoint_WhenAnonymous_ReturnsTokenAndSecureNonCacheableCookie()
    {
        using var client = TestAuthentication.CreateClient(_factory);
        using var response = await client.GetAsync("/api/auth/csrf");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.False(string.IsNullOrWhiteSpace(body.GetProperty("token").GetString()));

        var cookie = Assert.Single(response.Headers.GetValues("Set-Cookie").Select(value => SetCookieHeaderValue.Parse(value)));
        Assert.True(cookie.HttpOnly);
        Assert.True(cookie.Secure);
        Assert.Equal(Microsoft.Net.Http.Headers.SameSiteMode.Strict, cookie.SameSite);
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("invalid")]
    [InlineData("another-client")]
    [InlineData("missing-cookie")]
    public async Task Login_WithoutMatchingCsrfToken_ReturnsBadRequestWithoutAuthenticating(string mode)
    {
        var user = await TestAuthentication.CreateUserAsync(_factory);
        using var client = TestAuthentication.CreateClient(_factory);
        await TestAuthentication.RefreshCsrfTokenAsync(client);
        client.DefaultRequestHeaders.Remove(TestAuthentication.CsrfHeader);
        if (mode == "invalid")
        {
            client.DefaultRequestHeaders.Add(TestAuthentication.CsrfHeader, "invalid-token");
        }
        else if (mode == "another-client")
        {
            using var other = TestAuthentication.CreateClient(_factory);
            client.DefaultRequestHeaders.Add(TestAuthentication.CsrfHeader,
                await TestAuthentication.GetCsrfTokenAsync(other));
        }

        if (mode == "missing-cookie")
        {
            using var noCookies = CreateCookieReplayClient(_factory);
            noCookies.DefaultRequestHeaders.Add(TestAuthentication.CsrfHeader,
                await TestAuthentication.GetCsrfTokenAsync(client));
            using var rejected = await LoginAsync(noCookies, user.UserName, user.Password);
            Assert.Equal(HttpStatusCode.BadRequest, rejected.StatusCode);
            using var unauthorized = await noCookies.GetAsync("/api/auth/me");
            Assert.Equal(HttpStatusCode.Unauthorized, unauthorized.StatusCode);
            return;
        }

        using var login = await LoginAsync(client, user.UserName, user.Password);
        Assert.Equal(HttpStatusCode.BadRequest, login.StatusCode);
        using var me = await client.GetAsync("/api/auth/me");
        Assert.Equal(HttpStatusCode.Unauthorized, me.StatusCode);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("{\"userName\":null,\"password\":\"valid-format-password\"}")]
    [InlineData("{\"userName\":\"user\",\"password\":null}")]
    [InlineData("{\"userName\":\" \",\"password\":\"valid-format-password\"}")]
    [InlineData("{\"userName\":\"user\",\"password\":\"\"}")]
    public async Task Login_WithMissingOrBlankCredentials_ReturnsBadRequest(string json)
    {
        using var client = TestAuthentication.CreateClient(_factory);
        await TestAuthentication.RefreshCsrfTokenAsync(client);

        using var content = new StringContent(json, Encoding.UTF8, "application/json");
        using var response = await client.PostAsync("/api/auth/login", content);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var me = await client.GetAsync("/api/auth/me");
        Assert.Equal(HttpStatusCode.Unauthorized, me.StatusCode);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Login_WithOversizedCredentials_ReturnsBadRequest(bool oversizedUserName)
    {
        using var client = TestAuthentication.CreateClient(_factory);
        await TestAuthentication.RefreshCsrfTokenAsync(client);
        var oversized = new string('a', 257);

        using var response = await LoginAsync(client,
            oversizedUserName ? oversized : "test-user",
            oversizedUserName ? "test-password" : oversized);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var me = await client.GetAsync("/api/auth/me");
        Assert.Equal(HttpStatusCode.Unauthorized, me.StatusCode);
    }

    [Fact]
    public async Task Logout_WithCsrfTokenFromDifferentAuthenticatedUser_ReturnsBadRequest()
    {
        using var first = await TestAuthentication.CreateAuthenticatedClientAsync(_factory);
        using var second = await TestAuthentication.CreateAuthenticatedClientAsync(_factory);
        var otherToken = await TestAuthentication.GetCsrfTokenAsync(first);
        second.DefaultRequestHeaders.Remove(TestAuthentication.CsrfHeader);
        second.DefaultRequestHeaders.Add(TestAuthentication.CsrfHeader, otherToken);

        using var response = await second.PostAsync("/api/auth/logout", null);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var me = await second.GetAsync("/api/auth/me");
        Assert.Equal(HttpStatusCode.OK, me.StatusCode);
    }

    [Fact]
    public void MutatingEndpoints_WhenMapped_UseSharedCsrfGroup()
    {
        // Start the app so the composite endpoint source is populated.
        using var client = TestAuthentication.CreateClient(_factory);
        var endpoints = _factory.Services.GetRequiredService<EndpointDataSource>()
            .Endpoints
            .OfType<RouteEndpoint>()
            .Where(endpoint => endpoint.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods
                .Any(method => method is not ("GET" or "HEAD" or "OPTIONS" or "TRACE")) == true)
            .ToArray();

        Assert.Contains(endpoints, endpoint => endpoint.RoutePattern.RawText?.TrimStart('/') == "api/auth/login");
        Assert.Contains(endpoints, endpoint => endpoint.RoutePattern.RawText?.TrimStart('/') == "api/jobs");
        Assert.All(endpoints, endpoint => Assert.True(
            endpoint.Metadata.Contains(typeof(CsrfValidationFilter)),
            $"Missing shared CSRF filter group: {endpoint.RoutePattern.RawText}"));
    }

    [Fact]
    public async Task Login_WithWrongPasswordUnknownUserOrLockedAccount_ReturnsGenericUnauthorized()
    {
        var user = await TestAuthentication.CreateUserAsync(_factory);
        using var client = TestAuthentication.CreateClient(_factory);
        await TestAuthentication.RefreshCsrfTokenAsync(client);

        using var unknown = await LoginAsync(client, $"unknown-{Guid.NewGuid():N}", user.Password);
        Assert.Equal(HttpStatusCode.Unauthorized, unknown.StatusCode);
        var expected = await ReadFailureContractAsync(unknown);

        for (var attempt = 1; attempt <= 5; attempt++)
        {
            using var wrong = await LoginAsync(client, user.UserName, "wrong-test-password");
            Assert.Equal(HttpStatusCode.Unauthorized, wrong.StatusCode);
            Assert.Equal(expected, await ReadFailureContractAsync(wrong));
        }

        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var manager = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser<Guid>>>();
            var persisted = await manager.FindByIdAsync(user.Id.ToString());
            Assert.NotNull(persisted);
            Assert.True(await manager.IsLockedOutAsync(persisted));
            var lockoutEnd = await manager.GetLockoutEndDateAsync(persisted);
            Assert.NotNull(lockoutEnd);
            Assert.InRange(lockoutEnd.Value, DateTimeOffset.UtcNow.AddMinutes(4),
                DateTimeOffset.UtcNow.AddMinutes(5).AddSeconds(5));
        }

        // Correct credentials must not bypass lockout.
        using var locked = await LoginAsync(client, user.UserName, user.Password);
        Assert.Equal(HttpStatusCode.Unauthorized, locked.StatusCode);
        Assert.Equal(expected, await ReadFailureContractAsync(locked));
        using var me = await client.GetAsync("/api/auth/me");
        Assert.Equal(HttpStatusCode.Unauthorized, me.StatusCode);
    }

    [Fact]
    public async Task Login_WhenIpLimitExceeded_RejectsEleventhRequestButNotDifferentIp()
    {
        var ip = IPAddress.Parse("192.0.2.10");
        using var factory = _factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
                services.AddSingleton<IStartupFilter>(new TestIpFilter(() => ip))));
        using var client = TestAuthentication.CreateClient(factory);
        await TestAuthentication.RefreshCsrfTokenAsync(client);

        // Unknown users avoid triggering account lockout while exercising the same login limiter.
        for (var attempt = 0; attempt < 10; attempt++)
        {
            using var login = await LoginAsync(client, $"unknown-{Guid.NewGuid():N}", "test-password");
            Assert.Equal(HttpStatusCode.Unauthorized, login.StatusCode);
        }

        using var rejected = await LoginAsync(client, "unknown-user", "test-password");
        Assert.Equal(HttpStatusCode.TooManyRequests, rejected.StatusCode);

        ip = IPAddress.Parse("192.0.2.11");
        using var allowed = await LoginAsync(client, "unknown-user", "test-password");
        Assert.Equal(HttpStatusCode.Unauthorized, allowed.StatusCode);
    }

    [Fact]
    public async Task Cookie_WhenTamperedWith_ReturnsUnauthorized()
    {
        var user = await TestAuthentication.CreateUserAsync(_factory);
        using var client = TestAuthentication.CreateClient(_factory);
        await TestAuthentication.RefreshCsrfTokenAsync(client);
        using var login = await LoginAsync(client, user.UserName, user.Password);
        Assert.Equal(HttpStatusCode.NoContent, login.StatusCode);
        var cookie = ReadAuthCookie(login);
        var value = cookie.Value.ToString().ToCharArray();
        var index = value.Length / 2;
        value[index] = value[index] == 'A' ? 'B' : 'A';

        using var replay = CreateCookieReplayClient(_factory);
        using var response = await GetWithCookieAsync(replay, cookie.Name.ToString(), new string(value));
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Session_AfterEightHours_ExpiresEvenWithActivity()
    {
        var clock = new FakeTimeProvider(DateTimeOffset.UtcNow);
        using var factory = _factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
            {
                // Override only time, preserving production lifetime and stamp settings.
                services.PostConfigure<CookieAuthenticationOptions>(IdentityConstants.ApplicationScheme,
                    options => options.TimeProvider = clock);
                services.PostConfigure<SecurityStampValidatorOptions>(options => options.TimeProvider = clock);
            }));
        using var client = await TestAuthentication.CreateAuthenticatedClientAsync(factory);

        clock.Advance(TimeSpan.FromHours(7));
        using var active = await client.GetAsync("/api/auth/me");
        Assert.Equal(HttpStatusCode.OK, active.StatusCode);

        clock.Advance(TimeSpan.FromHours(1) + TimeSpan.FromSeconds(1));
        using var expired = await client.GetAsync("/api/auth/me");
        Assert.Equal(HttpStatusCode.Unauthorized, expired.StatusCode);
    }

    [Fact]
    public async Task BusinessEndpoints_WhenAnonymous_ReturnUnauthorized()
    {
        using var client = TestAuthentication.CreateClient(_factory);
        var jobId = Guid.NewGuid();
        var taskId = Guid.NewGuid();

        using var list = await client.GetAsync("/api/jobs");
        Assert.Equal(HttpStatusCode.Unauthorized, list.StatusCode);
        using var detail = await client.GetAsync($"/api/jobs/{jobId}");
        Assert.Equal(HttpStatusCode.Unauthorized, detail.StatusCode);
        using var crew = await client.GetAsync("/api/crew-members");
        Assert.Equal(HttpStatusCode.Unauthorized, crew.StatusCode);

        for (var operation = 0; operation < 5; operation++)
        {
            using var request = CreateBusinessRequest(operation, jobId, taskId);
            using var result = await client.SendAsync(request);
            Assert.Equal(HttpStatusCode.Unauthorized, result.StatusCode);
        }

        using var logout = await client.PostAsync("/api/auth/logout", null);
        Assert.Equal(HttpStatusCode.Unauthorized, logout.StatusCode);
    }

    [Fact]
    public async Task ReadOnlyBusinessEndpoints_WhenAuthenticated_DoNotRequireCsrf()
    {
        using var client = await TestAuthentication.CreateAuthenticatedClientAsync(_factory);
        client.DefaultRequestHeaders.Remove(TestAuthentication.CsrfHeader);
        await using var db = _fixture.CreateDbContext();
        var job = new Job("Read-only job");
        db.Jobs.Add(job);
        await db.SaveChangesAsync();

        using var list = await client.GetAsync("/api/jobs");
        Assert.Equal(HttpStatusCode.OK, list.StatusCode);
        using var detail = await client.GetAsync($"/api/jobs/{job.Id}");
        Assert.Equal(HttpStatusCode.OK, detail.StatusCode);
        using var crew = await client.GetAsync("/api/crew-members");
        Assert.Equal(HttpStatusCode.OK, crew.StatusCode);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task BusinessWrites_WithoutValidCsrf_ReturnBadRequestWithoutPersistence(bool invalidToken)
    {
        using var client = await TestAuthentication.CreateAuthenticatedClientAsync(_factory);
        client.DefaultRequestHeaders.Remove(TestAuthentication.CsrfHeader);
        if (invalidToken)
        {
            client.DefaultRequestHeaders.Add(TestAuthentication.CsrfHeader, "invalid-token");
        }

        await using var db = _fixture.CreateDbContext();
        var job = new Job("Original job", "Original description");
        var task = new JobTask(job.Id, "Original task");
        db.Jobs.Add(job);
        db.JobTasks.Add(task);
        await db.SaveChangesAsync();
        var jobCount = await db.Jobs.CountAsync();
        var taskCount = await db.JobTasks.CountAsync();
        var beforeJob = await db.Jobs.AsNoTracking().SingleAsync(j => j.Id == job.Id);
        var beforeTask = await db.JobTasks.AsNoTracking().SingleAsync(t => t.Id == task.Id);

        for (var operation = 0; operation < 5; operation++)
        {
            using var request = CreateBusinessRequest(operation, job.Id, task.Id);
            using var result = await client.SendAsync(request);
            Assert.Equal(HttpStatusCode.BadRequest, result.StatusCode);
        }

        await using var verification = _fixture.CreateDbContext();
        Assert.Equal(jobCount, await verification.Jobs.CountAsync());
        Assert.Equal(taskCount, await verification.JobTasks.CountAsync());
        var persistedJob = await verification.Jobs.SingleAsync(j => j.Id == job.Id);
        var persistedTask = await verification.JobTasks.SingleAsync(t => t.Id == task.Id);
        Assert.Equal(job.Name, persistedJob.Name);
        Assert.Equal(job.Description, persistedJob.Description);
        Assert.Equal(task.Name, persistedTask.Name);
        Assert.Equal(task.DueDate, persistedTask.DueDate);
        Assert.Equal(JobTaskStatus.Pending, persistedTask.Status);
        Assert.Equal(beforeJob.UpdatedAt, persistedJob.UpdatedAt);
        Assert.Equal(beforeTask.UpdatedAt, persistedTask.UpdatedAt);
    }

    [Fact]
    public async Task Identity_WhenProvisioningWithShortPassword_RejectsUser()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var manager = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser<Guid>>>();
        var user = new IdentityUser<Guid> { UserName = $"test-{Guid.NewGuid():N}" };
        var result = await manager.CreateAsync(user, new string('a', 14));
        Assert.False(result.Succeeded);
        Assert.Contains(result.Errors, error => error.Code == "PasswordTooShort");
        Assert.Null(await manager.FindByNameAsync(user.UserName));
    }

    private SetCookieHeaderValue ReadAuthCookie(HttpResponseMessage response)
    {
        var options = _factory.Services.GetRequiredService<IOptionsMonitor<CookieAuthenticationOptions>>()
            .Get(IdentityConstants.ApplicationScheme);
        return Assert.Single(response.Headers.GetValues("Set-Cookie").Select(value => SetCookieHeaderValue.Parse(value)),
            cookie => cookie.Name.ToString() == options.Cookie.Name);
    }

    private static HttpClient CreateCookieReplayClient(WebApplicationFactory<Program> factory) =>
        factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            AllowAutoRedirect = false,
            HandleCookies = false
        });

    private static async Task<HttpResponseMessage> GetWithCookieAsync(HttpClient client, string name, string value)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/auth/me");
        request.Headers.TryAddWithoutValidation("Cookie", $"{name}={value}");
        return await client.SendAsync(request);
    }

    private static Task<HttpResponseMessage> LoginAsync(HttpClient client, string userName, string password) =>
        client.PostAsJsonAsync("/api/auth/login", new { userName, password });

    private static async Task<string> ReadFailureContractAsync(HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync();
        if (string.IsNullOrWhiteSpace(body))
        {
            return string.Empty;
        }
        using var document = JsonDocument.Parse(body);
        // Correlation IDs legitimately vary between otherwise equivalent failures.
        return string.Join("|", document.RootElement.EnumerateObject()
            .Where(property => property.Name != "traceId")
            .OrderBy(property => property.Name)
            .Select(property => $"{property.Name}={property.Value.GetRawText()}"));
    }

    private static HttpRequestMessage CreateBusinessRequest(int operation, Guid jobId, Guid taskId) =>
        operation switch
        {
            0 => new HttpRequestMessage(HttpMethod.Post, "/api/jobs")
            {
                Content = JsonContent.Create(new { name = "Unauthorized creation", description = "New" })
            },
            1 => new HttpRequestMessage(HttpMethod.Put, $"/api/jobs/{jobId}")
            {
                Content = JsonContent.Create(new { name = "Unauthorized update", description = "New" })
            },
            2 => new HttpRequestMessage(HttpMethod.Post, $"/api/jobs/{jobId}/tasks")
            {
                Content = JsonContent.Create(new { name = "Unauthorized task", dueDate = (string?)null })
            },
            3 => new HttpRequestMessage(HttpMethod.Put, $"/api/jobs/{jobId}/tasks/{taskId}")
            {
                Content = JsonContent.Create(new { name = "Unauthorized update", dueDate = "2026-12-30" })
            },
            4 => new HttpRequestMessage(HttpMethod.Put, $"/api/jobs/{jobId}/tasks/{taskId}/complete"),
            _ => throw new ArgumentOutOfRangeException(nameof(operation))
        };

    private sealed class TestIpFilter(Func<IPAddress> getAddress) : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use((context, nextMiddleware) =>
            {
                context.Connection.RemoteIpAddress = getAddress();
                return nextMiddleware(context);
            });
            next(app);
        };
    }
}
