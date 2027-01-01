using System.Diagnostics;
using Anthropic.Exceptions;
using Makej.Api.Data;
using Makej.Api.Models.AiProposals;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace Makej.Api.Features.AiCommands.InterpretCommand;

public static class InterpretCommandEndpoint
{
    public static void MapInterpretCommandEndpoint(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/ai/commands/interpret",
        async Task<Results<Ok<InterpretCommandResponse>, BadRequest, UnauthorizedHttpResult, ProblemHttpResult>> (
            InterpretCommandRequest request,
            CommandInterpreter commandInterpreter,
            IOptions<AiOptions> options,
            MakejDbContext dbContext,
            UserManager<IdentityUser<Guid>> userManager,
            HttpContext httpContext,
            TimeProvider timeProvider,
            ILoggerFactory loggerFactory,
            CancellationToken ct
        ) =>
        {
            var user = await userManager.GetUserAsync(httpContext.User);

            if (user is null)
                return TypedResults.Unauthorized();

            if (string.IsNullOrWhiteSpace(request.Text) || request.Text.Length > options.Value.MaxInputLength)
                return TypedResults.BadRequest();

            var logger = loggerFactory.CreateLogger("Makej.Api.AiCommands.InterpretCommand");
            var traceId = Activity.Current?.Id ?? httpContext.TraceIdentifier;

            CommandResult? commandResult;
            try
            {
                commandResult = await commandInterpreter.InterpretAsync(request.Text, ct);
            }
            catch (TimeoutException ex)
            {
                logger.LogWarning(
                    "AI command deadline expired. TraceId: {TraceId}, exception type: {ExceptionType}.",
                    traceId, ex.GetType().Name);
                return TypedResults.Problem(statusCode: StatusCodes.Status504GatewayTimeout);
            }
            catch (OperationCanceledException ex) when (!ct.IsCancellationRequested)
            {
                logger.LogWarning(
                    "AI provider timed out. TraceId: {TraceId}, exception type: {ExceptionType}.",
                    traceId, ex.GetType().Name);
                return TypedResults.Problem(statusCode: StatusCodes.Status504GatewayTimeout);
            }
            catch (AnthropicException ex)
            {
                logger.LogWarning(
                    "AI provider request failed. TraceId: {TraceId}, exception type: {ExceptionType}.",
                    traceId, ex.GetType().Name);
                return TypedResults.Problem(statusCode: StatusCodes.Status502BadGateway);
            }

            if (commandResult is null)
            {
                logger.LogWarning(
                    "AI command interpretation returned no usable structured result. TraceId: {TraceId}.",
                    traceId);
                return TypedResults.Problem(statusCode: StatusCodes.Status502BadGateway);
            }

            var commandResponse = new InterpretCommandResponse(
                commandResult.Outcome,
                null,
                null,
                null,
                null
            );

            if (commandResult.Outcome != CommandOutcome.CreateJob)
                return TypedResults.Ok(commandResponse);

            if (string.IsNullOrWhiteSpace(commandResult.Name)
                    || commandResult.Name.Length > 100
                    || commandResult.Description?.Length > 1000)
            {
                logger.LogWarning(
                    "AI command interpretation returned an invalid CreateJob proposal. TraceId: {TraceId}.",
                    traceId);
                return TypedResults.Problem(
                    statusCode: StatusCodes.Status502BadGateway);
            }

            var aiProposal = new AiProposal(
                user.Id,
                commandResult.Name,
                commandResult.Description,
                timeProvider.GetUtcNow().UtcDateTime
            );

            dbContext.AiProposals.Add(aiProposal);
            await dbContext.SaveChangesAsync(ct);

            return TypedResults.Ok(
                new InterpretCommandResponse(
                    commandResult.Outcome,
                    aiProposal.Id,
                    aiProposal.Name,
                    aiProposal.Description,
                    aiProposal.ExpiresAt
                ));
        })
        .RequireAuthorization()
        .RequireRateLimiting("ai-commands");
    }
}
