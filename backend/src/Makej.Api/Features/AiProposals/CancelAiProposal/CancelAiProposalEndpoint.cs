using Makej.Api.Data;
using Makej.Api.Models.AiProposals;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Makej.Api.Features.AiProposals.CancelAiProposal;

public static class CancelAiProposalEndpoint
{
    public static void MapCancelAiProposalEndpoint(
        this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/ai/proposals/{id:guid}/cancel",
            async Task<Results<NoContent, NotFound, UnauthorizedHttpResult, Conflict>> (
                Guid id,
                HttpContext httpContext,
                UserManager<IdentityUser<Guid>> manager,
                MakejDbContext dbContext,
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

                if (aiProposal.Status == AiProposalStatus.Cancelled)
                    return TypedResults.NoContent();

                if (aiProposal.Status != AiProposalStatus.Pending)
                    return TypedResults.Conflict();

                aiProposal.Cancel();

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

                    if (aiProposal.Status == AiProposalStatus.Cancelled)
                        return TypedResults.NoContent();

                    return TypedResults.Conflict();
                }

                return TypedResults.NoContent();

            })
            .RequireAuthorization();
    }
}