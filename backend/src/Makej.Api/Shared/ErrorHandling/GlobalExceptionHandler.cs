using System.Diagnostics;
using System.Net;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace Makej.Api.Shared.ErrorHandling;

public class GlobalExceptionHandler(
    IProblemDetailsService problemDetailsService,
    ILogger<GlobalExceptionHandler> logger)
    : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        string detail;
        if (exception is BadHttpRequestException badRequestException)
        {
            httpContext.Response.StatusCode = badRequestException.StatusCode;
            detail = "The request could not be processed.";
        }
        else
        {
            httpContext.Response.StatusCode = (int)HttpStatusCode.InternalServerError;
            detail = "An unexpected error occurred.";
            var traceId = Activity.Current?.Id ?? httpContext.TraceIdentifier;
            logger.LogError(
                "Unexpected request failure. TraceId: {TraceId}, exception type: {ExceptionType}.",
                traceId,
                exception.GetType().FullName);
        }

        var problemDetails = new ProblemDetails
        {
            Status = httpContext.Response.StatusCode,
            Detail = detail
        };

        var problemDetailsContext = new ProblemDetailsContext
        {
            HttpContext = httpContext,
            ProblemDetails = problemDetails
        };
        await problemDetailsService.TryWriteAsync(problemDetailsContext);
        return true;
    }
}
