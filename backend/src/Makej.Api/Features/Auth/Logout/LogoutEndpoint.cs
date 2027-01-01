using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;

namespace Makej.Api.Features.Auth.Logout;

public static class LogoutEndpoint
{
    public static void MapLogoutEndpoint(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/auth/logout",
            async Task<Results<NoContent, UnauthorizedHttpResult, ProblemHttpResult>> (
                HttpContext httpContext,
                UserManager<IdentityUser<Guid>> userManager,
                SignInManager<IdentityUser<Guid>> signInManager,
                ILoggerFactory loggerFactory
            ) =>
            {
                var logger = loggerFactory.CreateLogger("Makej.Api.Auth.Logout");

                var user = await userManager.GetUserAsync(httpContext.User);

                if (user is null)
                    return TypedResults.Unauthorized();

                var securityStampUpdated = false;
                var currentSessionSignedOut = false;

                try
                {
                    var result = await userManager.UpdateSecurityStampAsync(user);
                    securityStampUpdated = result.Succeeded;

                    if (!securityStampUpdated)
                        logger.LogError("Security stamp update failed.");
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    logger.LogError(
                        "Security stamp update failed: {ExceptionType}",
                        ex.GetType().Name);
                }

                try
                {
                    await signInManager.SignOutAsync();
                    currentSessionSignedOut = true;
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    logger.LogError(
                        "Sign out failed: {ExceptionType}",
                        ex.GetType().Name);
                }

                if (!securityStampUpdated || !currentSessionSignedOut)
                {
                    return TypedResults.Problem(
                        statusCode: StatusCodes.Status500InternalServerError,
                        title: "Logout could not be completed."
                    );
                }

                logger.LogInformation("Logout succeeded.");

                return TypedResults.NoContent();
            })
            .RequireAuthorization()
            .ProducesProblem(StatusCodes.Status400BadRequest);
    }
}