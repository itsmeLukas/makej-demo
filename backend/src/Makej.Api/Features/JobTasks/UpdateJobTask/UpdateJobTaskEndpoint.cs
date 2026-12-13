using Makej.Api.Data;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace Makej.Api.Features.JobTasks.UpdateJobTask;

public static class UpdateJobTaskEndpoint
{
    public static void MapUpdateJobTaskEndpoint(this IEndpointRouteBuilder app)
    {
        app.MapPut("/api/jobs/{jobId:guid}/tasks/{taskId:guid}",
        async Task<Results<NoContent, NotFound>> (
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

            jobTask.UpdateDetails(request.Name, request.DueDate);
            await dbContext.SaveChangesAsync(cancellation);

            return TypedResults.NoContent();
        });
    }
}
