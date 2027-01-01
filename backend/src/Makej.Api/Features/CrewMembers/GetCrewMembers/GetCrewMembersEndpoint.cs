using Makej.Api.Data;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace Makej.Api.Features.CrewMembers.GetCrewMembers;

public static class GetCrewMembersEndpoint
{
    public static void MapGetCrewMembersEndpoint(this IEndpointRouteBuilder app)
    {
        app.MapGet("api/crew-members", async Task<Ok<List<GetCrewMembersResponse>>> (MakejDbContext dbContext, CancellationToken cancellationToken) =>
        {
            var crewMembers = await dbContext.CrewMembers
                .AsNoTracking()
                .OrderBy(o => o.Name)
                .ThenBy(t => t.Id)
                .Select(
                    c => new GetCrewMembersResponse(
                        c.Id,
                        c.Name,
                        c.Nickname
                ))
                .ToListAsync(cancellationToken);

            return TypedResults.Ok(crewMembers);
        });
    }
}
