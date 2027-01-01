using Makej.Api.Models;

namespace Makej.Api.Features.JobTasks.CreateJobTask;

public record CreateJobTaskResponse(
    Guid Id,
    Guid JobId,
    string Name,
    DateOnly? DueDate,
    JobTaskStatus Status,
    DateTime CreatedAt,
    Guid? AssigneeId
);
