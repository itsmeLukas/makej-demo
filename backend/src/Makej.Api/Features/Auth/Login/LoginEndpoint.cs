using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;

namespace Makej.Api.Features.Auth.Login;

public static class LoginEndpoint
{
    public static void MapLoginEndpoint(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/auth/login",
            async Task<Results<NoContent, UnauthorizedHttpResult>> (
                LoginRequest request,
                SignInManager<IdentityUser<Guid>> signInManager,
                ILoggerFactory loggerFactory
            ) =>
            {
                var loginAttempt = await signInManager.PasswordSignInAsync(
                    request.UserName,
                    request.Password,
                    isPersistent: false,
                    lockoutOnFailure: true
                );

                var logger = loggerFactory.CreateLogger("Makej.Api.Auth.Login");

                if (loginAttempt.IsLockedOut)
                {
                    logger.LogWarning("Login rejected: account locked out");
                }
                else if (!loginAttempt.Succeeded)
                {
                    logger.LogWarning("Login rejected: authentication failed");
                }
                else
                {
                    logger.LogInformation("Login succeeded");
                }

                if (!loginAttempt.Succeeded)
                    return TypedResults.Unauthorized();

                return TypedResults.NoContent();
            })
            .AllowAnonymous()
            .RequireRateLimiting("auth-login")
            .ProducesProblem(StatusCodes.Status400BadRequest);
    }
}