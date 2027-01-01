using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace Makej.Api.Tests.Infrastructure;

internal static class TestAuthentication
{
    internal const string CsrfHeader = "X-CSRF-TOKEN";

    internal sealed record TestUser(Guid Id, string UserName, string Password);

    internal static HttpClient CreateClient(WebApplicationFactory<Program> factory) =>
        factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            AllowAutoRedirect = false
        });

    internal static async Task<TestUser> CreateUserAsync(WebApplicationFactory<Program> factory)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser<Guid>>>();
        var user = new IdentityUser<Guid>
        {
            Id = Guid.NewGuid(),
            UserName = $"test-{Guid.NewGuid():N}"
        };
        var password = $"Test-only-{Guid.NewGuid():N}";
        var result = await userManager.CreateAsync(user, password);
        Assert.True(result.Succeeded, string.Join(", ", result.Errors.Select(error => error.Code)));
        return new TestUser(user.Id, user.UserName!, password);
    }

    internal static async Task<string> GetCsrfTokenAsync(HttpClient client)
    {
        using var response = await client.GetAsync("/api/auth/csrf");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        var token = body.GetProperty("token").GetString();
        Assert.False(string.IsNullOrWhiteSpace(token));
        return token!;
    }

    internal static async Task RefreshCsrfTokenAsync(HttpClient client)
    {
        client.DefaultRequestHeaders.Remove(CsrfHeader);
        client.DefaultRequestHeaders.Add(CsrfHeader, await GetCsrfTokenAsync(client));
    }

    internal static async Task SignInAsync(HttpClient client, TestUser user)
    {
        await RefreshCsrfTokenAsync(client);
        using var response = await client.PostAsJsonAsync("/api/auth/login",
            new { user.UserName, user.Password });
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);

        // The anonymous request token is no longer valid for the authenticated identity.
        await RefreshCsrfTokenAsync(client);
    }

    internal static async Task<HttpClient> CreateAuthenticatedClientAsync(
        WebApplicationFactory<Program> factory)
    {
        var user = await CreateUserAsync(factory);
        var client = CreateClient(factory);
        try
        {
            await SignInAsync(client, user);
            return client;
        }
        catch
        {
            client.Dispose();
            throw;
        }
    }
}
