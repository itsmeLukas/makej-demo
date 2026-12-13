using Makej.Api.Models;

namespace Makej.Api.Features.Jobs.GetJob;

public record GetJobResponse(
    Guid Id,
    string Name,
    string? Description,
    JobStatus Status,
    DateTime CreatedAt,
    List<JobTaskResponse> JobTasks
);
