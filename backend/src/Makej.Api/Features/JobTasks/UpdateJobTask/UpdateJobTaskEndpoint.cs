using Makej.Api.Data;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace Makej.Api.Features.JobTasks.UpdateJobTask;

public static class UpdateJobTaskEndpoint
{
    public static void MapUpdateJobTaskEndpoint(this IEndpointRouteBuilder app)
    {
        app.MapPut("/api/jobs/{jobId:guid}/tasks/{taskId:guid}",
        async Task<Results<NoContent, NotFound, BadRequest>> (
            Guid jobId,
            Guid taskId,
            UpdateJobTaskRequest request,
            MakejDbContext dbContext,
            CancellationToken cancellation
        ) =>
        {
            var jobTask = await dbContext.JobTasks
                .SingleOrDefaultAsync(t => t.JobId == jobId && t.Id == taskId, cancellation);

            if (jobTask == null)
                return TypedResults.NotFound();

            if (request.AssigneeId is not null)
            {
                if (request.AssigneeId == Guid.Empty
                || !await dbContext.CrewMembers
                    .AnyAsync(c => c.Id == request.AssigneeId, cancellation))
                    return TypedResults.BadRequest();
            }

            jobTask.UpdateDetails(request.Name, request.DueDate, request.AssigneeId);
            await dbContext.SaveChangesAsync(cancellation);

            return TypedResults.NoContent();
        });
    }
}
