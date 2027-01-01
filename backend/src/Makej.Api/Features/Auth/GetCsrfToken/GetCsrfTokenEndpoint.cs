using Microsoft.AspNetCore.Antiforgery;

namespace Makej.Api.Features.Auth.GetCsrfToken;

public static class GetCsrfTokenEndpoint
{
    public static void MapGetCsrfTokenEndpoint(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/auth/csrf", (
            IAntiforgery antiforgery,
            HttpContext httpContext) =>
        {
            var tokenSet = antiforgery.GetAndStoreTokens(httpContext);

            var requestToken = tokenSet.RequestToken
                ?? throw new InvalidOperationException(
                    "Antiforgery request token was not generated.");

            httpContext.Response.Headers.CacheControl = "no-store";

            return TypedResults.Ok(
                new CsrfTokenResponse(requestToken));
        })
        .AllowAnonymous();
    }
}