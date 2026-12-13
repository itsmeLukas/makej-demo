using Makej.Api.Data;
using Makej.Api.Models;

namespace Makej.Api.Features.Jobs.CreateJob;

public static class CreateJobEndpoint
{
    public static void MapCreateJobEndpoint(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/jobs", async (
            CreateJobRequest request,
            MakejDbContext dbContext,
            CancellationToken cancellation,
            ILogger<CreateJobRequest> logger) =>
        {
            var job = new Job(
                request.Name,
                request.Description
            );

            dbContext.Jobs.Add(job);
            await dbContext.SaveChangesAsync(cancellation);

            logger.LogInformation("Created job {JobId}.", job.Id);

            var response = new CreateJobResponse(
                job.Id,
                job.Name,
                job.Description,
                job.Status,
                job.CreatedAt
            );

            return TypedResults.Created(
                $"/api/jobs/{job.Id}",
                response
            );
        });
    }
}