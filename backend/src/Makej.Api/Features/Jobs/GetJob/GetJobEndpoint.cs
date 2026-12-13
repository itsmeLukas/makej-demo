using Makej.Api.Data;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace Makej.Api.Features.Jobs.GetJob;

public static class GetJobEndpoint
{
    public static void MapGetJobEndpoint(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/jobs/{id:guid}", async Task<Results<Ok<GetJobResponse>, NotFound>> (
            Guid id,
            MakejDbContext dbContext,
            CancellationToken cancellation) =>
        {
            var job = await dbContext.Jobs
                .AsNoTracking()
                .Where(j => j.Id == id)
                .Select(j => new GetJobResponse(
                    j.Id,
                    j.Name,
                    j.Description,
                    j.Status,
                    j.CreatedAt,
                    j.JobTasks
                        .Select(t => new JobTaskResponse(
                            t.Id,
                            t.Name,
                            t.DueDate,
                            t.Status,
                            t.CreatedAt
                        )).ToList()
                ))
                .SingleOrDefaultAsync(cancellation);

            if (job == null) return TypedResults.NotFound();

            return TypedResults.Ok(job);
        });

    }
}
