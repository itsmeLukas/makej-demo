using Makej.Api.Data;
using Makej.Api.Models;
using Makej.Api.Models.AiProposals;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Makej.Api.Features.AiProposals.ConfirmAiProposal;

public static class ConfirmAiProposalEndpoint
{
    public static void MapConfirmAiProposalEndpoint(
        this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/ai/proposals/{id:guid}/confirm",
            async Task<Results<
                Ok<ConfirmAiProposalResponse>,
                NotFound,
                UnauthorizedHttpResult,
                Conflict>> (
                Guid id,
                HttpContext httpContext,
                UserManager<IdentityUser<Guid>> manager,
                MakejDbContext dbContext,
                TimeProvider timeProvider,
                CancellationToken ct
            ) =>
            {
                var user = await manager.GetUserAsync(httpContext.User);

                if (user is null)
                    return TypedResults.Unauthorized();

                var proposalQuery = dbContext.AiProposals
                    .Where(a => a.Id == id && a.OwnerUserId == user.Id);

                var aiProposal = await proposalQuery
                    .SingleOrDefaultAsync(ct);

                if (aiProposal is null)
                    return TypedResults.NotFound();

                if (aiProposal.Status == AiProposalStatus.Confirmed)
                    return CreateResponse(aiProposal);

                var utcNow = timeProvider.GetUtcNow().UtcDateTime;

                if (aiProposal.Status != AiProposalStatus.Pending
                    || aiProposal.IsExpired(utcNow)
                    || aiProposal.ActionType != AiActionType.CreateJob)
                    return TypedResults.Conflict();

                var job = new Job(
                    aiProposal.Name,
                    aiProposal.Description
                );

                aiProposal.Confirm(job.Id, utcNow);
                dbContext.Jobs.Add(job);

                try
                {
                    await dbContext.SaveChangesAsync(ct);
                }
                catch (DbUpdateConcurrencyException)
                {
                    dbContext.ChangeTracker.Clear();

                    aiProposal = await proposalQuery
                        .AsNoTracking()
                        .SingleOrDefaultAsync(ct);

                    if (aiProposal is null)
                        return TypedResults.NotFound();

                    if (aiProposal.Status == AiProposalStatus.Confirmed)
                        return CreateResponse(aiProposal);

                    return TypedResults.Conflict();
                }

                return CreateResponse(aiProposal);
            })
            .RequireAuthorization();
    }

    private static Ok<ConfirmAiProposalResponse> CreateResponse(AiProposal proposal)
    {
        return TypedResults.Ok(
            new ConfirmAiProposalResponse(
                proposal.CreatedEntityId!.Value,
                proposal.ActionType
            ));
    }
}