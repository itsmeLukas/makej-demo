using Makej.Api.Features.Auth.Login;
using Microsoft.AspNetCore.Identity;

namespace Makej.Api.Features.Auth.Provisioning;

internal static class UserProvisioner
{
    public static async Task ProvisionAsync(IServiceProvider services)
    {
        await using var scope = services.CreateAsyncScope();

        var userManager = scope.ServiceProvider
            .GetRequiredService<UserManager<IdentityUser<Guid>>>();

        var configuration = scope.ServiceProvider
            .GetRequiredService<IConfiguration>();

        var userName = configuration["Provisioning:UserName"];
        var password = configuration["Provisioning:Password"];

        if (string.IsNullOrWhiteSpace(userName) ||
            string.IsNullOrWhiteSpace(password))
        {
            throw new InvalidOperationException(
                "Provisioning credentials are missing.");
        }

        if (userName.Length > LoginRequest.MaxUserNameLength ||
            password.Length > LoginRequest.MaxPasswordLength)
        {
            throw new InvalidOperationException("Provisioning credentials exceed the supported length.");
        }

        var existingUser = await userManager.FindByNameAsync(userName);

        if (existingUser is not null)
        {
            throw new InvalidOperationException(
                "The user already exists.");
        }

        var user = new IdentityUser<Guid>
        {
            Id = Guid.NewGuid(),
            UserName = userName
        };

        var result = await userManager.CreateAsync(user, password);

        if (!result.Succeeded)
        {
            throw new InvalidOperationException(
                "User provisioning failed.");
        }

        Console.WriteLine("User provisioned successfully.");
    }
}