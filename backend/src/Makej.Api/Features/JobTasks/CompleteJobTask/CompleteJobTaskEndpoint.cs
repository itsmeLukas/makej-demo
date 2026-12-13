using Makej.Api.Data;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace Makej.Api.Features.JobTasks.CompleteJobTask;

public static class CompleteJobTaskEndpoint
{
    public static void MapCompleteJobTaskEndpoint(this IEndpointRouteBuilder app)
    {
        app.MapPut("/api/jobs/{jobId:guid}/tasks/{taskId:guid}/complete", async Task<Results<NoContent, NotFound, Conflict>> (
            Guid jobId,
            Guid taskId,
            MakejDbContext dbContext,
            CancellationToken cancellation
        ) =>
        {
            var jobTask = await dbContext.JobTasks.SingleOrDefaultAsync(t => t.JobId == jobId && t.Id == taskId, cancellation);
            if (jobTask == null)
                return TypedResults.NotFound();
            jobTask.Complete();
            if (jobTask.Status != Models.JobTaskStatus.Completed)
                return TypedResults.Conflict();
            await dbContext.SaveChangesAsync(cancellation);
            return TypedResults.NoContent();
        });
    }
}
