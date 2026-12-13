using Makej.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace Makej.Api.Features.Jobs.GetJobs;

public static class GetJobsEndpoint
{
    public static void MapGetJobsEndpoint(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/jobs", async (MakejDbContext dbContext, CancellationToken cancellation) =>
        {
            var jobs = await dbContext.Jobs
                .AsNoTracking()
                .OrderByDescending(job => job.CreatedAt)
                .Select(
                    j => new GetJobsResponse(
                        j.Id,
                        j.Name,
                        j.Description,
                        j.Status,
                        j.CreatedAt
                    )
                )
                .ToListAsync(cancellation);

            return TypedResults.Ok(jobs);
        });
    }
}
