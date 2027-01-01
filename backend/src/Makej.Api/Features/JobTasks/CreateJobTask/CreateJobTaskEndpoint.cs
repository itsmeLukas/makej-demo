using Makej.Api.Data;
using Makej.Api.Models;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace Makej.Api.Features.JobTasks.CreateJobTask;

public static class CreateJobTaskEndpoint
{
    public static void MapCreateJobTaskEndpoint(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/jobs/{jobId:guid}/tasks", async Task<Results<Created<CreateJobTaskResponse>, NotFound, BadRequest>> (Guid jobId,
        CreateJobTaskRequest request,
        MakejDbContext dbContext,
        CancellationToken cancellation,
        ILogger<CreateJobTaskRequest> logger) =>
        {
            var jobExists = await dbContext.Jobs
                .AnyAsync(j => j.Id == jobId, cancellation);

            if (!jobExists) return TypedResults.NotFound();


            if (request.AssigneeId is not null)
            {
                if (request.AssigneeId == Guid.Empty
                || !await dbContext.CrewMembers
                    .AnyAsync(c => c.Id == request.AssigneeId, cancellation))
                    return TypedResults.BadRequest();
            }

            var jobTask = new JobTask(
                jobId,
                request.Name,
                request.DueDate,
                request.AssigneeId
            );

            dbContext.JobTasks.Add(jobTask);
            await dbContext.SaveChangesAsync(cancellation);

            logger.LogInformation("Created jobTask {JobTaskId}, jobId: {JobId}.", jobTask.Id, jobTask.JobId);

            return TypedResults.Created(
                //$"/api/jobs/{jobTask.JobId}/tasks",
                (string?)null,
                new CreateJobTaskResponse(
                    jobTask.Id,
                    jobTask.JobId,
                    jobTask.Name,
                    jobTask.DueDate,
                    jobTask.Status,
                    jobTask.CreatedAt,
                    jobTask.AssigneeId
                ));
        });
    }
}
