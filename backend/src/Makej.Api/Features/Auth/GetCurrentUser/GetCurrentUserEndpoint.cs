using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;

namespace Makej.Api.Features.Auth.GetCurrentUser;

public static class GetCurrentUserEndpoint
{
    public static void MapGetCurrentUserEndpoint(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/auth/me",
            async Task<Results<Ok<CurrentUserResponse>, UnauthorizedHttpResult>> (
                HttpContext httpContext,
                UserManager<IdentityUser<Guid>> manager
            ) =>
            {
                // Zde získáme identitu uživatele.
                var user = await manager.GetUserAsync(httpContext.User);

                if (user is null)
                    return TypedResults.Unauthorized();

                return TypedResults.Ok(
                    new CurrentUserResponse(
                        user.Id,
                        user.UserName!
                    )
                );
            })
            .RequireAuthorization();
    }
}