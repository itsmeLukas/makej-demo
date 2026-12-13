using Makej.Api.Data;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Makej.Api.Features.Jobs.UpdateJob;

public static class UpdateJobEndpoint
{
    public static void MapUpdateJobEndpoint(this IEndpointRouteBuilder app)
    {
        app.MapPut("/api/jobs/{jobId:guid}",
        async Task<Results<NoContent, NotFound>> (
            Guid jobId,
            UpdateJobRequest updateJobReq,
            MakejDbContext dbContext,
            CancellationToken cancellation
        ) =>
        {
            var job = await dbContext.Jobs
                .FindAsync([jobId], cancellation);

            if (job == null)
            {
                return TypedResults.NotFound();
            }

            job.UpdateDetails(updateJobReq.Name, updateJobReq.Description);
            await dbContext.SaveChangesAsync(cancellation);

            return TypedResults.NoContent();
        });
    }
}
